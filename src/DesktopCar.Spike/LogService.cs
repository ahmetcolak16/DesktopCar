using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using DesktopCar.Core;

namespace DesktopCar.Spike
{
    internal sealed class LogService : IDisposable
    {
        internal const long DefaultMaxFileSizeBytes = 2L * 1024 * 1024;
        internal const int DefaultMaxQueueCapacity = 2048;
        internal static readonly TimeSpan DefaultDisposeJoinTimeout = TimeSpan.FromSeconds(2);

        private readonly string _logDirectory;
        private readonly long _maxFileSizeBytes;
        private readonly int _maxQueueCapacity;
        private readonly TimeSpan _disposeJoinTimeout;
        private readonly Action<string, IEnumerable<string>> _writeChannelOverride;
        private readonly BlockingCollection<LogEntry> _queue;
        private readonly CancellationTokenSource _shutdownCts = new CancellationTokenSource();
        private readonly Thread _workerThread;
        private readonly object _flushLock = new object();
        private bool _manualLogStarted;
        private int _disposed;
        private int _droppedCount;
        private int _queueOwners = 2; // Shared ownership: Dispose() and ProcessQueue() finally block
        private volatile bool _shutdownTimedOut;
        private volatile bool _queueDisposed;

        internal int DroppedCount => Volatile.Read(ref _droppedCount);
        internal string LogDirectory => _logDirectory;
        internal string LastError { get; private set; }
        internal bool ShutdownTimedOut => _shutdownTimedOut;
        internal bool IsQueueDisposed => _queueDisposed;

        internal LogService(
            string logDirectory = null,
            long maxFileSizeBytes = DefaultMaxFileSizeBytes,
            int maxQueueCapacity = DefaultMaxQueueCapacity,
            TimeSpan? disposeJoinTimeout = null,
            Action<string, IEnumerable<string>> writeChannelOverride = null)
        {
            _logDirectory = ResolveLogDirectory(logDirectory);
            _maxFileSizeBytes = Math.Max(256L, maxFileSizeBytes);
            _maxQueueCapacity = Math.Max(8, maxQueueCapacity);
            _disposeJoinTimeout = disposeJoinTimeout.HasValue && disposeJoinTimeout.Value > TimeSpan.Zero
                ? disposeJoinTimeout.Value
                : DefaultDisposeJoinTimeout;
            _writeChannelOverride = writeChannelOverride;
            _queue = new BlockingCollection<LogEntry>(_maxQueueCapacity);
            _workerThread = new Thread(ProcessQueue)
            {
                IsBackground = true,
                Name = "DesktopCar.LogWriter"
            };
            _workerThread.Start();
        }

        internal static string ResolveLogDirectory(string overrideDirectory)
        {
            if (!string.IsNullOrWhiteSpace(overrideDirectory))
            {
                return overrideDirectory;
            }

            var envDir = Environment.GetEnvironmentVariable("DESKTOPCAR_LOG_DIR");
            if (!string.IsNullOrWhiteSpace(envDir))
            {
                return envDir;
            }

            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = AppContext.BaseDirectory;
            }

            return Path.Combine(localAppData, "DesktopCar", "logs");
        }

        internal void Write(SimulationEffect effect)
        {
            if (effect == null)
            {
                return;
            }

            var fileName = GetChannelFileName(effect.Channel);
            if (fileName == null)
            {
                return;
            }

            if (Volatile.Read(ref _disposed) != 0)
            {
                Interlocked.Increment(ref _droppedCount);
                return;
            }

            var isError = string.Equals(effect.Channel, "Error", StringComparison.Ordinal);
            var entry = new LogEntry(fileName, effect.Channel, effect.Timestamp, effect.Value ?? string.Empty);

            if (isError)
            {
                WriteImmediate(entry);
                return;
            }

            try
            {
                if (Volatile.Read(ref _disposed) != 0 || !_queue.TryAdd(entry))
                {
                    Interlocked.Increment(ref _droppedCount);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
            {
                Interlocked.Increment(ref _droppedCount);
            }
        }

        internal void WriteError(string message, Exception exception = null)
        {
            var payload = exception == null
                ? message
                : string.Format(CultureInfo.InvariantCulture, "{0}: {1}", message, exception);
            Write(new SimulationEffect(SimulationEffectKind.Log, payload, "Error", DateTime.Now));
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                _queue.CompleteAdding();
                var workerExited = !_workerThread.IsAlive || _workerThread.Join(_disposeJoinTimeout);
                if (!workerExited)
                {
                    _shutdownTimedOut = true;
                    _shutdownCts.Cancel();
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Debug.WriteLine(ex);
            }
            finally
            {
                // Only disposes _queue and _shutdownCts once BOTH Dispose() and ProcessQueue() have finished.
                ReleaseQueueOwnership();
            }
        }

        private void ReleaseQueueOwnership()
        {
            if (Interlocked.Decrement(ref _queueOwners) == 0)
            {
                _queue.Dispose();
                _shutdownCts.Dispose();
                _queueDisposed = true;
            }
        }

        private static string GetChannelFileName(string channel)
        {
            return channel switch
            {
                "CircleAction" => "circle_action_log.txt",
                "CursorBehavior" => "cursor_behavior_log.txt",
                "ManualAvoidance" => "manual_avoidance_log.txt",
                "EscMenu" => "esc_menu_log.txt",
                "Error" => "error_log.txt",
                _ => null
            };
        }

        private void ProcessQueue()
        {
            var batch = new List<LogEntry>(64);
            try
            {
                foreach (var first in _queue.GetConsumingEnumerable(_shutdownCts.Token))
                {
                    if (_shutdownCts.IsCancellationRequested)
                    {
                        Interlocked.Increment(ref _droppedCount);
                        break;
                    }

                    batch.Add(first);
                    while (batch.Count < 128 && !_shutdownCts.IsCancellationRequested && _queue.TryTake(out var next))
                    {
                        batch.Add(next);
                    }

                    FlushBatch(batch);
                    batch.Clear();

                    if (_shutdownCts.IsCancellationRequested)
                    {
                        break;
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Debug.WriteLine(ex);
            }
            finally
            {
                if (_shutdownCts.IsCancellationRequested)
                {
                    var remaining = 0;
                    while (_queue.TryTake(out _))
                    {
                        remaining++;
                    }

                    if (remaining > 0)
                    {
                        Interlocked.Add(ref _droppedCount, remaining);
                    }
                }

                ReleaseQueueOwnership();
            }
        }

        private void WriteImmediate(LogEntry entry)
        {
            lock (_flushLock)
            {
                WriteChannelLines(entry.FileName, new[] { FormatEntry(entry) });
            }
        }

        private void FlushBatch(List<LogEntry> batch)
        {
            var grouped = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in batch)
            {
                if (!grouped.TryGetValue(entry.FileName, out var lines))
                {
                    lines = new List<string>();
                    grouped[entry.FileName] = lines;
                }

                if (string.Equals(entry.Channel, "ManualAvoidance", StringComparison.Ordinal) && !_manualLogStarted)
                {
                    lines.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0:yyyy-MM-dd HH:mm:ss.fff} [ManualAvoidance] log started{1}",
                        entry.Timestamp,
                        Environment.NewLine));
                    _manualLogStarted = true;
                }

                lines.Add(FormatEntry(entry));
            }

            lock (_flushLock)
            {
                foreach (var pair in grouped)
                {
                    WriteChannelLines(pair.Key, pair.Value);
                }
            }
        }

        private static string FormatEntry(LogEntry entry)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}{3}",
                entry.Timestamp,
                entry.Channel,
                entry.Value,
                Environment.NewLine);
        }

        private void WriteChannelLines(string fileName, IEnumerable<string> lines)
        {
            try
            {
                if (_writeChannelOverride != null)
                {
                    _writeChannelOverride(fileName, lines);
                    return;
                }

                Directory.CreateDirectory(_logDirectory);
                var path = Path.Combine(_logDirectory, fileName);
                var utf8 = new UTF8Encoding(false);
                var existingLength = File.Exists(path) ? new FileInfo(path).Length : 0L;

                FileStream stream = null;
                StreamWriter writer = null;
                try
                {
                    void OpenWriter()
                    {
                        writer?.Dispose();
                        stream?.Dispose();
                        stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                        writer = new StreamWriter(stream, utf8);
                    }

                    if (existingLength >= _maxFileSizeBytes)
                    {
                        RotateFile(path);
                        existingLength = 0L;
                    }

                    OpenWriter();
                    foreach (var line in lines)
                    {
                        var byteCount = utf8.GetByteCount(line);
                        if (existingLength > 0 && existingLength + byteCount > _maxFileSizeBytes)
                        {
                            writer.Dispose();
                            stream.Dispose();
                            writer = null;
                            stream = null;
                            RotateFile(path);
                            existingLength = 0L;
                            OpenWriter();
                        }

                        writer.Write(line);
                        existingLength += byteCount;
                    }
                }
                finally
                {
                    writer?.Dispose();
                    stream?.Dispose();
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Debug.WriteLine(ex);
            }
        }

        private static void RotateFile(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }

            var ext = Path.GetExtension(path);
            var stem = Path.ChangeExtension(path, null);
            var archivePath = stem + ".1" + ext;
            File.Move(path, archivePath, overwrite: true);
        }

        private readonly record struct LogEntry(string FileName, string Channel, DateTime Timestamp, string Value);
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DesktopCar.Core;
using DesktopCar.Spike;
using Xunit;

namespace DesktopCar.Spike.Tests;

public sealed class LogServiceTests
{
    [Fact]
    public void WritesPortableLogsWithUnicodeTurkishPathAndFlushesOnDispose()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "CarAppTests_" + Guid.NewGuid().ToString("N"), "Türkçe_Çalışma_ÖĞÜŞİ");
        try
        {
            using (var log = new LogService(tempRoot))
            {
                var ts = new DateTime(2026, 11, 25, 12, 0, 0);
                log.Write(new SimulationEffect(SimulationEffectKind.Log, "circle test", "CircleAction", ts));
                log.Write(new SimulationEffect(SimulationEffectKind.Log, "cursor test", "CursorBehavior", ts));
                log.Write(new SimulationEffect(SimulationEffectKind.Log, "avoidance test", "ManualAvoidance", ts));
                log.Write(new SimulationEffect(SimulationEffectKind.Log, "esc test", "EscMenu", ts));
                log.Write(new SimulationEffect(SimulationEffectKind.Log, "err test", "Error", ts));
            }

            Assert.Contains("circle test", File.ReadAllText(Path.Combine(tempRoot, "circle_action_log.txt")));
            Assert.Contains("cursor test", File.ReadAllText(Path.Combine(tempRoot, "cursor_behavior_log.txt")));
            Assert.Contains("avoidance test", File.ReadAllText(Path.Combine(tempRoot, "manual_avoidance_log.txt")));
            Assert.Contains("esc test", File.ReadAllText(Path.Combine(tempRoot, "esc_menu_log.txt")));
            Assert.Contains("err test", File.ReadAllText(Path.Combine(tempRoot, "error_log.txt")));
        }
        finally
        {
            var top = Path.GetDirectoryName(tempRoot)!;
            if (Directory.Exists(top))
            {
                Directory.Delete(top, true);
            }
        }
    }

    [Fact]
    public void RotatesLogFilesWhenSizeLimitIsExceeded()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "CarAppLogRot_" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var log = new LogService(tempRoot, maxFileSizeBytes: 512, maxQueueCapacity: 256))
            {
                var ts = new DateTime(2026, 11, 25, 12, 0, 0);
                for (var i = 0; i < 40; i++)
                {
                    log.Write(new SimulationEffect(SimulationEffectKind.Log, $"entry-{i:00}-padding-payload-0123456789", "CursorBehavior", ts));
                }
            }

            var mainPath = Path.Combine(tempRoot, "cursor_behavior_log.txt");
            var rotatedPath = Path.Combine(tempRoot, "cursor_behavior_log.1.txt");
            Assert.True(File.Exists(mainPath));
            Assert.True(File.Exists(rotatedPath));
            Assert.True(new FileInfo(mainPath).Length < 1024);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, true);
            }
        }
    }

    [Fact]
    public void BoundedQueueDropsOverflowWithoutThrowingAndSurvivesInvalidDirectory()
    {
        var badRoot = Path.Combine(Path.GetTempPath(), "CarAppBad_" + Guid.NewGuid().ToString("N") + "\0invalid");
        using (var badLog = new LogService(badRoot, maxQueueCapacity: 8))
        {
            for (var i = 0; i < 50; i++)
            {
                badLog.Write(new SimulationEffect(SimulationEffectKind.Log, $"msg-{i}", "CursorBehavior", DateTime.Now));
            }
        }

        // Deterministic full-queue overflow test using a paused fake writer
        using var writerEntered = new ManualResetEventSlim(false);
        using var releaseWriter = new ManualResetEventSlim(false);
        using (var blockedLog = new LogService(
            Path.Combine(Path.GetTempPath(), "CarAppDrop_" + Guid.NewGuid().ToString("N")),
            maxQueueCapacity: 8,
            disposeJoinTimeout: TimeSpan.FromSeconds(2),
            writeChannelOverride: (_, _) =>
            {
                writerEntered.Set();
                releaseWriter.Wait(TimeSpan.FromSeconds(5));
            }))
        {
            // Trigger worker into first batch
            blockedLog.Write(new SimulationEffect(SimulationEffectKind.Log, "first", "CursorBehavior", DateTime.Now));
            Assert.True(writerEntered.Wait(TimeSpan.FromSeconds(2)));

            // Overfill bounded queue (capacity 8) with 40 entries while worker is blocked
            for (var i = 0; i < 40; i++)
            {
                blockedLog.Write(new SimulationEffect(SimulationEffectKind.Log, $"overflow-{i}", "CursorBehavior", DateTime.Now));
            }

            Assert.True(blockedLog.DroppedCount >= 32, $"Expected >=32 drops on full queue, got {blockedLog.DroppedCount}");
            releaseWriter.Set();
        }
    }

    [Fact]
    public async Task ConcurrentWritesDuringDisposeAndMultipleDisposesAreSafe()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "CarAppRace_" + Guid.NewGuid().ToString("N"));
        try
        {
            for (var round = 0; round < 5; round++)
            {
                var log = new LogService(tempRoot);
                var writerTasks = new[]
                {
                    Task.Run(() =>
                    {
                        for (var i = 0; i < 200; i++)
                        {
                            log.Write(new SimulationEffect(SimulationEffectKind.Log, $"race-a-{i}", "CursorBehavior", DateTime.Now));
                        }
                    }),
                    Task.Run(() =>
                    {
                        for (var i = 0; i < 200; i++)
                        {
                            log.Write(new SimulationEffect(SimulationEffectKind.Log, $"race-b-{i}", "ManualAvoidance", DateTime.Now));
                        }
                    })
                };

                log.Dispose();
                log.Dispose(); // Idempotent second dispose
                await Task.WhenAll(writerTasks);
                Assert.True(log.IsQueueDisposed);
            }
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, true);
            }
        }
    }

    [Fact]
    public void SlowDiskTimeoutDuringDisposeDoesNotPrematurelyDisposeQueueOrThrowAndCountsDroppedEntries()
    {
        using var writerStarted = new ManualResetEventSlim(false);
        using var releaseSlowDisk = new ManualResetEventSlim(false);
        var batchesWritten = 0;

        var log = new LogService(
            Path.Combine(Path.GetTempPath(), "CarAppSlowDisk_" + Guid.NewGuid().ToString("N")),
            maxQueueCapacity: 256,
            disposeJoinTimeout: TimeSpan.FromMilliseconds(120),
            writeChannelOverride: (_, _) =>
            {
                Interlocked.Increment(ref batchesWritten);
                writerStarted.Set();
                releaseSlowDisk.Wait(TimeSpan.FromSeconds(5));
            });

        // Start a batch that stalls on simulated slow disk
        log.Write(new SimulationEffect(SimulationEffectKind.Log, "slow-0", "CursorBehavior", DateTime.Now));
        Assert.True(writerStarted.Wait(TimeSpan.FromSeconds(2)));

        // Enqueue 10 more entries while the worker is stuck on slow disk
        for (var i = 1; i <= 10; i++)
        {
            log.Write(new SimulationEffect(SimulationEffectKind.Log, $"pending-{i}", "CursorBehavior", DateTime.Now));
        }

        // Dispose must return promptly after timeout WITHOUT throwing and WITHOUT disposing _queue while worker is alive
        var sw = Stopwatch.StartNew();
        log.Dispose();
        sw.Stop();

        Assert.True(log.ShutdownTimedOut);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"Dispose blocked too long: {sw.Elapsed}");
        Assert.False(log.IsQueueDisposed, "Queue must NOT be disposed while worker thread is still running");

        // Writing after Dispose should safely increment DroppedCount without throwing
        log.Write(new SimulationEffect(SimulationEffectKind.Log, "after-dispose", "CursorBehavior", DateTime.Now));

        // Release slow disk: worker must cancel cleanly, count remaining items as dropped, and dispose queue itself
        releaseSlowDisk.Set();
        var disposed = SpinWait.SpinUntil(() => log.IsQueueDisposed, TimeSpan.FromSeconds(3));
        Assert.True(disposed, "Worker thread must dispose queue once it exits after timeout");
        Assert.Null(log.LastError); // Zero ObjectDisposedException or unexpected errors
        Assert.True(log.DroppedCount >= 11, $"Expected >=11 dropped entries (10 pending + 1 post-dispose), got {log.DroppedCount}");
    }

    [Fact]
    public void WriteErrorInDiskWriterRecordsLastErrorAndContinuesProcessing()
    {
        var callCount = 0;
        using var secondWritten = new ManualResetEventSlim(false);
        using (var log = new LogService(
            Path.Combine(Path.GetTempPath(), "CarAppWriteFail_" + Guid.NewGuid().ToString("N")),
            writeChannelOverride: (_, lines) =>
            {
                var n = Interlocked.Increment(ref callCount);
                if (n == 1)
                {
                    throw new IOException("Simulated disk full");
                }
                secondWritten.Set();
            }))
        {
            log.Write(new SimulationEffect(SimulationEffectKind.Log, "err-1", "Error", DateTime.Now));
            Assert.Contains("Simulated disk full", log.LastError);

            log.Write(new SimulationEffect(SimulationEffectKind.Log, "ok-2", "CursorBehavior", DateTime.Now));
            Assert.True(secondWritten.Wait(TimeSpan.FromSeconds(2)));
        }
    }
}

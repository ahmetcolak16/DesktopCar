using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using DesktopCar.Core;

namespace DesktopCar.Spike
{
    internal sealed class SoundService : IDisposable
    {
        private readonly Dictionary<SoundCue, byte[]> _cachedAudio = new Dictionary<SoundCue, byte[]>();
        private readonly Action<string> _onError;
        private readonly SoundPlayer _soundPlayer = new SoundPlayer();
        private MemoryStream _activeStream;
        private SoundCue _loadedCue = SoundCue.None;
        private bool _disposed;

        internal SoundService(Dictionary<SoundCue, string> paths, Action<string> onError = null)
        {
            _onError = onError;
            if (paths == null)
            {
                return;
            }

            foreach (var pair in paths)
            {
                if (string.IsNullOrWhiteSpace(pair.Value) || !File.Exists(pair.Value))
                {
                    continue;
                }

                try
                {
                    _cachedAudio[pair.Key] = File.ReadAllBytes(pair.Value);
                }
                catch (Exception ex)
                {
                    _onError?.Invoke($"Failed to preload sound '{pair.Key}': {ex.Message}");
                }
            }
        }

        internal int LoadedCueCount => _cachedAudio.Count;

        internal void Stop()
        {
            if (_disposed)
            {
                return;
            }

            _soundPlayer.Stop();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _soundPlayer.Stop();
            _soundPlayer.Dispose();
            _activeStream?.Dispose();
            _activeStream = null;
        }

        internal void PlaySoundCue(SoundCue cue)
        {
            if (_disposed)
            {
                return;
            }

            if (!_cachedAudio.TryGetValue(cue, out var bytes) || bytes.Length == 0)
            {
                return;
            }

            try
            {
                _soundPlayer.Stop();
                if (_loadedCue != cue || _activeStream == null)
                {
                    _activeStream?.Dispose();
                    _activeStream = new MemoryStream(bytes, writable: false);
                    _soundPlayer.Stream = _activeStream;
                    _soundPlayer.Load();
                    _loadedCue = cue;
                }
                else
                {
                    _activeStream.Position = 0;
                }

                _soundPlayer.Play();
            }
            catch (Exception ex)
            {
                _loadedCue = SoundCue.None;
                _soundPlayer.Stream = null;
                _activeStream?.Dispose();
                _activeStream = null;
                _onError?.Invoke($"Sound playback fallback for '{cue}': {ex.Message}");
                PlayFallbackSystemSound(cue);
            }
        }

        private static void PlayFallbackSystemSound(SoundCue cue)
        {
            switch (cue)
            {
                case SoundCue.Curious:
                    SystemSounds.Asterisk.Play();
                    break;
                case SoundCue.Panic:
                    SystemSounds.Exclamation.Play();
                    break;
                default:
                    SystemSounds.Beep.Play();
                    break;
            }
        }
    }
}

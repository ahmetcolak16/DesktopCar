using System;
using System.Collections.Generic;
using System.IO;
using DesktopCar.Core;
using DesktopCar.Spike;
using Xunit;

namespace DesktopCar.Spike.Tests;

public sealed class SoundServiceTests
{
    [Fact]
    public void PreloadsValidWavAssetsAndIgnoresMissingFiles()
    {
        var spikeOut = Path.GetDirectoryName(typeof(SoundService).Assembly.Location)!;
        var soundDir = Path.Combine(spikeOut, "assets", "sounds");
        var paths = new Dictionary<SoundCue, string>
        {
            [SoundCue.Click] = Path.Combine(soundDir, "click.wav"),
            [SoundCue.Curious] = Path.Combine(soundDir, "curious.wav"),
            [SoundCue.Panic] = Path.Combine(soundDir, "panic.wav"),
            [SoundCue.Idle] = Path.Combine(soundDir, "does-not-exist.wav")
        };

        var errors = new List<string>();
        using var service = new SoundService(paths, errors.Add);
        Assert.Equal(3, service.LoadedCueCount);
        Assert.Empty(errors);

        service.Stop();
        service.PlaySoundCue(SoundCue.Idle); // Missing cue is safe no-op
    }

    [Fact]
    public void AllFourShippedRetroWavsLoadCleanlyAndUseValidPcmFormat()
    {
        var spikeOut = Path.GetDirectoryName(typeof(SoundService).Assembly.Location)!;
        var soundDir = Path.Combine(spikeOut, "assets", "sounds");
        var paths = new Dictionary<SoundCue, string>
        {
            [SoundCue.Click] = Path.Combine(soundDir, "click.wav"),
            [SoundCue.Curious] = Path.Combine(soundDir, "curious.wav"),
            [SoundCue.Idle] = Path.Combine(soundDir, "idle.wav"),
            [SoundCue.Panic] = Path.Combine(soundDir, "panic.wav")
        };

        foreach (var path in paths.Values)
        {
            Assert.True(File.Exists(path), $"Missing WAV asset: {path}");
            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length > 44);
            Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
            Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(bytes, 8, 4));
            var audioFormat = BitConverter.ToInt16(bytes, 20);
            var channels = BitConverter.ToInt16(bytes, 22);
            var sampleRate = BitConverter.ToInt32(bytes, 24);
            var bitsPerSample = BitConverter.ToInt16(bytes, 34);
            Assert.Equal(1, audioFormat);     // PCM
            Assert.Equal(1, channels);        // Mono
            Assert.Equal(44100, sampleRate);  // 44.1 kHz
            Assert.Equal(16, bitsPerSample);  // 16-bit
        }

        var errors = new List<string>();
        using var service = new SoundService(paths, errors.Add);
        Assert.Equal(4, service.LoadedCueCount);
        Assert.Empty(errors);
    }

    [Fact]
    public void CorruptWavTriggersSafeFallbackWithoutThrowing()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), "corrupt_" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            File.WriteAllBytes(tempFile, new byte[] { 1, 2, 3, 4, 5 });
            var errors = new List<string>();
            using var service = new SoundService(new Dictionary<SoundCue, string> { [SoundCue.Click] = tempFile }, errors.Add);
            service.PlaySoundCue(SoundCue.Click);
            Assert.NotEmpty(errors);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }
}

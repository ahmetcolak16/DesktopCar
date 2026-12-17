using System;
using System.Drawing;
using System.IO;
using System.Threading;
using DesktopCar.Core;
using DesktopCar.Spike;
using Xunit;

namespace DesktopCar.Spike.Tests;

public sealed class SettingsValidatorTests
{
    [Theory]
    [InlineData("Calm", BehaviorMode.Calm)]
    [InlineData("calm", BehaviorMode.Calm)]
    [InlineData("  SHY  ", BehaviorMode.Shy)]
    [InlineData("Playful", BehaviorMode.Playful)]
    [InlineData("0", BehaviorMode.Calm)]
    [InlineData("1", BehaviorMode.Playful)]
    [InlineData("2", BehaviorMode.Shy)]
    [InlineData("999", BehaviorMode.Playful)]
    [InlineData("-1", BehaviorMode.Playful)]
    [InlineData("42", BehaviorMode.Playful)]
    [InlineData(null, BehaviorMode.Playful)]
    [InlineData("", BehaviorMode.Playful)]
    [InlineData("   ", BehaviorMode.Playful)]
    [InlineData("UnknownMode", BehaviorMode.Playful)]
    public void ParseBehaviorModeValidatesDefinedEnumsAndFallsBackToPlayful(string? input, BehaviorMode expected)
    {
        Assert.Equal(expected, SettingsValidator.ParseBehaviorMode(input));
    }

    [Theory]
    [InlineData("Aloof", PersonalityProfile.Aloof)]
    [InlineData("balanced", PersonalityProfile.Balanced)]
    [InlineData("PLAYFUL", PersonalityProfile.Playful)]
    [InlineData("  clingy  ", PersonalityProfile.Clingy)]
    [InlineData("Curious", PersonalityProfile.Curious)]
    [InlineData("0", PersonalityProfile.Aloof)]
    [InlineData("4", PersonalityProfile.Curious)]
    [InlineData("999", PersonalityProfile.Balanced)]
    [InlineData("-1", PersonalityProfile.Balanced)]
    [InlineData(null, PersonalityProfile.Balanced)]
    [InlineData("", PersonalityProfile.Balanced)]
    [InlineData("   ", PersonalityProfile.Balanced)]
    [InlineData("NoSuchProfile", PersonalityProfile.Balanced)]
    public void ParsePersonalityProfileValidatesDefinedEnumsAndFallsBackToBalanced(string? input, PersonalityProfile expected)
    {
        Assert.Equal(expected, SettingsValidator.ParsePersonalityProfile(input));
    }

    [Theory]
    [InlineData("Click", true, SoundCue.Click)]
    [InlineData("panic", true, SoundCue.Panic)]
    [InlineData("999", false, SoundCue.None)]
    [InlineData("-1", false, SoundCue.None)]
    [InlineData("", false, SoundCue.None)]
    [InlineData(null, false, SoundCue.None)]
    [InlineData("InvalidCue", false, SoundCue.None)]
    public void TryParseSoundCueRejectsUndefinedNumericAndInvalidNames(string? input, bool expectedSuccess, SoundCue expectedCue)
    {
        var ok = SettingsValidator.TryParseSoundCue(input, out var cue);
        Assert.Equal(expectedSuccess, ok);
        Assert.Equal(expectedCue, cue);
    }

    [Fact]
    public void PetFormRejectsUndefinedNumericEnumsInSettingsFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "DesktopCarEnumPetForm_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            var settingsPath = Path.Combine(tempDir, "settings.json");
            File.WriteAllText(settingsPath, "{\"IsMuted\":true,\"BehaviorMode\":\"999\",\"PersonalityProfile\":\"-1\"}");

            Exception? captured = null;
            var t = new Thread(() =>
            {
                try
                {
                    using var form = new PetForm(
                        settingsPath: settingsPath,
                        logDirectory: Path.Combine(tempDir, "logs"),
                        enableTrayIcon: false);
                    var simField = typeof(PetForm).GetField("_simulation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                    var sim = (CarSimulation)simField.GetValue(form)!;
                    Assert.Equal(BehaviorMode.Playful, sim.Snapshot.BehaviorMode);
                    Assert.Equal(PersonalityProfile.Balanced, sim.Snapshot.PersonalityProfile);
                    Assert.True(sim.Snapshot.IsMuted);
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            Assert.Null(captured);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [Fact]
    public void CarSimulationRejectsOutOfRangeEnumCasts()
    {
        var clock = new FixedTestClock();
        var sim = new CarSimulation(
            new SimulationOptions
            {
                BehaviorMode = (BehaviorMode)999,
                PersonalityProfile = (PersonalityProfile)(-1)
            },
            new SimulationInput(new Point(100, 100), new Rectangle(0, 0, 1920, 1040)),
            clock);

        Assert.Equal(BehaviorMode.Playful, sim.Snapshot.BehaviorMode);
        Assert.Equal(PersonalityProfile.Balanced, sim.Snapshot.PersonalityProfile);

        sim.SetBehaviorMode((BehaviorMode)999);
        sim.SetPersonalityProfile((PersonalityProfile)123);
        clock.Elapsed += CarSimulation.FixedStep;
        var snap = sim.Update(new SimulationInput(new Point(100, 100), new Rectangle(0, 0, 1920, 1040)));
        Assert.Equal(BehaviorMode.Playful, snap.BehaviorMode);
        Assert.Equal(PersonalityProfile.Balanced, snap.PersonalityProfile);
    }

    private sealed class FixedTestClock : ISimulationClock
    {
        public TimeSpan Elapsed { get; set; }
        public DateTime LocalNow { get; set; } = new(2026, 12, 17, 12, 0, 0);
    }
}

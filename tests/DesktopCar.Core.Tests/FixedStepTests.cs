using System.Drawing;
using DesktopCar.Core;
using Xunit;
using static DesktopCar.Core.Tests.SimulationTests;

namespace DesktopCar.Core.Tests;

public sealed class FixedStepTests
{
    private static (SimulationSnapshot Snapshot, SimulationEffect[] Effects) Run(params int[] intervals)
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.FollowCursor));
        var input = Input with { CursorPosition = new(1400, 650) };
        foreach (var ms in intervals)
        {
            clock.Elapsed += TimeSpan.FromMilliseconds(ms);
            car.Update(input);
        }
        return (car.Snapshot, car.DrainEffects().ToArray());
    }

    [Fact]
    public void DifferentHostIntervalsProduceIdenticalStateAndOrderedEffects()
    {
        var regular = Run(Enumerable.Repeat(16, 10).ToArray());
        var slow = Run(Enumerable.Repeat(32, 5).ToArray());
        var irregular = Run(1, 15, 9, 7, 24, 4, 16, 32, 13, 19, 20);
        Assert.Equal(regular.Snapshot, slow.Snapshot);
        Assert.Equal(regular.Snapshot, irregular.Snapshot);
        Assert.Equal(regular.Effects, slow.Effects);
        Assert.Equal(regular.Effects, irregular.Effects);
    }

    [Fact]
    public void LongIrregularRunMatchesRegularRun()
    {
        var random = new Random(101);
        var intervals = new List<int>();
        var remaining = 16000;
        while (remaining > 0)
        {
            var next = Math.Min(remaining, random.Next(1, 120));
            intervals.Add(next);
            remaining -= next;
        }
        var expected = Run(Enumerable.Repeat(16, 1000).ToArray());
        var actual = Run(intervals.ToArray());
        Assert.Equal(expected.Snapshot, actual.Snapshot);
        Assert.Equal(expected.Effects, actual.Effects);
    }

    [Fact]
    public void HalfStepsAccumulateAndZeroTimeDoesNotAdvance()
    {
        var (car, clock) = Create();
        var initial = car.Snapshot;
        car.Execute(new(SimulationCommandKind.FollowCursor));
        car.Update(Input);
        Assert.Equal(initial, car.Snapshot);
        Assert.Empty(car.DrainEffects());
        clock.Advance(.008);
        car.Update(Input);
        Assert.Equal(initial, car.Snapshot);
        clock.Advance(.008);
        car.Update(Input);
        Assert.Equal("FollowCursor", car.Snapshot.CurrentAction);
        Assert.NotEqual(initial.Fuel, car.Snapshot.Fuel);
    }

    [Fact]
    public void FractionalRemainderIsRetained()
    {
        var expected = Run(16, 16);
        var actual = Run(17, 14, 1);
        Assert.Equal(expected.Snapshot, actual.Snapshot);
        Assert.Equal(expected.Effects, actual.Effects);
    }

    [Fact]
    public void Exactly250MillisecondsIsAcceptedWithItsRemainder()
    {
        var expected = Run(Enumerable.Repeat(16, 16).ToArray());
        var actual = Run(250, 6);
        Assert.Equal(expected.Snapshot, actual.Snapshot);
        Assert.Equal(expected.Effects, actual.Effects);
    }

    [Theory]
    [InlineData(251)]
    [InlineData(3000)]
    [InlineData(3600000)]
    public void LongGapSkipsMovementFuelAndDeadlinesAndClearsRemainder(int gapMs)
    {
        var expected = Run(16);
        var actual = Run(8, gapMs, 8, 8);
        Assert.Equal(expected.Snapshot, actual.Snapshot);
        Assert.Equal(expected.Effects, actual.Effects);
    }

    [Fact]
    public void NoCatchUpWorkRemainsAfterLongGap()
    {
        var (car, clock) = Create();
        Step(car, clock);
        var before = car.Snapshot;
        clock.Advance(60);
        car.Update(Input);
        Assert.Equal(before, car.Snapshot);
        for (var i = 0; i < 20; i++) car.Update(Input);
        Assert.Equal(before, car.Snapshot);
    }

    [Fact]
    public void LargestAcceptedBatchRunsAtMostSixteenSteps()
    {
        Assert.Equal(16, CarSimulation.MaximumStepsPerUpdate);
        var expected = Run(Enumerable.Repeat(16, 16).ToArray());
        var batched = Run(15, 250);
        Assert.Equal(expected.Snapshot, batched.Snapshot);
        Assert.Equal(expected.Effects, batched.Effects);
        var expectedNext = Run(Enumerable.Repeat(16, 17).ToArray());
        var next = Run(15, 250, 7);
        Assert.Equal(expectedNext.Snapshot, next.Snapshot);
    }

    [Fact]
    public void BackwardsClockRebasesWithoutAdvancingOrKeepingRemainder()
    {
        var (car, clock) = Create();
        var initial = car.Snapshot;
        clock.Advance(.008); car.Update(Input);
        clock.Elapsed = TimeSpan.FromSeconds(-5);
        car.Update(Input);
        Assert.Equal(initial, car.Snapshot);
        clock.Advance(.008); car.Update(Input);
        Assert.Equal(initial, car.Snapshot);
        clock.Advance(.008); car.Update(Input);
        var (reference, referenceClock) = Create();
        Step(reference, referenceClock);
        Assert.Equal(reference.Snapshot, car.Snapshot);
    }

    [Fact]
    public void ArbitraryClockOriginDoesNotChangeSimulation()
    {
        var clock = new FakeClock { Elapsed = TimeSpan.FromDays(100) };
        var car = new CarSimulation(new() { CarSize = new(96, 96) }, Input, clock,
            new SystemRandomSource(new Random(42)));
        car.Start();
        Step(car, clock);
        var (reference, referenceClock) = Create();
        Step(reference, referenceClock);
        Assert.Equal(reference.Snapshot, car.Snapshot);
    }

    [Fact]
    public void CalendarChangesAffectOnlyLogTimestamps()
    {
        var (expected, normalClock) = Create();
        var (actual, changedClock) = Create();
        expected.Execute(new(SimulationCommandKind.FollowCursor));
        actual.Execute(new(SimulationCommandKind.FollowCursor));
        for (var i = 0; i < 100; i++)
        {
            changedClock.LocalNow = i % 2 == 0 ? new DateTime(2040, 1, 1) : new DateTime(1990, 1, 1);
            Step(expected, normalClock);
            Step(actual, changedClock);
            Assert.Equal(expected.Snapshot, actual.Snapshot);
            Assert.Equal(expected.DrainEffects().Select(e => (e.Kind, e.Value, e.Channel)),
                actual.DrainEffects().Select(e => (e.Kind, e.Value, e.Channel)));
        }
    }

    [Fact]
    public void RequestsAreAppliedInOrderOnlyAtNextStepIncludingWhilePaused()
    {
        var (car, clock) = Create();
        var before = car.Snapshot;
        car.SetBehaviorMode(BehaviorMode.Calm);
        car.SetBehaviorMode(BehaviorMode.Shy);
        car.SetPersonalityProfile(PersonalityProfile.Curious);
        car.SetMuted(true);
        car.SetMuted(false);
        car.Execute(new(SimulationCommandKind.FollowCursor));
        car.Execute(new(SimulationCommandKind.ResumeRoaming));
        Assert.Equal(before, car.Snapshot);
        Assert.Empty(car.DrainEffects());
        Step(car, clock, Input with { IsPaused = true });
        Assert.Equal(BehaviorMode.Shy, car.Snapshot.BehaviorMode);
        Assert.Equal(PersonalityProfile.Curious, car.Snapshot.PersonalityProfile);
        Assert.False(car.Snapshot.IsMuted);
        Assert.Null(car.Snapshot.CurrentAction);
        Assert.Equal(before.Position, car.Snapshot.Position);
        var effects = car.DrainEffects();
        Assert.Equal(5, effects.Count(e => e.Kind == SimulationEffectKind.SettingsChanged));
        Assert.Single(effects, e => e.Kind == SimulationEffectKind.StopSound);
    }

    [Fact]
    public void PendingCommandsSurviveDiscardedGap()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.FollowCursor));
        clock.Advance(30);
        car.Update(Input);
        Assert.Null(car.Snapshot.CurrentAction);
        Step(car, clock);
        Assert.Equal("FollowCursor", car.Snapshot.CurrentAction);
    }

    [Fact]
    public void PauseAndDragPositionAreImmediateWithoutTimeAdvance()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.FollowCursor));
        Step(car, clock);
        Assert.NotEqual(PointF.Empty, car.Snapshot.Velocity);
        car.SetPaused(true);
        Assert.Equal(PointF.Empty, car.Snapshot.Velocity);
        car.SetPosition(new(450, 600));
        Assert.Equal(new PointF(450, 600), car.Snapshot.Position);
    }

    [Fact]
    public void RapidMuteTogglesUseQueuedStateInsteadOfStaleSnapshot()
    {
        var (car, clock) = Create();
        car.ToggleMuted();
        car.ToggleMuted();
        Step(car, clock);
        Assert.False(car.Snapshot.IsMuted);
        Assert.Single(car.DrainEffects(), e => e.Kind == SimulationEffectKind.StopSound);
    }

    [Fact]
    public void SleepGapDoesNotExpireBoost()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.SpeedUp));
        Step(car, clock);
        clock.Advance(3600);
        car.Update(Input);
        Assert.Equal("Boost", car.Snapshot.CurrentAction);
        Step(car, clock);
        Assert.Equal("Boost", car.Snapshot.CurrentAction);
        Advance(car, clock, 1);
        Assert.Null(car.Snapshot.CurrentAction);
    }

    [Fact]
    public void SoundCooldownAndOrderedEffectsAreStableAcrossBatches()
    {
        static SimulationEffect[] Play(bool batched)
        {
            var (car, clock) = Create();
            var effects = new List<SimulationEffect>();
            car.Execute(new(SimulationCommandKind.ClickInteraction));
            Step(car, clock); effects.AddRange(car.DrainEffects());
            car.Execute(new(SimulationCommandKind.ClickInteraction));
            if (batched)
                for (var i = 0; i < 4; i++) { clock.Advance(.160); car.Update(Input); effects.AddRange(car.DrainEffects()); }
            else
                for (var i = 0; i < 40; i++) { Step(car, clock); effects.AddRange(car.DrainEffects()); }
            Assert.Single(effects, e => e.Kind == SimulationEffectKind.Sound);
            Step(car, clock); effects.AddRange(car.DrainEffects());
            Assert.Equal(2, effects.Count(e => e.Kind == SimulationEffectKind.Sound));
            return effects.ToArray();
        }
        Assert.Equal(Play(false), Play(true));
    }

    [Fact]
    public void BubbleLifetimeUsesSimulationTimeAndSurvivesCalendarChangeAndSleep()
    {
        var options = new SimulationOptions
        {
            CarSize = new(96, 96),
            EmotionIcons = Enum.GetValues<EmotionCategory>().ToDictionary(k => k, _ => new List<string> { "bubble.png" }),
            AvailableBubbleIcons = new HashSet<string> { "bubble.png" }
        };
        var (car, clock) = Create(options: options);
        for (var i = 0; i < 10000 && car.Snapshot.ActiveBubbleIcon == null; i++) Step(car, clock);
        Assert.Equal("bubble.png", car.Snapshot.ActiveBubbleIcon);
        var duration = car.Snapshot.BubbleRemaining;
        Assert.True(duration > TimeSpan.Zero);
        clock.LocalNow = new DateTime(2050, 1, 1);
        clock.Advance(3600);
        car.Update(Input);
        Assert.Equal(duration, car.Snapshot.BubbleRemaining);
        Step(car, clock);
        Assert.Equal(duration - CarSimulation.FixedStep, car.Snapshot.BubbleRemaining);
        Advance(car, clock, duration.TotalSeconds + .032);
        Assert.Equal(TimeSpan.Zero, car.Snapshot.BubbleRemaining);
        Assert.Null(car.Snapshot.ActiveBubbleIcon);
    }

    [Fact]
    public void SleepGapDoesNotChargeFuelButNormalPausedStepsDo()
    {
        var (car, clock) = Create();
        Advance(car, clock, 460, Input with { IsMenuOpen = true });
        Step(car, clock);
        Assert.Equal(PetState.SeekingCharge, car.Snapshot.State);
        car.SetPosition(car.Snapshot.Target);
        Step(car, clock);
        Assert.Equal(PetState.Charging, car.Snapshot.State);
        var before = car.Snapshot;
        clock.Advance(3600);
        car.Update(Input);
        Assert.Equal(before, car.Snapshot);
        Step(car, clock, Input with { IsPaused = true });
        Assert.Equal(before.Fuel + .2 * .016, car.Snapshot.Fuel, 8);
    }
}

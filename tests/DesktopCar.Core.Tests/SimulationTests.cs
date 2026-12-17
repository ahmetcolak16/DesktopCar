using System.Drawing;
using DesktopCar.Core;
using Xunit;

namespace DesktopCar.Core.Tests;

public sealed class SimulationTests
{
    internal static readonly SimulationInput Input = new(new(0, 0), new(0, 0, 1920, 1040));

    internal static (CarSimulation Car, FakeClock Clock) Create(IObstacleProvider? obstacles = null,
        IWorkAreaProvider? screens = null, SimulationOptions? options = null)
    {
        var clock = new FakeClock();
        var car = new CarSimulation(options ?? new() { CarSize = new(96, 96) }, Input, clock,
            new SystemRandomSource(new Random(42)), obstacles, screens);
        car.Start();
        car.DrainEffects();
        return (car, clock);
    }

    internal static SimulationSnapshot Step(CarSimulation car, FakeClock clock, SimulationInput? input = null)
    {
        clock.Advance(.016);
        return car.Update(input ?? Input);
    }

    internal static void Advance(CarSimulation car, FakeClock clock, double seconds, SimulationInput? input = null)
    {
        var ticks = TimeSpan.FromSeconds(seconds).Ticks;
        while (ticks > 0)
        {
            var next = Math.Min(ticks, CarSimulation.FixedStep.Ticks);
            clock.Elapsed += TimeSpan.FromTicks(next);
            car.Update(input ?? Input);
            ticks -= next;
        }
    }

    [Fact]
    public void SelectedScreenPointIsConvertedToClampedTopLeft()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.GoToPoint, new(1400, 700)));
        Step(car, clock);
        Assert.Equal(new PointF(1352, 652), car.Snapshot.Target);
        Assert.Equal("GoToPoint", car.Snapshot.CurrentAction);
        Assert.Equal(PetState.GoToTarget, car.Snapshot.State);
    }

    [Fact]
    public void ArrivalCompletesCommand()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.GoToPoint, new(1400, 700)));
        Step(car, clock);
        car.SetPosition(car.Snapshot.Target);

        Step(car, clock);
        Assert.Null(car.Snapshot.CurrentAction);
        Assert.Equal(PetState.Idle, car.Snapshot.State);
    }

    [Fact]
    public void CommandTimeoutCompletesWithoutReachingDestination()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.GoToPoint, new(1400, 700)));
        Step(car, clock);
        Advance(car, clock, 100, Input with { IsMenuOpen = true });
        Step(car, clock);
        Assert.Null(car.Snapshot.CurrentAction);
    }

    [Fact]
    public void ManualReplacementClearsPendingCommands()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.HalfCircle));
        Step(car, clock);
        car.Execute(new(SimulationCommandKind.FullCircle));
        Step(car, clock);
        Assert.Equal(1, car.Snapshot.QueuedActionCount);
        car.Execute(new(SimulationCommandKind.FollowCursor));
        Step(car, clock);
        Assert.Equal("FollowCursor", car.Snapshot.CurrentAction);
        Assert.Equal(0, car.Snapshot.QueuedActionCount);
        car.Execute(new(SimulationCommandKind.FleeCursor));
        Step(car, clock);
        Assert.Equal("FleeCursor", car.Snapshot.CurrentAction);
        car.Execute(new(SimulationCommandKind.ResumeRoaming));
        Step(car, clock);
        Assert.Null(car.Snapshot.CurrentAction);
        Assert.Equal(PetState.Roaming, car.Snapshot.State);
    }

    [Theory]
    [InlineData(SimulationCommandKind.HalfCircle)]
    [InlineData(SimulationCommandKind.FullCircle)]
    [InlineData(SimulationCommandKind.SpeedUp)]
    public void FiniteCommandsComplete(SimulationCommandKind kind)
    {
        var (car, clock) = Create();
        car.Execute(new(kind));
        Step(car, clock);
        for (var frame = 0; frame < 2000 && car.Snapshot.CurrentAction != null; frame++)
        {

            Step(car, clock);
            car.DrainEffects();
        }
        Assert.Null(car.Snapshot.CurrentAction);
    }

    [Theory]
    [InlineData(SimulationCommandKind.FollowCursor, "FollowCursor")]
    [InlineData(SimulationCommandKind.FleeCursor, "FleeCursor")]
    public void CursorCommandsPersistUntilCancelled(SimulationCommandKind kind, string name)
    {
        var (car, clock) = Create();
        car.Execute(new(kind));
        Step(car, clock);
        for (var i = 0; i < 1000; i++)
        {

            Step(car, clock, Input with { CursorPosition = new(1300, 500) });
            car.DrainEffects();
        }
        Assert.Equal(name, car.Snapshot.CurrentAction);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void BlockedFramesFreezeMovementButStillConsumeFuel(bool pause, bool menu, bool drag)
    {
        var (car, clock) = Create();
        var before = car.Snapshot;
        car.SetPaused(pause);
        Advance(car, clock, 10, Input with { IsPaused = pause, IsMenuOpen = menu, IsDragging = drag });
        Assert.Equal(before.Position, car.Snapshot.Position);
        Assert.Equal(before.Fuel - 2, car.Snapshot.Fuel, 8);
        Assert.Equal(before.State, car.Snapshot.State);
    }

    [Fact]
    public void ExpiredCommandWaitsUntilMenuCloses()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.SpeedUp));
        Step(car, clock);
        Advance(car, clock, 5, Input with { IsMenuOpen = true });
        Assert.Equal("Boost", car.Snapshot.CurrentAction);
        Step(car, clock);
        Assert.Null(car.Snapshot.CurrentAction);
    }

    [Fact]
    public void LowFuelInterruptsCommandsAndChargingResumesRoaming()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.FollowCursor));
        Step(car, clock);
        Advance(car, clock, 460, Input with { IsMenuOpen = true });
        Step(car, clock);
        Assert.Equal(PetState.SeekingCharge, car.Snapshot.State);
        Assert.Null(car.Snapshot.CurrentAction);
        Assert.Equal(0, car.Snapshot.QueuedActionCount);
        car.SetPosition(car.Snapshot.Target);

        Step(car, clock);
        Assert.Equal(PetState.Charging, car.Snapshot.State);
        for (var i = 0; i < 40000 && car.Snapshot.State == PetState.Charging; i++) Step(car, clock);
        Assert.Equal(100, car.Snapshot.Fuel);
        Assert.NotEqual(PetState.Charging, car.Snapshot.State);
    }

    [Fact]
    public void PauseDoesNotStopExistingCharging()
    {
        var (car, clock) = Create();
        Advance(car, clock, 460, Input with { IsMenuOpen = true });
        Step(car, clock);
        car.SetPosition(car.Snapshot.Target);
        Step(car, clock);
        Assert.Equal(PetState.Charging, car.Snapshot.State);
        car.SetPaused(true);
        var before = car.Snapshot.Fuel;
        Advance(car, clock, 10, Input with { IsPaused = true });
        Assert.Equal(before + 2, car.Snapshot.Fuel, 8);
    }

    private static readonly string[] ExpectedFollowResumeLogs = new[] { "enter follow", "resume roaming" };

    [Fact]
    public void EffectsAreOrderedAndDrainedOnce()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.FollowCursor));
        Step(car, clock);
        car.Execute(new(SimulationCommandKind.ResumeRoaming));
        Step(car, clock);
        var effects = car.DrainEffects();
        Assert.Equal(ExpectedFollowResumeLogs, effects
            .Where(e => e.Kind == SimulationEffectKind.Log && e.Channel == "CursorBehavior" && (e.Value == "enter follow" || e.Value == "resume roaming"))
            .Select(e => e.Value));
        Assert.All(effects, e => Assert.Equal(clock.LocalNow, e.Timestamp));
        Assert.Empty(car.DrainEffects());
    }

    [Fact]
    public void MutingSuppressesPendingSound()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.ClickInteraction));
        car.SetMuted(true);

        Step(car, clock);
        Assert.DoesNotContain(car.DrainEffects(), e => e.Kind == SimulationEffectKind.Sound);
    }

    [Fact]
    public void ManualAvoidanceQueriesInjectedEnvironment()
    {
        var obstacles = new CountingObstacles();
        var (car, clock) = Create(obstacles);
        car.Execute(new(SimulationCommandKind.GoToPoint, new(1600, 472)));
        Step(car, clock);
        for (var i = 0; i < 100; i++) { Step(car, clock); }
        Assert.True(obstacles.Queries > 0);
    }

    [Fact]
    public void MovementUsesScreenAtCarRatherThanAlwaysPrimaryScreen()
    {
        var (car, clock) = Create(screens: new SecondaryScreen());
        car.SetPosition(new(-1200, 400));
        car.Execute(new(SimulationCommandKind.GoToPoint, new(-500, 600)));
        Step(car, clock);

        Step(car, clock);
        Assert.InRange(car.Snapshot.Position.X, -1904, -112);
    }

    [Fact]
    public void ExternalSnapshotCannotMutateSimulation()
    {
        var (car, clock) = Create();
        var original = car.Snapshot;
        var edited = original with { Fuel = 0, Position = new(0, 0) };
        Assert.NotEqual(edited, car.Snapshot);
        Assert.Equal(original, car.Snapshot);
    }

    [Fact]
    public void CoreHasNoWindowsFormsDrawingOrPlatformReferences()
    {
        var references = typeof(CarSimulation).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
        Assert.DoesNotContain("System.Windows.Forms", references);
        Assert.DoesNotContain("System.Drawing.Common", references);
        Assert.DoesNotContain(typeof(CarSimulation).Assembly.GetTypes(), t => t.BaseType?.Name == "Form");
    }

    private sealed class CountingObstacles : IObstacleProvider
    {
        public int Queries;
        public IEnumerable<Obstacle> GetObstacles() { Queries++; return Array.Empty<Obstacle>(); }
    }

    private sealed class SecondaryScreen : IWorkAreaProvider
    {
        public Rectangle GetWorkArea(Point point) => new(-1920, 0, 1920, 1040);
    }
}

internal sealed class FakeClock : ISimulationClock
{
    public TimeSpan Elapsed { get; set; }
    public DateTime LocalNow { get; set; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public void Advance(double seconds) => Elapsed += TimeSpan.FromSeconds(seconds);
}

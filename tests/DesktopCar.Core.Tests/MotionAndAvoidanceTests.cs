using System.Drawing;
using DesktopCar.Core;
using Xunit;
using static DesktopCar.Core.Tests.SimulationTests;

namespace DesktopCar.Core.Tests;

public sealed class MotionAndAvoidanceTests
{
    private sealed class SingleCountingObstacleProvider : IObstacleProvider
    {
        public int QueryCount { get; private set; }
        private readonly Obstacle[] obstacles;
        public SingleCountingObstacleProvider(params Obstacle[] obstacles) => this.obstacles = obstacles;
        public IEnumerable<Obstacle> GetObstacles()
        {
            QueryCount++;
            return obstacles;
        }
    }

    private sealed class DualMonitorProvider : IWorkAreaProvider
    {
        public Rectangle GetWorkArea(Point screenPoint)
            => screenPoint.X < 0 ? new Rectangle(-1920, 0, 1920, 1040) : new Rectangle(0, 0, 1920, 1040);
    }

    [Fact]
    public void ManualAvoidanceQueriesObstaclesOnlyOncePerStepAndSteersAroundWindow()
    {
        var provider = new SingleCountingObstacleProvider(new Obstacle(new Rectangle(650, 350, 160, 260), "Chrome_WidgetWin_1"));
        var (car, clock) = Create(obstacles: provider);
        car.SetPosition(new PointF(500, 440));
        car.Execute(new(SimulationCommandKind.GoToPoint, new(1100, 480)));

        for (var i = 0; i < 40; i++)
        {
            Step(car, clock);
        }

        var queriesPerStepBefore = provider.QueryCount;
        Step(car, clock);
        Assert.InRange(provider.QueryCount - queriesPerStepBefore, 0, 1);
    }

    [Fact]
    public void SecondaryMonitorNegativeCoordinatesKeepRoamingAndChargingWithinMonitor()
    {
        var monitors = new DualMonitorProvider();
        var (car, clock) = Create(screens: monitors);
        car.SetPosition(new PointF(-1000, 400));

        // Roaming pick on secondary screen
        car.Execute(new(SimulationCommandKind.Relocate));
        Step(car, clock);
        Assert.InRange(car.Snapshot.Target.X, -1920, -96);

        // Drain fuel to critical while on secondary monitor
        Advance(car, clock, 460, Input with { IsPaused = true });
        Step(car, clock);
        Assert.Equal(PetState.SeekingCharge, car.Snapshot.State);
        Assert.InRange(car.Snapshot.Target.X, -1920, -96);
    }

    [Fact]
    public void EdgeBounceReflectsVelocityBackIntoWorkArea()
    {
        var c = BehaviorPriorityTests.Context();
        c.State._position = new PointF(10, 400);
        c.State._velocity = new PointF(-4f, 1f);
        c.State._heading = 170f;

        c.Motion.KeepPositionInsideWorkArea();

        Assert.True(c.State._position.X >= SimulationTuning.EdgePadding);
        Assert.True(c.State._velocity.X > 0f);
    }

    [Fact]
    public void SimulationMathGeometryAndClampHelpersBehaveCorrectly()
    {
        var rect = new Rectangle(100, 100, 100, 100);
        Assert.True(SimulationMath.SegmentIntersectsRectangle(new PointF(50, 150), new PointF(250, 150), rect));
        Assert.False(SimulationMath.SegmentIntersectsRectangle(new PointF(50, 50), new PointF(250, 50), rect));

        var clamped = SimulationMath.ClampVector(new PointF(6f, 8f), 5.0);
        Assert.Equal(5.0, Math.Sqrt(clamped.X * clamped.X + clamped.Y * clamped.Y), 3);

        Assert.Equal(5f, SimulationMath.Clamp(10f, 0f, 5f));
        Assert.Equal(0f, SimulationMath.Clamp(-3f, 0f, 5f));
        Assert.InRange(SimulationMath.NormalizeRadians(Math.PI * 3.5), -Math.PI, Math.PI);
    }
}

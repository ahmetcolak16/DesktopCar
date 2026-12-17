using System.Drawing;
using DesktopCar.Core;
using Xunit;
using static DesktopCar.Core.Tests.SimulationTests;

namespace DesktopCar.Core.Tests;

public sealed class MultiMonitorTests
{
    private sealed class DynamicWorkAreaProvider : IWorkAreaProvider
    {
        public List<Rectangle> Areas { get; }
        public bool ReportAllAreas { get; set; } = true;

        public DynamicWorkAreaProvider(params Rectangle[] areas)
            => Areas = new List<Rectangle>(areas);

        public IReadOnlyList<Rectangle> GetAllWorkAreas()
            => ReportAllAreas ? Areas : Array.Empty<Rectangle>();

        public Rectangle GetWorkArea(Point screenPoint)
        {
            foreach (var area in Areas)
            {
                if (area.Contains(screenPoint))
                {
                    return area;
                }
            }

            if (Areas.Count == 0)
            {
                return new Rectangle(0, 0, 1920, 1040);
            }

            var best = Areas[0];
            var bestDist = double.MaxValue;
            foreach (var area in Areas)
            {
                var cx = Math.Clamp(screenPoint.X, area.Left, area.Right);
                var cy = Math.Clamp(screenPoint.Y, area.Top, area.Bottom);
                var dx = screenPoint.X - cx;
                var dy = screenPoint.Y - cy;
                var dist = (dx * dx) + (dy * dy);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = area;
                }
            }

            return best;
        }
    }

    private sealed class StaticObstacleProvider : IObstacleProvider
    {
        private readonly Obstacle[] _obstacles;
        public StaticObstacleProvider(params Obstacle[] obstacles) => _obstacles = obstacles;
        public IEnumerable<Obstacle> GetObstacles() => _obstacles;
    }

    private static bool IsInsideAnyAreaOrBridge(PointF pos, Size carSize, List<Rectangle> areas)
    {
        for (var i = 0; i < areas.Count; i++)
        {
            if (WorkAreaNavigator.GetInnerBounds(areas[i], carSize).Contains(pos))
            {
                return true;
            }
        }

        for (var i = 0; i < areas.Count; i++)
        {
            for (var j = i + 1; j < areas.Count; j++)
            {
                if (WorkAreaNavigator.TryCreateBridge(areas, i, j, carSize, out var bridge) &&
                    bridge.Bounds.Contains(pos))
                {
                    return true;
                }
            }
        }

        return false;
    }

    [Fact]
    public void GoToPointRightMonitorComputesExactTargetAndArrives()
    {
        var monitors = new DynamicWorkAreaProvider(
            new Rectangle(0, 0, 1920, 1080),
            new Rectangle(1920, 0, 1920, 1080));
        var (car, clock) = Create(screens: monitors);
        car.SetPosition(new PointF(500, 500));

        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(2500, 500)));
        Step(car, clock);

        // Exact bug reproduction check: expected (2452, 452), previously clamped to (1808, 452)
        Assert.Equal(2452f, car.Snapshot.Target.X, 1);
        Assert.Equal(452f, car.Snapshot.Target.Y, 1);

        var arrived = false;
        for (var i = 0; i < 1200; i++)
        {
            var snap = Step(car, clock);
            Assert.True(IsInsideAnyAreaOrBridge(snap.Position, new Size(96, 96), monitors.Areas),
                $"Car left valid screen area at step {i}: {snap.Position}");
            if (SimulationMath.Distance(snap.Position, new PointF(2452f, 452f)) < 35.0)
            {
                arrived = true;
                break;
            }
        }

        Assert.True(arrived, $"Car failed to reach right monitor target; final position={car.Snapshot.Position}");
    }

    [Fact]
    public void GoToPointLegacyProviderWithoutGetAllWorkAreasStillCrossesToRightMonitor()
    {
        var monitors = new DynamicWorkAreaProvider(
            new Rectangle(0, 0, 1920, 1080),
            new Rectangle(1920, 0, 1920, 1080))
        {
            ReportAllAreas = false
        };
        var (car, clock) = Create(screens: monitors);
        car.SetPosition(new PointF(500, 500));

        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(2500, 500)));
        Step(car, clock);
        Assert.Equal(2452f, car.Snapshot.Target.X, 1);

        for (var i = 0; i < 1000; i++)
        {
            Step(car, clock);
            if (SimulationMath.Distance(car.Snapshot.Position, new PointF(2452f, 452f)) < 35.0)
            {
                break;
            }
        }

        Assert.True(car.Snapshot.Position.X > 2350f, $"Expected arrival on monitor 2, got {car.Snapshot.Position}");
    }

    [Fact]
    public void GoToPointLeftMonitorNegativeCoordinatesCrossesAndArrives()
    {
        var monitors = new DynamicWorkAreaProvider(
            new Rectangle(-1920, 0, 1920, 1040),
            new Rectangle(0, 0, 1920, 1040));
        var (car, clock) = Create(screens: monitors);
        car.SetPosition(new PointF(400, 500));

        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(-900, 400)));
        Step(car, clock);

        Assert.Equal(-948f, car.Snapshot.Target.X, 1);
        Assert.Equal(352f, car.Snapshot.Target.Y, 1);

        var arrived = false;
        for (var i = 0; i < 1200; i++)
        {
            var snap = Step(car, clock);
            if (SimulationMath.Distance(snap.Position, new PointF(-948f, 352f)) < 35.0)
            {
                arrived = true;
                break;
            }
        }

        Assert.True(arrived, $"Car failed to reach negative-X left monitor; pos={car.Snapshot.Position}");
    }

    [Fact]
    public void GoToPointTopAndBottomMonitorsWithTaskbarSeamGapCrossesBothDirections()
    {
        // Top monitor has bottom taskbar (40px gap: Bottom=-40 to Top=0)
        // Primary monitor has bottom taskbar (40px gap: Bottom=1040 to Top=1080)
        var monitors = new DynamicWorkAreaProvider(
            new Rectangle(0, -1080, 1920, 1040),
            new Rectangle(0, 0, 1920, 1040),
            new Rectangle(0, 1080, 1920, 1040));
        var (car, clock) = Create(screens: monitors);
        car.SetPosition(new PointF(900, 500));

        // Move up to top monitor (negative Y)
        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(900, -500)));
        for (var i = 0; i < 1000; i++)
        {
            Step(car, clock);
            if (SimulationMath.Distance(car.Snapshot.Position, new PointF(852f, -548f)) < 35.0)
            {
                break;
            }
        }

        Assert.True(car.Snapshot.Position.Y < -450f, $"Failed to reach top monitor; pos={car.Snapshot.Position}");

        // Now move down across primary all the way to bottom monitor (2-hop vertical crossing!)
        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(900, 1500)));
        for (var i = 0; i < 1800; i++)
        {
            Step(car, clock);
            if (SimulationMath.Distance(car.Snapshot.Position, new PointF(852f, 1452f)) < 35.0)
            {
                break;
            }
        }

        Assert.True(car.Snapshot.Position.Y > 1380f, $"Failed to reach bottom monitor; pos={car.Snapshot.Position}");
    }

    [Fact]
    public void GoToPointDifferentResolutionsLShapedDeadZoneNavigatesAroundVoidAndArrives()
    {
        // Monitor 1: 1920x1040, Monitor 2: shorter 1280x680 on right -> dead zone at x>=1920, y>=680
        var monitors = new DynamicWorkAreaProvider(
            new Rectangle(0, 0, 1920, 1040),
            new Rectangle(1920, 0, 1280, 680));
        var (car, clock) = Create(screens: monitors);
        // Start deep inside Monitor 1's lower-right corner (below Monitor 2's bottom edge)
        car.SetPosition(new PointF(1750, 900));

        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(2300, 400)));
        Step(car, clock);
        Assert.Equal(2252f, car.Snapshot.Target.X, 1);
        Assert.Equal(352f, car.Snapshot.Target.Y, 1);

        var arrived = false;
        for (var i = 0; i < 1400; i++)
        {
            var snap = Step(car, clock);
            // Verify car NEVER enters the dead zone below Monitor 2
            var inDeadZone = snap.Position.X > 1808.5f && snap.Position.Y > 568.5f;
            Assert.False(inDeadZone, $"Car entered L-shaped dead zone at step {i}: {snap.Position}");
            Assert.True(IsInsideAnyAreaOrBridge(snap.Position, new Size(96, 96), monitors.Areas),
                $"Car outside valid region at step {i}: {snap.Position}");

            if (SimulationMath.Distance(snap.Position, new PointF(2252f, 352f)) < 35.0)
            {
                arrived = true;
                break;
            }
        }

        Assert.True(arrived, $"Car got stuck navigating L-shaped dead zone; pos={car.Snapshot.Position}");
    }

    [Fact]
    public void GoToPointDifferentDpiAndTaskbarWorkAreasRespectsTaskbarsAndArrives()
    {
        // Monitor 1 (100% DPI, bottom taskbar 40px): [0, 0, 1920, 1040]
        // Monitor 2 (200% DPI, top taskbar 80px, larger physical pixel height): [1920, 80, 3840, 2080]
        var monitors = new DynamicWorkAreaProvider(
            new Rectangle(0, 0, 1920, 1040),
            new Rectangle(1920, 80, 3840, 2080));
        var (car, clock) = Create(screens: monitors);
        car.SetPosition(new PointF(1500, 500));

        // Click near top edge of Monitor 2 (y=90 -> top-left y=42, must clamp below Monitor 2 top taskbar: 80 + 16 = 96)
        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(2600, 90)));
        Step(car, clock);

        Assert.Equal(2552f, car.Snapshot.Target.X, 1);
        Assert.Equal(96f, car.Snapshot.Target.Y, 1);

        var arrived = false;
        for (var i = 0; i < 1200; i++)
        {
            var snap = Step(car, clock);
            if (snap.Position.X >= 1920)
            {
                Assert.True(snap.Position.Y >= 95.5f, $"Car violated Monitor 2 top taskbar: {snap.Position}");
            }

            if (SimulationMath.Distance(snap.Position, new PointF(2552f, 96f)) < 35.0)
            {
                arrived = true;
                break;
            }
        }

        Assert.True(arrived, $"Car failed to reach high-DPI monitor target; pos={car.Snapshot.Position}");
    }

    [Fact]
    public void MonitorDisconnectedDuringTransitAndOnSecondaryRecoversCleanlyToRemainingMonitor()
    {
        var monitor1 = new Rectangle(0, 0, 1920, 1040);
        var monitor2 = new Rectangle(1920, 0, 1920, 1040);
        var monitors = new DynamicWorkAreaProvider(monitor1, monitor2);
        var (car, clock) = Create(screens: monitors);
        car.SetPosition(new PointF(1400, 500));

        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(2800, 500)));
        for (var i = 0; i < 200; i++)
        {
            Step(car, clock);
        }

        // Disconnect Monitor 2 while car is heading toward (or already on) Monitor 2
        monitors.Areas.Remove(monitor2);
        Step(car, clock);

        var inner1 = WorkAreaNavigator.GetInnerBounds(monitor1, new Size(96, 96));
        Assert.True(inner1.Contains(car.Snapshot.Target), $"Target stayed on disconnected monitor: {car.Snapshot.Target}");
        Assert.True(inner1.Contains(car.Snapshot.Position), $"Car stayed on disconnected monitor: {car.Snapshot.Position}");

        // Also test when car is deep on Monitor 2 and Monitor 2 disconnects
        monitors.Areas.Add(monitor2);
        car.SetPosition(new PointF(3000, 500));
        monitors.Areas.Remove(monitor2);
        Step(car, clock);

        Assert.True(inner1.Contains(car.Snapshot.Position), $"Stranded car not pulled back to Monitor 1: {car.Snapshot.Position}");
    }

    [Fact]
    public void CriticalFuelDuringCrossMonitorTransitCancelsGoToAndReachesCharger()
    {
        var monitors = new DynamicWorkAreaProvider(
            new Rectangle(0, 0, 1920, 1040),
            new Rectangle(1920, 0, 1920, 1040));
        var (car, clock) = Create(screens: monitors);
        car.SetPosition(new PointF(1700, 500));

        // Drain fuel just above critical threshold so critical fuel hits during transit
        Advance(car, clock, 446, Input with { IsPaused = true });
        Assert.InRange(car.Snapshot.Fuel, SimulationConstants.CriticalFuelThreshold + 0.1, SimulationConstants.CriticalFuelThreshold + 2.5);

        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(2600, 500)));
        var enteredSeekingCharge = false;
        var enteredCharging = false;
        for (var i = 0; i < 2000; i++)
        {
            var snap = Step(car, clock);
            if (snap.State == PetState.SeekingCharge) enteredSeekingCharge = true;
            if (snap.State == PetState.Charging)
            {
                enteredCharging = true;
                break;
            }
        }

        Assert.True(enteredSeekingCharge, "Critical fuel should interrupt cross-monitor transit");
        Assert.True(enteredCharging, $"Car should reach charger cleanly; state={car.Snapshot.State}, pos={car.Snapshot.Position}");
    }

    [Fact]
    public void UnreachableTargetDeadZoneAndDetachedIslandClampsToNearestReachableMonitor()
    {
        // Detached island monitor 600px away (> MaxSeamGapPixels) with no connecting bridge
        var monitor1 = new Rectangle(0, 0, 1920, 1040);
        var detachedIsland = new Rectangle(2600, 0, 1920, 1040);
        var monitors = new DynamicWorkAreaProvider(monitor1, detachedIsland);
        var (car, clock) = Create(screens: monitors);
        car.SetPosition(new PointF(500, 500));

        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(3200, 500)));
        Step(car, clock);

        var inner1 = WorkAreaNavigator.GetInnerBounds(monitor1, new Size(96, 96));
        Assert.True(inner1.Contains(car.Snapshot.Target), $"Unreachable island target should clamp to reachable monitor 1: {car.Snapshot.Target}");

        // Also test clicking in empty L-shaped void above/below monitors
        var lMonitors = new DynamicWorkAreaProvider(
            new Rectangle(0, 0, 1920, 1040),
            new Rectangle(1920, 0, 1280, 680));
        var (car2, clock2) = Create(screens: lMonitors);
        car2.SetPosition(new PointF(500, 500));
        // Dead zone point (2500, 950) is below Monitor 2
        car2.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(2500, 950)));
        Step(car2, clock2);
        Assert.True(IsInsideAnyAreaOrBridge(car2.Snapshot.Target, new Size(96, 96), lMonitors.Areas),
            $"Dead-zone click must clamp into a valid monitor: {car2.Snapshot.Target}");
    }

    [Fact]
    public void FollowCursorAcrossMonitorsFollowsCursorOntoSecondMonitor()
    {
        var monitors = new DynamicWorkAreaProvider(
            new Rectangle(0, 0, 1920, 1040),
            new Rectangle(1920, 0, 1920, 1040));
        var (car, clock) = Create(screens: monitors);
        car.SetPosition(new PointF(1400, 500));

        var cursorOnMonitor2 = new Point(2500, 500);
        car.Execute(new SimulationCommand(SimulationCommandKind.FollowCursor));
        for (var i = 0; i < 800; i++)
        {
            Step(car, clock, Input with { CursorPosition = cursorOnMonitor2 });
        }

        Assert.True(car.Snapshot.Position.X > 2200f, $"Car should follow cursor onto Monitor 2; pos={car.Snapshot.Position}");
    }

    [Fact]
    public void GoToPointCrossMonitorWithObstacleNearSeamAvoidsAndArrives()
    {
        var monitors = new DynamicWorkAreaProvider(
            new Rectangle(0, 0, 1920, 1040),
            new Rectangle(1920, 0, 1920, 1040));
        var obstacles = new StaticObstacleProvider(new Obstacle(new Rectangle(1860, 420, 120, 180), "Notepad"));
        var (car, clock) = Create(obstacles: obstacles, screens: monitors);
        car.SetPosition(new PointF(1500, 460));

        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(2400, 500)));
        var arrived = false;
        for (var i = 0; i < 1200; i++)
        {
            var snap = Step(car, clock);
            if (SimulationMath.Distance(snap.Position, new PointF(2352f, 452f)) < 35.0)
            {
                arrived = true;
                break;
            }
        }

        Assert.True(arrived, $"Car failed to navigate around seam obstacle; pos={car.Snapshot.Position}");
    }

    [Fact]
    public void SingleMonitorGoToPointClampsWithinSingleWorkAreaWithoutRegression()
    {
        var monitor1 = new Rectangle(0, 0, 1920, 1040);
        var monitors = new DynamicWorkAreaProvider(monitor1);
        var (car, clock) = Create(screens: monitors);
        car.SetPosition(new PointF(500, 500));

        car.Execute(new SimulationCommand(SimulationCommandKind.GoToPoint, new PointF(2500, 500)));
        Step(car, clock);

        // Single monitor must still clamp to 1920 - 96 - 16 = 1808
        Assert.Equal(1808f, car.Snapshot.Target.X, 1);
        Assert.Equal(452f, car.Snapshot.Target.Y, 1);
    }
}

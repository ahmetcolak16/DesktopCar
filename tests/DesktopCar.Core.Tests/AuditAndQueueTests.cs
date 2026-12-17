using System.Drawing;
using DesktopCar.Core;
using Xunit;
using static DesktopCar.Core.Tests.SimulationTests;

namespace DesktopCar.Core.Tests;

public sealed class AuditAndQueueTests
{
    [Fact]
    public void Audit01ActionSchedulerCapsQueuedActionsAtMaxQueuedActions()
    {
        var (car, clock) = Create();
        for (var i = 0; i < 30; i++)
        {
            car.Execute(new SimulationCommand(SimulationCommandKind.HalfCircle));
        }

        Step(car, clock);

        Assert.Equal("HalfCircle", car.Snapshot.CurrentAction);
        Assert.Equal(ActionScheduler.MaxQueuedActions, car.Snapshot.QueuedActionCount);
        var effects = car.DrainEffects();
        Assert.Contains(effects, e => e.Kind == SimulationEffectKind.Log && e.Value.Contains("action queue full"));
    }

    [Fact]
    public void Audit01CarSimulationCapsPendingRequestsAndPreservesLatestIntent()
    {
        var (car, clock) = Create();
        // Spam > MaxPendingRequests before stepping
        for (var i = 0; i < CarSimulation.MaxPendingRequests + 25; i++)
        {
            car.SetBehaviorMode(i % 2 == 0 ? BehaviorMode.Calm : BehaviorMode.Shy);
        }

        car.SetBehaviorMode(BehaviorMode.Shy);
        Step(car, clock);

        Assert.Equal(BehaviorMode.Shy, car.Snapshot.BehaviorMode);
    }

    [Fact]
    public void Perf01SnapshotIsCachedBetweenMutationsAndRefreshedOnStateChange()
    {
        var (car, clock) = Create();
        var s1 = car.Snapshot;
        var s2 = car.Snapshot;
        Assert.Same(s1, s2);

        // Update with zero elapsed time returns same cached immutable instance
        var s3 = car.Update(Input);
        Assert.Same(s1, s3);

        // Update after OS sleep gap (> MaximumAcceptedGap) drops gap and returns same cached instance
        clock.Advance(10_000);
        var s4 = car.Update(Input);
        Assert.Same(s1, s4);

        // SetPosition invalidates cache
        car.SetPosition(new PointF(321, 234));
        var s5 = car.Snapshot;
        Assert.NotSame(s1, s5);
        Assert.Equal(321f, s5.Position.X);

        // SetPaused invalidates cache
        car.SetPaused(true);
        var s6 = car.Snapshot;
        Assert.NotSame(s5, s6);

        // Stepping invalidates cache and produces updated snapshot
        car.SetPaused(false);
        var s7 = Step(car, clock);
        Assert.NotSame(s6, s7);
        Assert.Same(s7, car.Snapshot);
    }

    [Fact]
    public void WorkAreaNavigatorHandlesMultiHopThreeMonitorsAndInterveningMonitorCheck()
    {
        // 3 horizontally arranged monitors: M0 -> M1 -> M2
        var areas = new[]
        {
            new Rectangle(0, 0, 1920, 1040),
            new Rectangle(1920, 0, 1920, 1040),
            new Rectangle(3840, 0, 1920, 1040)
        };
        var carSize = new Size(96, 96);

        Assert.True(WorkAreaNavigator.TryFindFirstHop(areas, 0, 2, carSize, out var nextHop, out var bridge));
        Assert.Equal(1, nextHop);
        Assert.Equal(BridgeAxis.Horizontal, bridge.Axis);
        Assert.Equal(1, bridge.Direction);

        // Intervening monitor blocks direct jump between M0 and M2 even if gap <= 120
        var tightlyPacked = new[]
        {
            new Rectangle(0, 0, 1000, 1000),
            new Rectangle(1000, 0, 80, 1000), // narrow middle monitor
            new Rectangle(1080, 0, 1000, 1000)
        };
        Assert.False(WorkAreaNavigator.TryCreateBridge(tightlyPacked, 0, 2, carSize, out _));

        // Vertical intervening monitor check
        var verticalPacked = new[]
        {
            new Rectangle(0, 0, 1000, 1000),
            new Rectangle(0, 1000, 1000, 80),
            new Rectangle(0, 1080, 1000, 1000)
        };
        Assert.False(WorkAreaNavigator.TryCreateBridge(verticalPacked, 0, 2, carSize, out _));

        // Raw fallback overlap when monitors barely touch by car height (96px)
        var narrowOverlap = new[]
        {
            new Rectangle(0, 0, 1000, 1000),
            new Rectangle(1000, 890, 1000, 1000) // overlap = [890..1000] = 110px (< 96 + 32 = 128px padded, >= 96px raw)
        };
        Assert.True(WorkAreaNavigator.TryCreateBridge(narrowOverlap, 0, 1, carSize, out var narrowBridge));
        Assert.Equal(890f, narrowBridge.Bounds.MinY);
        Assert.Equal(904f, narrowBridge.Bounds.MaxY);

        // Empty areas edge cases
        Assert.Equal(-1, WorkAreaNavigator.FindMonitorIndex(Array.Empty<Rectangle>(), new PointF(10, 10)));
        Assert.Equal(new PointF(5, 5), WorkAreaNavigator.ClampTarget(new PointF(5, 5), new PointF(5, 5), carSize, Array.Empty<Rectangle>(), true));
    }
}

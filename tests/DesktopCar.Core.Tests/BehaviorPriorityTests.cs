using System.Drawing;
using DesktopCar.Core;
using Xunit;
using static DesktopCar.Core.Tests.SimulationTests;

namespace DesktopCar.Core.Tests;

public sealed class BehaviorPriorityTests
{
    [Theory]
    [InlineData(BehaviorOwner.Autonomous, BehaviorOwner.Autonomous, true)]
    [InlineData(BehaviorOwner.Autonomous, BehaviorOwner.AutomaticPanic, false)]
    [InlineData(BehaviorOwner.Autonomous, BehaviorOwner.UserCommand, false)]
    [InlineData(BehaviorOwner.Autonomous, BehaviorOwner.Charging, false)]
    [InlineData(BehaviorOwner.AutomaticPanic, BehaviorOwner.Autonomous, true)]
    [InlineData(BehaviorOwner.AutomaticPanic, BehaviorOwner.AutomaticPanic, true)]
    [InlineData(BehaviorOwner.AutomaticPanic, BehaviorOwner.UserCommand, false)]
    [InlineData(BehaviorOwner.AutomaticPanic, BehaviorOwner.Charging, false)]
    [InlineData(BehaviorOwner.UserCommand, BehaviorOwner.Autonomous, true)]
    [InlineData(BehaviorOwner.UserCommand, BehaviorOwner.AutomaticPanic, true)]
    [InlineData(BehaviorOwner.UserCommand, BehaviorOwner.UserCommand, true)]
    [InlineData(BehaviorOwner.UserCommand, BehaviorOwner.Charging, false)]
    [InlineData(BehaviorOwner.Charging, BehaviorOwner.Autonomous, true)]
    [InlineData(BehaviorOwner.Charging, BehaviorOwner.AutomaticPanic, true)]
    [InlineData(BehaviorOwner.Charging, BehaviorOwner.UserCommand, true)]
    [InlineData(BehaviorOwner.Charging, BehaviorOwner.Charging, true)]
    public void PriorityMatrix(BehaviorOwner requester, BehaviorOwner active, bool expected)
        => Assert.Equal(expected, BehaviorCoordinator.CanPreempt(requester, active));

    internal static SimulationContext Context()
    {
        var c = new SimulationContext(new() { CarSize = new(96, 96) }, Input,
            new FakeClock(), new SystemRandomSource(new Random(42)), new EmptyObstacleProvider());
        c.State._position = new(850, 400);
        c.State._windowPosition = Point.Round(c.State._position);
        c.State._lastFuelUpdateAt = TimeSpan.Zero;
        c.State._lastMeaningfulInteractionAt = TimeSpan.Zero;
        c.State._lastInteractionStateChangeAt = TimeSpan.Zero;
        c.State._lastMoodChangeAt = TimeSpan.Zero;
        c.Coordinator.BeginRoaming(false);
        c.Effects.Clear();
        return c;
    }

    private static void Charge(SimulationContext c, bool atCharger = false)
    {
        c.State._fuel = 9;
        c.Coordinator.BeginSeekingCharge();
        if (!atCharger) return;
        c.State._position = c.State._chargeTarget;
        c.Coordinator.BeginCharging();
    }

    public static IEnumerable<object[]> RejectedCommands()
    {
        foreach (var command in Enum.GetValues<SimulationCommandKind>())
        {
            yield return new object[] { command, false };
            yield return new object[] { command, true };
        }
    }

    [Theory]
    [MemberData(nameof(RejectedCommands))]
    public void AllMovementCommandsAreRejectedThroughoutChargeCycle(SimulationCommandKind kind, bool charging)
    {
        var (car, clock) = Create();
        Advance(car, clock, 460, Input with { IsMenuOpen = true });
        Step(car, clock); // No artificial interaction refresh: boredom is already due.
        Assert.Equal(PetState.SeekingCharge, car.Snapshot.State);
        if (charging) { car.SetPosition(car.Snapshot.Target); Step(car, clock); }
        var before = car.Snapshot;
        car.DrainEffects();
        car.Execute(new(kind, new(1200, 600)));
        Step(car, clock, Input with { IsPaused = true });
        Assert.Equal(before.State, car.Snapshot.State);
        Assert.Equal(before.Position, car.Snapshot.Position);
        Assert.Equal(before.Target, car.Snapshot.Target);
        Assert.Equal(BehaviorOwner.Charging, car.Snapshot.BehaviorOwner);
        Assert.False(car.Snapshot.CanAcceptMovementCommands);
        Assert.Null(car.Snapshot.CurrentAction);
        Assert.Equal(0, car.Snapshot.QueuedActionCount);
        Assert.Contains(car.DrainEffects(), e => e.Kind == SimulationEffectKind.Log
            && e.Value.Contains($"command rejected kind={kind} reason=ChargingRequired"));
    }

    [Fact]
    public void CriticalFuelAndBoredomInSameStepCannotOverrideSeekingCharge()
    {
        var c = Context();
        c.Now = TimeSpan.FromSeconds(60);
        c.State._lastFuelUpdateAt = c.Now - CarSimulation.FixedStep;
        c.State._fuel = 9;
        var interactionTime = c.State._lastMeaningfulInteractionAt;
        c.Fuel.UpdateFuelSystem(c.Now);
        c.Behavior.TryEnterBored(c.Now);
        c.Coordinator.TryEnterObservingCursor(c.Now);
        c.Behavior.TryTriggerMouseReaction();
        Assert.Equal(interactionTime, c.State._lastMeaningfulInteractionAt);
        Assert.Equal(PetState.SeekingCharge, c.Coordinator.State);
        Assert.Equal(BehaviorOwner.Charging, c.Coordinator.Owner);
        Assert.Null(c.Actions.CurrentAction);
    }

    [Theory]
    [InlineData("follow")]
    [InlineData("target")]
    [InlineData("circle")]
    public void AutomaticPanicAndAutonomousTransitionsCannotCutUserJob(string kind)
    {
        var c = Context();
        PetAction action = kind switch
        {
            "follow" => new FollowCursorAction(),
            "target" => new GoToPointAction(new(1400, 600)),
            _ => new FullCircleAction()
        };
        c.Actions.EnqueueAction(action);
        var state = c.Coordinator.State;
        var target = c.State._target;
        var deadline = c.State._stateEndsAt;
        c.Now += TimeSpan.FromSeconds(60);
        c.Coordinator.BeginPanic(new(50, 50));
        c.Coordinator.BeginCurious();
        c.Coordinator.StartBoredBehavior(c.Now);
        c.Coordinator.TryEnterObservingCursor(c.Now);
        c.Coordinator.EnterSeekAttention(c.Now, "test autonomous request");
        Assert.Same(action, c.Actions.CurrentAction);
        Assert.Equal(BehaviorOwner.UserCommand, c.Coordinator.Owner);
        Assert.Equal(state, c.Coordinator.State);
        Assert.Equal(target, c.State._target);
        Assert.Equal(deadline, c.State._stateEndsAt);
        Assert.Equal(InteractionState.Passive, c.Coordinator.Interaction);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PanicAndResumeRequestsCannotCutCharging(bool charging)
    {
        var c = Context(); Charge(c, charging);
        var before = c.Coordinator.State;
        var deadline = c.State._stateEndsAt;
        c.Coordinator.BeginPanic(new(10, 10));
        c.Coordinator.BeginRoaming(false);
        c.Coordinator.BeginIdle();
        c.Coordinator.ResumeRoaming(true);
        c.Coordinator.StartBoredBehavior(c.Now);
        Assert.Equal(before, c.Coordinator.State);
        Assert.Equal(deadline, c.State._stateEndsAt);
        Assert.Equal(BehaviorOwner.Charging, c.Coordinator.Owner);
    }

    [Fact]
    public void UserCommandPreemptsAutomaticPanic()
    {
        var c = Context();
        c.Coordinator.BeginPanic(new(20, 20));
        Assert.Equal(BehaviorOwner.AutomaticPanic, c.Coordinator.Owner);
        c.Actions.ReplaceActionQueue(new FollowCursorAction());
        Assert.Equal(BehaviorOwner.UserCommand, c.Coordinator.Owner);
        Assert.Equal(ReactionKind.None, c.Coordinator.Reaction);
        Assert.Equal(PetState.GoToTarget, c.Coordinator.State);
    }

    [Fact]
    public void AutomaticPanicCancelsAutonomousActionInsteadOfResumingIt()
    {
        var c = Context();
        var action = new CountingAction(ActionOrigin.Autonomous);
        c.Actions.EnqueueAction(action);
        Assert.Equal(BehaviorOwner.Autonomous, c.Coordinator.Owner);
        c.Coordinator.BeginPanic(new(20, 20));
        Assert.Equal(1, action.EndCount);
        Assert.Null(c.Actions.CurrentAction);
        Assert.Equal(0, c.Actions.QueuedCount);
        Assert.Equal(BehaviorOwner.AutomaticPanic, c.Coordinator.Owner);
    }

    [Fact]
    public void UserAppendPreemptsAutonomousQueueButAppendsToUserQueue()
    {
        var c = Context();
        var autonomous = new CountingAction(ActionOrigin.Autonomous);
        c.Actions.EnqueueAction(autonomous);
        c.Actions.QueuePending(new WaitAction(1));
        c.Actions.EnqueueAction(new BoostAction(2, 1));
        Assert.Equal(1, autonomous.EndCount);
        Assert.IsType<BoostAction>(c.Actions.CurrentAction);
        Assert.Equal(0, c.Actions.QueuedCount);
        c.Actions.EnqueueAction(new FullCircleAction());
        Assert.IsType<BoostAction>(c.Actions.CurrentAction);
        Assert.Equal(1, c.Actions.QueuedCount);
    }

    [Fact]
    public void CrossingCriticalThresholdCancelsUserJobInSameStepExactlyOnce()
    {
        var c = Context();
        var action = new CountingAction();
        c.Actions.EnqueueAction(action);
        c.Actions.EnqueueAction(new FullCircleAction());
        c.State._fuel = 10.001;
        c.Now += CarSimulation.FixedStep;
        c.Fuel.UpdateFuelSystem(c.Now);
        Assert.Equal(PetState.SeekingCharge, c.Coordinator.State);
        Assert.Equal(BehaviorOwner.Charging, c.Coordinator.Owner);
        Assert.Equal(1, action.EndCount);
        Assert.Null(c.Actions.CurrentAction);
        Assert.Equal(0, c.Actions.QueuedCount);
        var deadline = c.State._stateEndsAt;
        c.Now += CarSimulation.FixedStep;
        c.Coordinator.BeginSeekingCharge();
        Assert.Equal(deadline, c.State._stateEndsAt);
        Assert.Equal(1, action.EndCount);
    }

    [Fact]
    public void RecursiveCancellationAndNormalCompletionCallEndOnlyOnce()
    {
        var c = Context();
        var canceled = new CountingAction(onEnd: () => c.Actions.ClearActionQueue());
        c.Actions.EnqueueAction(canceled);
        c.Actions.ClearActionQueue();
        c.Actions.ClearActionQueue();
        Assert.Equal(1, canceled.EndCount);
        var completed = new CountingAction { Complete = true };
        c.Actions.EnqueueAction(completed);
        c.Actions.UpdateActionQueue();
        c.Actions.ClearActionQueue();
        Assert.Equal(1, completed.EndCount);
    }

    [Fact]
    public void ReplacementClearsOwnedBoostStuntAndInteractionIntent()
    {
        var c = Context();
        c.Actions.EnqueueAction(new BoostAction(2, 30));
        Assert.NotNull(c.State._burstEndsAt);
        c.State._interactionHasTargetOverride = true;
        c.State._interactionSpeedMultiplier = 3;
        c.State._interactionTurnMultiplier = 2;
        c.Actions.ReplaceActionQueue(new FullCircleAction());
        Assert.Null(c.State._burstEndsAt);
        Assert.Equal(1, c.State._interactionSpeedMultiplier);
        Assert.Equal(1, c.State._interactionTurnMultiplier);
        Assert.False(c.State._interactionHasTargetOverride);
        Assert.True(c.State._stuntTargetOrbitAngleRadians > 0);
        c.Actions.ReplaceActionQueue(new GoToPointAction(new(1300, 600)));
        Assert.Equal(0, c.State._stuntTargetOrbitAngleRadians);
        Assert.Equal(new PointF(1300, 600), c.State._target);
    }

    [Theory]
    [InlineData(BehaviorOwner.UserCommand)]
    [InlineData(BehaviorOwner.AutomaticPanic)]
    [InlineData(BehaviorOwner.Charging)]
    public void ModeChangeDoesNotRefreshProtectedJobDeadline(BehaviorOwner owner)
    {
        var c = Context();
        if (owner == BehaviorOwner.UserCommand) c.Actions.EnqueueAction(new GoToPointAction(new(1400, 600)));
        else if (owner == BehaviorOwner.Charging) Charge(c);
        else c.Coordinator.BeginPanic(new(20, 20));
        var deadline = c.State._stateEndsAt;
        c.Now += TimeSpan.FromSeconds(1);
        c.Behavior.ApplyBehaviorMode(BehaviorMode.Shy);
        Assert.Equal(deadline, c.State._stateEndsAt);
        Assert.Equal(owner, c.Coordinator.Owner);
    }

    [Fact]
    public void FreeBehaviorDeadlineStillRefreshesOnModeChange()
    {
        var c = Context();
        c.Coordinator.BeginIdle();
        var deadline = c.State._stateEndsAt;
        c.Now += TimeSpan.FromSeconds(1);
        c.Behavior.ApplyBehaviorMode(BehaviorMode.Shy);
        Assert.NotEqual(deadline, c.State._stateEndsAt);
    }

    [Fact]
    public void FinishingChargeReleasesControlWithoutRestoringOldJobs()
    {
        var c = Context();
        var canceled = new CountingAction();
        c.Actions.EnqueueAction(canceled);
        Charge(c, true);
        c.State._fuel = 100;
        c.Coordinator.FinishCharging();
        Assert.Equal(1, canceled.EndCount);
        Assert.Equal(BehaviorOwner.Autonomous, c.Coordinator.Owner);
        Assert.Equal(PetState.Roaming, c.Coordinator.State);
        Assert.True(c.Coordinator.CanAcceptMovementCommands);
        Assert.Null(c.Actions.CurrentAction);
        Assert.Equal(0, c.Actions.QueuedCount);
    }

    [Fact]
    public void CompletedChargeCannotBeOverwrittenByBoredomInSameStep()
    {
        var c = Context();
        c.Now = TimeSpan.FromSeconds(600);
        Charge(c, true);
        c.State._fuel = 100;
        c.Coordinator.FinishCharging();
        c.Coordinator.StartBoredBehavior(c.Now);
        c.Coordinator.TryEnterObservingCursor(c.Now);
        c.Coordinator.BeginPanic(new(1, 1));
        Assert.Equal(PetState.Roaming, c.Coordinator.State);
        Assert.Null(c.Actions.CurrentAction);
        c.Coordinator.BeginStep();
        c.Coordinator.StartBoredBehavior(c.Now);
        Assert.NotNull(c.Actions.CurrentAction);
        Assert.Equal(BehaviorOwner.Autonomous, c.Coordinator.Owner);
    }

    [Fact]
    public void ClickCancelsCurrentJobAndReturnsToRoamingAfterEscape()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.FollowCursor));
        car.Execute(new(SimulationCommandKind.FullCircle));
        Step(car, clock);
        Assert.Equal(1, car.Snapshot.QueuedActionCount);
        car.Execute(new(SimulationCommandKind.ClickInteraction));
        Step(car, clock);
        Assert.Equal("ClickFlee", car.Snapshot.CurrentAction);
        Assert.Equal(BehaviorOwner.UserCommand, car.Snapshot.BehaviorOwner);
        Assert.Equal(ReactionKind.Panic, car.Snapshot.Reaction);
        Assert.Equal(0, car.Snapshot.QueuedActionCount);
        for (var i = 0; i < 200 && car.Snapshot.CurrentAction != null; i++) Step(car, clock);
        Assert.Null(car.Snapshot.CurrentAction);
        Assert.Equal(PetState.Roaming, car.Snapshot.State);
        Assert.Equal(BehaviorOwner.Autonomous, car.Snapshot.BehaviorOwner);
    }

    [Fact]
    public void CriticalFuelWhilePausedRejectsCommandsButAllowsSettings()
    {
        var (car, clock) = Create();
        Advance(car, clock, 460, Input with { IsPaused = true });
        Assert.False(car.Snapshot.CanAcceptMovementCommands);
        car.Execute(new(SimulationCommandKind.FollowCursor));
        car.SetBehaviorMode(BehaviorMode.Shy);
        car.SetMuted(true);
        Step(car, clock, Input with { IsPaused = true });
        Assert.Null(car.Snapshot.CurrentAction);
        Assert.Equal(BehaviorMode.Shy, car.Snapshot.BehaviorMode);
        Assert.True(car.Snapshot.IsMuted);
        Step(car, clock);
        Assert.Equal(BehaviorOwner.Charging, car.Snapshot.BehaviorOwner);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void CriticalFuelClaimsControlWhileMovementIsBlocked(bool paused, bool menu, bool dragging)
    {
        var c = Context();
        var active = new CountingAction();
        c.Actions.EnqueueAction(active);
        var position = c.State._position;
        c.Input = Input with { IsPaused = paused, IsMenuOpen = menu, IsDragging = dragging };
        c.State._fuel = 10.001;
        c.Now += CarSimulation.FixedStep;
        c.Fuel.UpdateFuelSystem(c.Now);
        Assert.Equal(1, active.EndCount);
        Assert.Equal(BehaviorOwner.Charging, c.Coordinator.Owner);
        Assert.Equal(PetState.SeekingCharge, c.Coordinator.State);
        Assert.Equal(position, c.State._position);
    }

    private sealed class CountingAction : PetAction
    {
        private readonly Action? onEnd;
        internal CountingAction(ActionOrigin origin = ActionOrigin.User, Action? onEnd = null) : base(origin)
        { this.onEnd = onEnd; }
        internal int EndCount;
        internal bool Complete;
        public override string Name => "Counting";
        public override void Begin(ActionContext pet) => pet.BeginGoToTargetAction(new(1400, 600));
        public override bool IsComplete(ActionContext pet, TimeSpan now) => Complete;
        public override void End(ActionContext pet) { EndCount++; onEnd?.Invoke(); }
    }
}

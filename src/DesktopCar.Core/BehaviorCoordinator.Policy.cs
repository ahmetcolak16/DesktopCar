using System.Drawing;
using static DesktopCar.Core.SimulationTime;
using static DesktopCar.Core.SimulationTuning;
using static DesktopCar.Core.SimulationMath;

namespace DesktopCar.Core;

internal sealed partial class BehaviorCoordinator
{
    [Flags]
    private enum Cleanup
    {
        None = 0, Burst = 1, Brake = 2, Stunt = 4, Hesitation = 8, Avoidance = 16, Wobble = 32,
        All = Burst | Brake | Stunt | Hesitation | Avoidance | Wobble
    }

    private void ResetMotion(Cleanup cleanup)
    {
        if (cleanup.HasFlag(Cleanup.Burst)) c.Motion.ClearBurst();
        if (cleanup.HasFlag(Cleanup.Brake)) c.Motion.ClearBrake();
        if (cleanup.HasFlag(Cleanup.Stunt)) c.Motion.ClearStunt();
        if (cleanup.HasFlag(Cleanup.Hesitation)) c.Motion.ClearHesitation();
        if (cleanup.HasFlag(Cleanup.Avoidance)) c.Motion.ClearManualAvoidance();
        if (cleanup.HasFlag(Cleanup.Wobble)) c.Motion.ResetPathWobble();
    }

    internal static bool CanPreempt(BehaviorOwner requester, BehaviorOwner active) => requester >= active;
    internal bool CanReactAutomatically => !suppressAutonomousForStep && !c.Fuel.IsFuelCritical()
        && CanPreempt(BehaviorOwner.AutomaticPanic, Owner);

    private bool CanEnterFree => CanRunAutonomous || (Owner == BehaviorOwner.AutomaticPanic
        && (IsDue(c.Now, s._stateEndsAt) || Distance(s._position, s._target) < 14));

    internal bool AcceptCommand(SimulationCommandKind command)
    {
        if (CanAcceptMovementCommands)
        {
            c.Presentation.TraceCursorBehavior($"command accepted kind={command}");
            return true;
        }
        c.Presentation.TraceCursorBehavior($"command rejected kind={command} reason=ChargingRequired");
        return false;
    }

    internal bool BlocksInteraction => !CanRunAutonomous || c.Actions.CurrentAction != null || hasActionTarget;

    internal bool CanAcceptAction(ActionOrigin origin)
        => origin == ActionOrigin.User ? CanAcceptMovementCommands : CanRunAutonomous;

    private void LogTransition(PetState previous, string reason)
        => c.Presentation.TraceCursorBehavior($"transition state={previous}->{state} owner={Owner} reason={reason}");

    private void ClearInteractionForControl()
    {
        EnterPassiveInteraction(c.Now, "priority override");
        c.Behavior.ResetInteractionIntent();
        s._interactionRewardRequested = false;
        s._interactionRewardReason = null;
    }

    internal void ClearActionTarget() => hasActionTarget = false;

    internal void ActionEnded(PetAction action)
    {
        hasActionTarget = false;
        // Clear only the modifiers that this action can own.
        if (action is BoostAction) ResetMotion(Cleanup.Burst);
        else if (action is HalfCircleAction or FullCircleAction) ResetMotion(Cleanup.Stunt);
        else if (action is FleeCursorAction)
        {
            ResetMotion(Cleanup.Burst | Cleanup.Hesitation | Cleanup.Avoidance);
            ClearPathWobbleForHandoff();
        }
    }

    internal void ResumeRoaming(bool relocate)
    {
        if (!CanAcceptMovementCommands) return;
        c.Actions.ClearActionQueue(relocate ? "relocate" : "resume roaming");
        ClearInteractionForControl();
        ResetMotion(Cleanup.All & ~Cleanup.Wobble);
        ClearPathWobbleForHandoff();
        EnterRoaming(relocate, relocate ? "relocate" : "resume roaming");
    }

    internal void FinishClickFlee()
    {
        if (!CanAcceptMovementCommands || c.Actions.CurrentAction != null || reaction != ReactionKind.Panic) return;
        if (!IsDue(c.Now, s._stateEndsAt) && Distance(s._position, s._target) >= 14) return;
        ResetMotion(Cleanup.All & ~Cleanup.Wobble);
        ClearPathWobbleForHandoff();
        EnterRoaming(false, "click flee complete");
        suppressAutonomousForStep = true;
    }

    private void ClearPathWobbleForHandoff()
    {
        // Cancellation must not consume random values; the next entry schedules its own wobble.
        s._pathWobbleOffset = 0;
        s._pathWobbleTargetOffset = 0;
        s._nextPathWobbleShiftAt = null;
    }

    internal void BeginClickFlee()
    {
        c.Presentation.QueueSound(SoundCue.Panic);
        BeginPanic(c.Motion.GetAwayTargetFromCursor(220), true);
    }

    internal void BeginBored()
    {
        if (!CanRunAutonomous) return;
        var previous = state;
        hasActionTarget = false;
        state = PetState.Bored;
        reaction = ReactionKind.None;
        s._idleUsesThinkingPause = false;
        if (previous != PetState.Bored)
        {
            LogTransition(previous, "bored action");
        }
    }

    internal void BeginBoredGoTo(PointF target)
    {
        if (!CanRunAutonomous) return;
        BeginBored();
        PrepareTargetAction(target, ActionOrigin.Autonomous, PetState.Bored);
    }

    internal void FollowTarget(PointF target, TimeSpan deadline)
    {
        if (!CanAcceptMovementCommands || c.Actions.CurrentAction?.Origin != ActionOrigin.User) return;
        hasActionTarget = true;
        state = PetState.GoToTarget;
        reaction = ReactionKind.None;
        s._target = c.Motion.ClampTargetToWorkArea(target, allowCrossMonitor: true);
        s._stateEndsAt = deadline;
    }

    internal void WatchFromSafety(TimeSpan deadline)
    {
        if (!CanAcceptMovementCommands || c.Actions.CurrentAction?.Origin != ActionOrigin.User) return;
        hasActionTarget = false;
        state = PetState.PerformingAction;
        reaction = ReactionKind.None;
        s._stateEndsAt = deadline;
    }

    internal void RefreshFreeBehaviorDeadline()
    {
        if (Owner != BehaviorOwner.Autonomous) return;
        s._stateEndsAt = c.Now.AddSeconds(state == PetState.Idle
            ? c.Behavior.GetCurrentIdlePhaseDurationSeconds() : c.Behavior.GetRoamingDurationSeconds());
    }

    internal bool PrepareManualStunt()
    {
        if (!CanAcceptAction(ActionOrigin.User)) return false;
        BeginPerformingActionState(ActionOrigin.User);
        ResetMotion(Cleanup.Burst | Cleanup.Brake | Cleanup.Hesitation);
        return true;
    }
}

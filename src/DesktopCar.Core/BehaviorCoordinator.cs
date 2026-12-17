using System.Drawing;
using System.Globalization;
using static DesktopCar.Core.SimulationTime;
using static DesktopCar.Core.SimulationMath;
using static DesktopCar.Core.SimulationTuning;

namespace DesktopCar.Core;

internal sealed partial class BehaviorCoordinator
{
    private readonly SimulationContext c;
    private SimulationState s => c.State;
    private PetState state;
    private ReactionKind reaction;
    private InteractionState interaction;
    private bool hasActionTarget;
    private bool chargeCycleActive;
    private bool suppressAutonomousForStep;
    internal void BeginStep() => suppressAutonomousForStep = false;
    internal BehaviorCoordinator(SimulationContext context) { c = context; }
    internal PetState State => state;
    internal ReactionKind Reaction => reaction;
    internal InteractionState Interaction => interaction;
    internal bool HasActionTarget => hasActionTarget;
    internal bool ChargeCycleActive => chargeCycleActive;
    internal BehaviorOwner Owner => chargeCycleActive ? BehaviorOwner.Charging
        : c.Actions.CurrentAction?.Origin == ActionOrigin.User ? BehaviorOwner.UserCommand
        : reaction == ReactionKind.Panic ? BehaviorOwner.AutomaticPanic : BehaviorOwner.Autonomous;
    internal bool CanAcceptMovementCommands => CanPreempt(BehaviorOwner.UserCommand, Owner) && !c.Fuel.IsFuelCritical();
    internal bool CanRunAutonomous => !suppressAutonomousForStep && CanPreempt(BehaviorOwner.Autonomous, Owner) && !c.Fuel.IsFuelCritical();
    internal void BeginRoaming(bool biasAwayFromCurrent, string reason = "roaming")
    {
        if (!CanEnterFree) return;
        EnterRoaming(biasAwayFromCurrent, reason);
    }

    private void EnterRoaming(bool biasAwayFromCurrent, string reason = "roaming")
    {

        var previous = state;
        hasActionTarget = false;
        c.Behavior.PickNewTarget(biasAwayFromCurrent);
        state = PetState.Roaming;
        reaction = ReactionKind.None;
        s._idleUsesThinkingPause = false;
        s._stateEndsAt = c.Now.AddSeconds(c.Behavior.GetRoamingDurationSeconds());
        c.Motion.ScheduleNextBurstCheck(c.Now, false);
        c.Motion.ScheduleNextBrakeCheck(c.Now, false);
        c.Motion.ScheduleNextStuntCheck(c.Now, false);
        ResetMotion(Cleanup.Avoidance | Cleanup.Wobble);
        c.Motion.TryStartHesitation();
        LogTransition(previous, reason);
    }

    internal void BeginIdle(bool thinkingPause = false, string reason = "idle")
    {
        if (!CanEnterFree) return;
        var previous = state;
        hasActionTarget = false;
        state = PetState.Idle;
        reaction = ReactionKind.None;
        s._idleUsesThinkingPause = thinkingPause;
        s._stateEndsAt = c.Now.AddSeconds(c.Behavior.GetCurrentIdlePhaseDurationSeconds());
        s._nextIdleNudgeAt = c.Now.AddSeconds(c.Motion.RandomBetween(0.12, 0.35));
        if (!s._nextIdleSoundAt.HasValue || s._nextIdleSoundAt.Value < c.Now)
        {
            s._nextIdleSoundAt = c.Now.AddSeconds(c.Motion.RandomBetween(5.0, 11.0));
        }
        ResetMotion(Cleanup.All);
        s._idleNudge = PointF.Empty;
        s._idleHeadingOffset = 0f;
        LogTransition(previous, reason);
    }

    internal void BeginPanic(PointF panicTarget, bool userInitiated = false)
    {
        if (userInitiated ? !CanAcceptMovementCommands : !CanReactAutomatically) return;
        if (c.Actions.CurrentAction?.Origin == ActionOrigin.Autonomous) c.Actions.ClearActionQueue("automatic panic");
        ClearInteractionForControl();
        var previous = state;
        c.Behavior.MarkMeaningfulInteraction();
        hasActionTarget = false;
        s._target = panicTarget;
        state = PetState.Reacting;
        reaction = ReactionKind.Panic;
        s._idleUsesThinkingPause = false;
        s._stateEndsAt = c.Now.AddSeconds(c.Motion.RandomBetween(1.0, 1.8));
        s._nextMouseReactionAt = c.Now.AddSeconds(c.Motion.RandomBetween(1.4, 2.4));
        ResetMotion(Cleanup.All);
        LogTransition(previous, userInitiated ? "click flee" : "automatic panic");
    }

    internal void BeginCurious()
    {
        if (!CanRunAutonomous || c.Actions.CurrentAction != null) return;
        var previous = state;
        c.Behavior.MarkMeaningfulInteraction();
        s._target = c.Motion.GetTowardCursorTarget(90);
        hasActionTarget = false;
        state = PetState.Reacting;
        reaction = ReactionKind.Curious;
        s._idleUsesThinkingPause = false;
        s._stateEndsAt = c.Now.AddSeconds(c.Motion.RandomBetween(0.8, 1.5));
        s._nextMouseReactionAt = c.Now.AddSeconds(c.Motion.RandomBetween(1.2, 2.2));
        ResetMotion(Cleanup.All);
        c.Presentation.QueueSound(SoundCue.Curious);
        LogTransition(previous, "curious");
    }

    internal void StartBoredBehavior(TimeSpan now)
    {
        if (!CanRunAutonomous || c.Actions.CurrentAction != null) return;
        var previous = state;
        s._nextBoredAllowedAt = now.AddSeconds(AttentionSeekCooldownSeconds);
        state = PetState.Bored;
        reaction = ReactionKind.None;
        s._idleUsesThinkingPause = false;
        hasActionTarget = false;
        c.Actions.DiscardPending();

        var variant = c.Random.Next(4);
        switch (variant)
        {
            case 0:
                c.Presentation.TraceCursorBehavior("selected bored behavior: visible wander");
                c.Actions.QueuePending(new BoredGoVisibleAction(c.Motion.GetBoredVisibleTarget()));
                c.Actions.QueuePending(new WaitAction(c.Motion.RandomBetween(c.Behavior.GetCurrentBoredMiniActionDurationSeconds() * 0.7, c.Behavior.GetCurrentBoredMiniActionDurationSeconds() * 1.2)));
                break;
            case 1:
                c.Presentation.TraceCursorBehavior("selected bored behavior: mini look-around");
                c.Actions.QueuePending(new BoredLookAroundAction((float)c.Motion.RandomBetween(-28.0, 28.0), c.Motion.RandomBetween(c.Behavior.GetCurrentBoredMiniActionDurationSeconds() * 0.5, c.Behavior.GetCurrentBoredMiniActionDurationSeconds() * 0.9)));
                c.Actions.QueuePending(new WaitAction(c.Motion.RandomBetween(0.25, 0.45)));
                break;
            case 2:
                c.Presentation.TraceCursorBehavior("selected bored behavior: nudge forward");
                c.Actions.QueuePending(new BoredGoVisibleAction(c.Motion.GetBoredNudgeTarget()));
                break;
            default:
                c.Presentation.TraceCursorBehavior("selected bored behavior: pause and pose");
                c.Actions.QueuePending(new BoredLookAroundAction((float)c.Motion.RandomBetween(-18.0, 18.0), c.Motion.RandomBetween(c.Behavior.GetCurrentBoredMiniActionDurationSeconds() * 0.35, c.Behavior.GetCurrentBoredMiniActionDurationSeconds() * 0.65)));
                c.Actions.QueuePending(new WaitAction(c.Motion.RandomBetween(c.Behavior.GetCurrentBoredMiniActionDurationSeconds() * 0.6, c.Behavior.GetCurrentBoredMiniActionDurationSeconds())));
                break;
        }

        LogTransition(previous, "bored");
        c.Actions.StartNextAction();
    }

    internal void TryEnterObservingCursor(TimeSpan now)
    {
        if (!CanRunAutonomous) return;
        var previous = state;
        if (state == PetState.Charging)
        {
            return;
        }

        if (c.Actions.CurrentAction != null || hasActionTarget || IsBefore(now, s._nextObserveAllowedAt))
        {
            return;
        }

        if (state != PetState.Roaming && state != PetState.Idle)
        {
            return;
        }

        var cursorDistance = Distance(c.Motion.GetCarCenterOnScreen(), c.Input.CursorPosition);
        var triggerRadius = c.Behavior.GetCurrentCursorAttentionRadius();
        if (cursorDistance > triggerRadius)
        {
            c.Behavior.UpdateCursorTriggerResetStrict(cursorDistance);
            return;
        }

        if (!c.Behavior.CanReactToCursorStrict(CursorTriggerSource.Observe, cursorDistance, now))
        {
            return;
        }

        state = PetState.ObservingCursor;
        reaction = ReactionKind.None;
        s._idleUsesThinkingPause = false;
        s._stateEndsAt = now.AddSeconds(c.Behavior.GetCurrentObserveDurationSeconds());
        s._nextObserveLogAt = null;
        c.Behavior.MarkMeaningfulInteraction();
        ResetMotion(Cleanup.All);
        c.Behavior.RegisterCursorTrigger(CursorTriggerSource.Observe, now);
        c.Presentation.TraceCursorBehavior("enter observing");
        LogTransition(previous, "observe cursor");
    }

    internal void ExitObservingCursor(string reason)
    {
        if (state != PetState.ObservingCursor || !CanRunAutonomous) return;
        s._nextObserveAllowedAt = c.Now.AddSeconds(ObserveCooldownSeconds * c.Behavior.GetActivePersonalityTuning().ObservationCooldownMultiplier);
        c.Presentation.TraceCursorBehavior(reason);
        c.Coordinator.BeginIdle(reason: reason);
    }

    internal void EnterPassiveInteraction(TimeSpan now, string reason)
    {
        if (interaction == InteractionState.Passive)
        {
            return;
        }

        c.Presentation.TraceCursorBehavior(string.Format(CultureInfo.InvariantCulture, "interaction state {0}->{1} reason={2}", interaction, InteractionState.Passive, reason));
        interaction = InteractionState.Passive;
        s._interactionStateEndsAt = null;
        s._lastInteractionStateChangeAt = now;
        s._nextInteractionStateAllowedAt = now.AddSeconds(c.Motion.RandomBetween(AttentionSeekCooldownSeconds * 0.85, AttentionSeekCooldownSeconds * 1.35));
        s._interactionPauseEndsAt = null;
        s._interactionLookBackEndsAt = null;
        s._interactionNextLookBackAt = null;
        s._interactionHesitationStartsAt = null;
        s._interactionHasSulkAnchor = false;
        s._interactionSulkReaction = SulkReactionKind.None;
        s._interactionRewardVariant = RewardVariantKind.None;
    }

    internal void EnterSeekAttention(TimeSpan now, string reason)
    {
        if (!CanRunAutonomous || c.Actions.CurrentAction != null) return;
        c.Presentation.TraceCursorBehavior(string.Format(CultureInfo.InvariantCulture, "interaction state {0}->{1} reason={2}", interaction, InteractionState.SeekAttention, reason));
        var tuning = c.Behavior.GetActivePersonalityTuning();
        interaction = InteractionState.SeekAttention;
        var seekDuration = c.Behavior.GetRandomizedInteractionDuration(SeekDurationSeconds * tuning.SeekDurationMultiplier);
        if (c.Random.NextDouble() < 0.22)
        {
            seekDuration *= 0.72;
        }
        s._interactionStateEndsAt = now.AddSeconds(seekDuration);
        s._lastInteractionStateChangeAt = now;
        s._interactionPauseEndsAt = null;
        s._interactionLookBackEndsAt = null;
        s._interactionNextLookBackAt = null;
        s._interactionHesitationStartsAt = null;
        s._interactionHasSulkAnchor = false;
        s._interactionSulkReaction = SulkReactionKind.None;
        s._interactionRewardVariant = RewardVariantKind.None;
        c.Behavior.InitializeInteractionFeel(SeekOrbitRadius);
        c.Behavior.BeginInteractionOrbit(SeekOrbitRadius);
        c.Presentation.TryShowEmotionBubble(c.Behavior.GetPrimaryBubbleCategoryForInteractionState(interaction), false);
        if (c.Random.NextDouble() < tuning.HesitationChance * (s._currentMood == PetMood.Calm ? 0.74 : 1.0))
        {
            c.Behavior.ScheduleInteractionHesitation(now, seekDuration * 0.3, seekDuration * 0.62);
        }
    }

    internal void EnterSoftDisengage(TimeSpan now, string reason)
    {
        if (!CanRunAutonomous || c.Actions.CurrentAction != null) return;
        c.Presentation.TraceCursorBehavior(string.Format(CultureInfo.InvariantCulture, "interaction state {0}->{1} reason={2}", interaction, InteractionState.SoftDisengage, reason));
        var tuning = c.Behavior.GetActivePersonalityTuning();
        interaction = InteractionState.SoftDisengage;
        var disengageDuration = c.Behavior.GetRandomizedInteractionDuration(DisengageDurationSeconds * tuning.DisengageDurationMultiplier);
        s._interactionStateEndsAt = now.AddSeconds(disengageDuration);
        s._lastInteractionStateChangeAt = now;
        s._interactionPauseEndsAt = null;
        s._interactionLookBackEndsAt = null;
        s._interactionNextLookBackAt = c.Random.NextDouble() < tuning.LookBackChance
            ? now.AddSeconds(disengageDuration * c.Motion.RandomBetween(0.28, 0.58))
            : null;
        s._interactionHesitationStartsAt = null;
        s._interactionHasSulkAnchor = false;
        s._interactionSulkReaction = SulkReactionKind.None;
        s._interactionRewardVariant = RewardVariantKind.None;
        c.Behavior.InitializeInteractionFeel(SoftDisengageDistance);
        c.Presentation.TryShowEmotionBubble(c.Behavior.GetPrimaryBubbleCategoryForInteractionState(interaction), false);
    }

    internal void EnterSulking(TimeSpan now, string reason)
    {
        if (!CanRunAutonomous || c.Actions.CurrentAction != null) return;
        c.Presentation.TraceCursorBehavior(string.Format(CultureInfo.InvariantCulture, "interaction state {0}->{1} reason={2}", interaction, InteractionState.Sulking, reason));
        interaction = InteractionState.Sulking;
        s._interactionStateEndsAt = now.AddSeconds(c.Behavior.GetRandomizedInteractionDuration(SulkDurationSeconds * c.Behavior.GetActivePersonalityTuning().SulkDurationMultiplier));
        s._lastInteractionStateChangeAt = now;
        s._interactionPauseEndsAt = null;
        s._interactionLookBackEndsAt = null;
        s._interactionNextLookBackAt = null;
        s._interactionHesitationStartsAt = null;
        s._interactionHasSulkAnchor = false;
        s._interactionSulkReaction = SulkReactionKind.None;
        s._interactionRewardVariant = RewardVariantKind.None;
        c.Behavior.InitializeInteractionFeel(SulkCursorPushRadius * 0.4);
        c.Presentation.TryShowEmotionBubble(c.Behavior.GetPrimaryBubbleCategoryForInteractionState(interaction), false);
    }

    internal void EnterReEngage(TimeSpan now, string reason)
    {
        if (!CanRunAutonomous || c.Actions.CurrentAction != null) return;
        c.Presentation.TraceCursorBehavior(string.Format(CultureInfo.InvariantCulture, "interaction state {0}->{1} reason={2}", interaction, InteractionState.ReEngage, reason));
        var tuning = c.Behavior.GetActivePersonalityTuning();
        interaction = InteractionState.ReEngage;
        var reEngageDuration = c.Behavior.GetRandomizedInteractionDuration(ReEngageDurationSeconds * tuning.ReEngageDurationMultiplier);
        if (s._currentMood == PetMood.Skittish)
        {
            reEngageDuration *= 0.82;
        }
        s._interactionStateEndsAt = now.AddSeconds(reEngageDuration);
        s._lastInteractionStateChangeAt = now;
        s._interactionPauseEndsAt = null;
        s._interactionLookBackEndsAt = null;
        s._interactionNextLookBackAt = null;
        s._interactionHesitationStartsAt = null;
        s._interactionHasSulkAnchor = false;
        s._interactionSulkReaction = SulkReactionKind.None;
        s._interactionRewardVariant = RewardVariantKind.None;
        c.Behavior.InitializeInteractionFeel(ReEngageStandOffDistance);
        c.Behavior.BeginInteractionOrbit(ReEngageStandOffDistance);
        c.Presentation.TryShowEmotionBubble(c.Behavior.GetPrimaryBubbleCategoryForInteractionState(interaction), false);
        if (c.Random.NextDouble() < tuning.HesitationChance * (s._currentMood == PetMood.Curious ? 1.15 : 0.85))
        {
            c.Behavior.ScheduleInteractionHesitation(now, reEngageDuration * 0.18, reEngageDuration * 0.45);
        }
    }

    internal void EnterRewarded(TimeSpan now, string reason)
    {
        if (!CanRunAutonomous || c.Actions.CurrentAction != null) return;
        c.Presentation.TraceCursorBehavior(string.Format(CultureInfo.InvariantCulture, "interaction state {0}->{1} reason={2}", interaction, InteractionState.Rewarded, reason));
        interaction = InteractionState.Rewarded;
        s._interactionStateEndsAt = now.AddSeconds(c.Behavior.GetRandomizedInteractionDuration(RewardDurationSeconds * c.Behavior.GetActivePersonalityTuning().RewardDurationMultiplier));
        s._lastInteractionStateChangeAt = now;
        s._interactionPauseEndsAt = null;
        s._interactionLookBackEndsAt = null;
        s._interactionNextLookBackAt = null;
        s._interactionHesitationStartsAt = null;
        s._interactionHasSulkAnchor = false;
        s._interactionSulkReaction = SulkReactionKind.None;
        s._interactionRewardVariant = c.Behavior.ChooseRewardVariant();
        c.Presentation.TraceCursorBehavior(string.Format(CultureInfo.InvariantCulture, "reward variant={0}", s._interactionRewardVariant));
        c.Behavior.InitializeInteractionFeel(RewardOrbitRadius);
        c.Behavior.BeginInteractionOrbit(RewardOrbitRadius);
        c.Presentation.TryShowEmotionBubble(c.Behavior.GetPrimaryBubbleCategoryForInteractionState(interaction), true);
    }

    internal void BeginSeekingCharge()
    {
        if (!c.Fuel.IsFuelCritical() && !chargeCycleActive) return;
        var previous = state;
        if (state == PetState.SeekingCharge || state == PetState.Charging)
        {
            return;
        }

        chargeCycleActive = true;
        c.Actions.ClearActionQueue("critical fuel");
        ClearInteractionForControl();
        hasActionTarget = false;
        s._chargeTarget = c.Fuel.GetChargingTarget();
        s._target = s._chargeTarget;
        state = PetState.SeekingCharge;
        reaction = ReactionKind.None;
        s._idleUsesThinkingPause = false;
        s._stateEndsAt = c.Now.AddMinutes(1);
        ResetMotion(Cleanup.All);
        LogTransition(previous, "critical fuel");
    }

    internal void BeginCharging()
    {
        if (state == PetState.Charging) return;
        if (!chargeCycleActive || state != PetState.SeekingCharge) return;
        var previous = state;
        chargeCycleActive = true;
        state = PetState.Charging;
        reaction = ReactionKind.None;
        s._idleUsesThinkingPause = false;
        s._target = s._chargeTarget;
        s._velocity = PointF.Empty;
        s._stateEndsAt = c.Now.AddMinutes(1);
        ResetMotion(Cleanup.All);
        LogTransition(previous, "charger reached");
    }

    internal void FinishCharging()
    {
        if (!chargeCycleActive || s._fuel < ChargeResumeFuelThreshold) return;
        s._fuel = Math.Min(MaxFuel, s._fuel);
        chargeCycleActive = false;
        EnterRoaming(false, "charge complete");
        suppressAutonomousForStep = true;
    }

    internal void BeginGoToTargetAction(PointF target, ActionOrigin origin)
        => PrepareTargetAction(target, origin, PetState.GoToTarget);

    private void PrepareTargetAction(PointF target, ActionOrigin origin, PetState targetState)
    {
        if (!CanAcceptAction(origin)) return;
        var previous = state;
        ClearInteractionForControl();
        // Reuse the existing movement stack; only the intent owner changes.
        c.Coordinator.EnsureManualMovementAction();
        ResetMotion(Cleanup.Burst | Cleanup.Brake | Cleanup.Stunt | Cleanup.Hesitation | Cleanup.Avoidance);
        hasActionTarget = true;
        state = targetState;
        reaction = ReactionKind.None;
        s._idleUsesThinkingPause = false;
        s._target = c.Motion.ClampTargetToWorkArea(target, allowCrossMonitor: origin == ActionOrigin.User);
        s._stateEndsAt = c.Now.AddSeconds(c.Motion.GetManualGotoTimeoutSeconds(s._target));
        if (previous != state)
        {
            LogTransition(previous, "target action");
        }
    }

    internal void BeginPerformingActionState(ActionOrigin origin)
    {
        if (!CanAcceptAction(origin)) return;
        var previous = state;
        ClearInteractionForControl();
        c.Coordinator.EnsureManualMovementAction();
        hasActionTarget = false;
        state = PetState.PerformingAction;
        reaction = ReactionKind.None;
        s._idleUsesThinkingPause = false;
        LogTransition(previous, "performing action");
    }

    private void EnsureManualMovementAction()
    {
        hasActionTarget = false;
        if (state == PetState.Idle)
        {
            state = PetState.Roaming;
            s._stateEndsAt = c.Now.AddSeconds(c.Behavior.GetRoamingDurationSeconds());
        }

        c.Motion.EnsureActionTargetAhead();
    }

}


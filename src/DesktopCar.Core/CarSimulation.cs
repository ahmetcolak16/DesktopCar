using static DesktopCar.Core.SimulationTime;
using System.Drawing;
using static DesktopCar.Core.SimulationTuning;

namespace DesktopCar.Core;

public sealed class CarSimulation
{
    private readonly SimulationContext c;
    public static readonly TimeSpan FixedStep = TimeSpan.FromMilliseconds(16);
    public static readonly TimeSpan MaximumAcceptedGap = TimeSpan.FromMilliseconds(250);
    public const int MaximumStepsPerUpdate = 16;
    internal const int MaxPendingRequests = 64;
    private TimeSpan lastSample;
    private TimeSpan accumulator;
    private readonly Queue<Action> pendingRequests = new();
    private SimulationSnapshot cachedSnapshot;

    public CarSimulation(SimulationOptions options, SimulationInput initialInput,
        ISimulationClock clock = null, IRandomSource random = null, IObstacleProvider obstacles = null,
        IWorkAreaProvider screens = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        c = new(options, initialInput, clock ?? new SystemSimulationClock(),
            random ?? new SystemRandomSource(), obstacles ?? new EmptyObstacleProvider());
        lastSample = c.Clock.Elapsed;
        var s = c.State;
        c.Screens = screens;
        s._behaviorMode = Enum.IsDefined(options.BehaviorMode) ? options.BehaviorMode : BehaviorMode.Playful;
        s._personalityProfile = Enum.IsDefined(options.PersonalityProfile) ? options.PersonalityProfile : PersonalityProfile.Balanced;
        s._currentMood = PetMood.Curious;
        s._lastMeaningfulInteractionAt = c.Now;
        s._nextBoredAllowedAt = c.Now.AddSeconds(AttentionSeekCooldownSeconds);
        s._lastMoodChangeAt = c.Now;
        s._lastInteractionStateChangeAt = c.Now;
        s._lastFuelUpdateAt = c.Now;
        // The legacy constructor scheduled this before loading the saved personality.
        s._nextInteractionStateAllowedAt = c.Now.AddSeconds(
            c.Motion.RandomBetween(AttentionTimeoutSeconds * .9, AttentionTimeoutSeconds * 1.2));
        s._currentMood = c.Behavior.GetBaseMoodPreference();
        var area = initialInput.WorkArea;
        s._position = new PointF(area.Left + (area.Width - options.CarSize.Width) / 2f,
            area.Top + (area.Height - options.CarSize.Height) / 2f);
        s._target = s._position;
        s._windowPosition = Point.Round(s._position);
    }

    public SimulationSnapshot Snapshot
    {
        get
        {
            if (cachedSnapshot != null)
            {
                return cachedSnapshot;
            }

            var s = c.State;
            cachedSnapshot = new(s._position, s._velocity, s._target, s._heading, s._visualHeading,
                s._fuel, c.Coordinator.State, c.Coordinator.Reaction, c.Coordinator.Interaction, s._behaviorMode,
                s._personalityProfile, s._currentMood, s._visualScale, s._visualTiltDegrees,
                s._visualDrawOffset, s._visualJitter, s._activeBubbleIcon, Remaining(s._bubbleEndsAt, c.Now),
                c.Actions.CurrentAction?.Name, c.Actions.QueuedCount, c.IsMuted, c.Coordinator.Owner, c.Coordinator.CanAcceptMovementCommands);
            return cachedSnapshot;
        }
    }

    public void Start()
    {
        cachedSnapshot = null;
        c.Coordinator.BeginRoaming(false);
    }

    public void SetPosition(PointF position)
    {
        cachedSnapshot = null;
        c.State._position = position;
        c.State._windowPosition = Point.Round(position);
    }

    public void SetPaused(bool paused)
    {
        cachedSnapshot = null;
        c.Input = c.Input with { IsPaused = paused };
        if (!paused) return;
        c.State._velocity = PointF.Empty;
        c.State._idleNudge = PointF.Empty;
        c.State._idleHeadingOffset = 0;
    }

    private void EnqueueRequest(Action request)
    {
        while (pendingRequests.Count >= MaxPendingRequests)
        {
            pendingRequests.Dequeue();
        }
        pendingRequests.Enqueue(request);
    }

    public void SetMuted(bool muted) => EnqueueRequest(() => ApplyMuted(muted));

    private void ApplyMuted(bool muted)
    {
        c.IsMuted = muted;
        if (muted)
        {
            c.State._pendingSoundCue = SoundCue.None;
            c.Emit(SimulationEffectKind.StopSound, null);
        }
        c.Emit(SimulationEffectKind.SettingsChanged, null);
    }

    public void SetBehaviorMode(BehaviorMode mode) => EnqueueRequest(() =>
    {
        var validated = Enum.IsDefined(mode) ? mode : BehaviorMode.Playful;
        c.Behavior.ApplyBehaviorMode(validated);
        c.Emit(SimulationEffectKind.SettingsChanged, null);
    });
    public void SetPersonalityProfile(PersonalityProfile profile) => EnqueueRequest(() =>
    {
        var validated = Enum.IsDefined(profile) ? profile : PersonalityProfile.Balanced;
        c.Behavior.ApplyPersonalityProfile(validated);
        c.Emit(SimulationEffectKind.SettingsChanged, null);
    });

    public void ToggleMuted() => EnqueueRequest(() => ApplyMuted(!c.IsMuted));

    public void Execute(SimulationCommand command)
    {
        if (!Enum.IsDefined(command.Kind)) throw new ArgumentOutOfRangeException(nameof(command));
        EnqueueRequest(() => ApplyCommand(command));
    }

    private void ApplyCommand(SimulationCommand command)
    {
        if (!c.Coordinator.AcceptCommand(command.Kind)) return;
        switch (command.Kind)
        {
            case SimulationCommandKind.ClickInteraction: c.Actions.ReplaceActionQueue(new ClickFleeAction()); break;
            case SimulationCommandKind.Relocate:
                c.Coordinator.ResumeRoaming(true); break;
            case SimulationCommandKind.SpeedUp:
                c.Actions.EnqueueAction(new BoostAction(c.Motion.RandomBetween(1.7, 2), c.Motion.RandomBetween(.45, .75))); break;
            case SimulationCommandKind.BeginTargetSelection: c.Behavior.MarkMeaningfulInteraction(); break;
            case SimulationCommandKind.GoToPoint:
                c.Actions.ReplaceActionQueue(new GoToPointAction(c.Motion.ClampTargetToWorkArea(new PointF(
                    command.Target.X - c.Options.CarSize.Width / 2f,
                    command.Target.Y - c.Options.CarSize.Height / 2f), allowCrossMonitor: true))); break;
            case SimulationCommandKind.FollowCursor:
                c.Behavior.MarkMeaningfulInteraction(); c.Actions.ReplaceActionQueue(new FollowCursorAction()); break;
            case SimulationCommandKind.FleeCursor:
                c.Behavior.MarkMeaningfulInteraction(); c.Actions.ReplaceActionQueue(new FleeCursorAction()); break;
            case SimulationCommandKind.ResumeRoaming:
                c.Presentation.TraceCursorBehavior("resume roaming");
                c.Coordinator.ResumeRoaming(false); break;
            case SimulationCommandKind.HalfCircle: c.Actions.EnqueueAction(new HalfCircleAction()); break;
            case SimulationCommandKind.FullCircle: c.Actions.EnqueueAction(new FullCircleAction()); break;
            default: throw new ArgumentOutOfRangeException(nameof(command));
        }
    }

    // Host calls may be irregular; only fixed simulation steps change behavior.
    public SimulationSnapshot Update(SimulationInput input)
    {
        if (input.IsPaused && !c.Input.IsPaused) SetPaused(true);
        c.Input = input;
        var sample = c.Clock.Elapsed;
        var elapsed = sample - lastSample;
        lastSample = sample;
        if (elapsed < TimeSpan.Zero || elapsed > MaximumAcceptedGap)
        {
            accumulator = TimeSpan.Zero;
            return Snapshot;
        }
        accumulator += elapsed;
        var steps = 0;
        while (accumulator >= FixedStep && steps < MaximumStepsPerUpdate)
        {
            accumulator -= FixedStep;
            c.Now += FixedStep;
            Step();
            steps++;
        }
        return Snapshot;
    }

    // Preserve the legacy operation order and coefficients within each 16 ms step.
    private void Step()
    {
        cachedSnapshot = null;
        c.InvalidateWorkAreasCache();
        c.Coordinator.BeginStep();
        while (pendingRequests.TryDequeue(out var request)) request();
        var input = c.Input;
        var now = c.Now;
        c.Fuel.UpdateFuelSystem(now);
        if (input.IsDragging || input.IsMenuOpen || input.IsPaused) return;
        c.Actions.UpdateActionQueue();
        c.Behavior.UpdateDynamicMood(now);
        c.Behavior.UpdateInteractionState(now);
        var s = c.State;
        if (c.Coordinator.State == PetState.Charging && c.Actions.CurrentAction == null && !c.Coordinator.HasActionTarget)
        {
            c.Motion.UpdateChargingMotion(now);
            FinishFrame(now);
            return;
        }
        if (c.Actions.CurrentAction == null && !c.Coordinator.HasActionTarget)
        {
            if (c.Coordinator.Interaction == InteractionState.Passive)
            {
                c.Coordinator.TryEnterObservingCursor(now);
                if (c.Coordinator.State != PetState.ObservingCursor) c.Behavior.TryTriggerMouseReaction();
                c.Behavior.TryEnterBored(now);
                c.Motion.TryTriggerBurst();
                c.Motion.TryTriggerBrake();
                c.Motion.TryTriggerStunt();
            }
            c.Behavior.AdvanceBehaviorState();
        }
        else if (c.Actions.CurrentAction == null) c.Behavior.AdvanceBehaviorState();
        if (c.Coordinator.State == PetState.Charging) c.Motion.UpdateChargingMotion(now);
        else if (c.Coordinator.State == PetState.Idle) c.Motion.UpdateIdleMotion();
        else if (c.Coordinator.State == PetState.ObservingCursor) c.Motion.UpdateObservingCursorMotion(now);
        else c.Motion.UpdateRoamingMotion();
        FinishFrame(now);
        return;
    }

    private void FinishFrame(TimeSpan now)
    {
        c.Motion.UpdateVisualPolish(now);
        c.Presentation.ClearExpiredBubble(now);
        c.Presentation.TryPlayQueuedSound();
    }

    public IReadOnlyList<SimulationEffect> DrainEffects()
    {
        if (c.Effects.Count == 0) return Array.Empty<SimulationEffect>();
        var effects = c.Effects.ToArray();
        c.Effects.Clear();
        return effects;
    }
}

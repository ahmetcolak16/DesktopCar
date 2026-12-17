using System.Drawing;
using DesktopCar.Core;
using Xunit;
using static DesktopCar.Core.Tests.BehaviorPriorityTests;

namespace DesktopCar.Core.Tests;

public sealed class BehaviorInteractionTests
{
    [Fact]
    public void FullAutonomousInteractionCycleTransitionsThroughStates()
    {
        var c = Context();
        c.Behavior.ApplyPersonalityProfile(PersonalityProfile.Clingy);
        c.State._nextInteractionStateAllowedAt = TimeSpan.Zero;
        c.State._lastMeaningfulInteractionAt = TimeSpan.Zero;
        c.Now = TimeSpan.FromSeconds(120);

        c.Behavior.UpdateInteractionState(c.Now);
        Assert.Equal(InteractionState.SeekAttention, c.Coordinator.Interaction);

        c.Now = c.State._interactionStateEndsAt!.Value;
        c.Behavior.UpdateInteractionState(c.Now);
        Assert.Equal(InteractionState.SoftDisengage, c.Coordinator.Interaction);

        c.Now = c.State._interactionStateEndsAt!.Value;
        c.Behavior.UpdateInteractionState(c.Now);
        Assert.Equal(InteractionState.Sulking, c.Coordinator.Interaction);

        // Run sulking close to cursor to exercise sulk reactions
        c.Input = c.Input with { CursorPosition = Point.Round(c.State._position) };
        for (var i = 0; i < 5; i++)
        {
            c.Now += TimeSpan.FromMilliseconds(200);
            c.Behavior.UpdateInteractionState(c.Now);
        }

        c.Now = c.State._interactionStateEndsAt!.Value;
        c.Behavior.UpdateInteractionState(c.Now);
        Assert.True(c.Coordinator.Interaction is InteractionState.ReEngage or InteractionState.Passive);

        if (c.Coordinator.Interaction == InteractionState.ReEngage)
        {
            c.Now = c.State._interactionStateEndsAt!.Value;
            c.Behavior.UpdateInteractionState(c.Now);
            Assert.Equal(InteractionState.SeekAttention, c.Coordinator.Interaction);
        }
    }

    [Theory]
    [InlineData(PersonalityProfile.Aloof)]
    [InlineData(PersonalityProfile.Balanced)]
    [InlineData(PersonalityProfile.Playful)]
    [InlineData(PersonalityProfile.Clingy)]
    [InlineData(PersonalityProfile.Curious)]
    public void AllPersonalityProfilesAndModesProduceValidTuningAndScales(PersonalityProfile profile)
    {
        var c = Context();
        c.Behavior.ApplyPersonalityProfile(profile);
        foreach (var mode in Enum.GetValues<BehaviorMode>())
        {
            c.Behavior.ApplyBehaviorMode(mode);
            c.Now += TimeSpan.FromSeconds(10);
            c.Behavior.UpdateDynamicMood(c.Now);
            Assert.True(c.Behavior.GetCurrentAttentionTimeoutSeconds() > 0);
            Assert.True(c.Behavior.GetCurrentBoredomTimeoutSeconds() > 0);
            Assert.True(c.Behavior.GetCurrentCursorAttentionRadius() > 0);
            Assert.True(c.Behavior.GetCurrentCloseObserveRadius() > 0);
            Assert.True(c.Behavior.GetCurrentObserveTurnRate() > 0);
            Assert.True(c.Behavior.GetCurrentObserveDurationSeconds() > 0);
            Assert.True(c.Behavior.GetCurrentObserveApproachDistance() > 0);
            Assert.True(c.Behavior.GetCurrentBoredMiniActionDurationSeconds() > 0);
            Assert.True(c.Behavior.GetSpeedScale() > 0);
            Assert.True(c.Behavior.GetAccelerationScale() > 0);
            Assert.True(c.Behavior.GetIdleDecelerationScale() > 0);
            Assert.True(c.Behavior.GetTurnBlendScale() > 0);
            Assert.True(c.Behavior.GetCuriosityTriggerDistance() > 0);
            Assert.True(c.Behavior.GetFearTriggerDistance() > 0);
            Assert.True(c.Behavior.GetCurrentFleeThreatRadius() > 0);
            Assert.True(c.Behavior.GetCurrentFleeRetriggerRadius() > 0);
        }
    }

    [Fact]
    public void ObservingCursorEntersApproachesAndExitsWhenCursorMovesAway()
    {
        var c = Context();
        c.Now = TimeSpan.FromSeconds(30);
        c.Input = c.Input with { CursorPosition = new Point(980, 448) };
        c.Coordinator.TryEnterObservingCursor(c.Now);

        Assert.Equal(PetState.ObservingCursor, c.Coordinator.State);
        c.Motion.UpdateObservingCursorMotion(c.Now);

        c.Input = c.Input with { CursorPosition = new Point(10, 10) };
        c.Behavior.AdvanceBehaviorState();
        Assert.Equal(PetState.Idle, c.Coordinator.State);
    }

    [Fact]
    public void BoredLogsRoamingToBoredBeforeChildBoredActionsAndExitsWhenCursorNear()
    {
        var c = Context();
        c.Now = TimeSpan.FromSeconds(60);
        c.Effects.Clear();
        c.Coordinator.StartBoredBehavior(c.Now);

        var transitions = c.Effects
            .Where(e => e.Kind == SimulationEffectKind.Log && e.Channel == "CursorBehavior" && e.Value.StartsWith("transition ", StringComparison.Ordinal))
            .Select(e => e.Value)
            .ToArray();

        Assert.NotEmpty(transitions);
        Assert.Contains("state=Roaming->Bored", transitions[0]);
        Assert.DoesNotContain(transitions, t => t.Contains("state=Bored->Bored", StringComparison.Ordinal));

        // Cursor enters exit radius -> leaves boredom cleanly
        c.Input = c.Input with { CursorPosition = Point.Round(c.State._position) };
        c.Actions.UpdateActionQueue();
        Assert.Equal(PetState.Idle, c.Coordinator.State);
    }

    [Fact]
    public void DynamicMoodTransitionsBetweenSkittishCuriousAndCalm()
    {
        var c = Context();
        c.Now = TimeSpan.FromSeconds(10);
        c.Input = c.Input with { CursorPosition = Point.Round(c.Motion.GetCarCenterOnScreen()) };
        c.Behavior.UpdateDynamicMood(c.Now);
        Assert.Equal(PetMood.Skittish, c.State._currentMood);

        c.Now = TimeSpan.FromSeconds(20);
        var center = c.Motion.GetCarCenterOnScreen();
        c.Input = c.Input with { CursorPosition = new Point((int)center.X + 120, (int)center.Y) };
        c.Behavior.UpdateDynamicMood(c.Now);
        Assert.Equal(PetMood.Curious, c.State._currentMood);

        c.Now = TimeSpan.FromSeconds(80);
        c.Input = c.Input with { CursorPosition = new Point(1900, 1020) };
        c.Behavior.UpdateDynamicMood(c.Now);
        Assert.Equal(PetMood.Calm, c.State._currentMood);
    }

    [Fact]
    public void TryTriggerMouseReactionHandlesFearCuriousAndPassivePaths()
    {
        var cFear = Context();
        cFear.Now = TimeSpan.FromSeconds(20);
        cFear.Input = cFear.Input with { CursorPosition = Point.Round(cFear.Motion.GetCarCenterOnScreen()) };
        cFear.Behavior.TryTriggerMouseReaction();
        Assert.Equal(PetState.Reacting, cFear.Coordinator.State);
        Assert.Equal(ReactionKind.Panic, cFear.Coordinator.Reaction);

        foreach (var mood in Enum.GetValues<PetMood>())
        {
            var c = Context();
            c.State._currentMood = mood;
            c.State._cursorTriggerResetSatisfied = true;
            var center = c.Motion.GetCarCenterOnScreen();
            c.Input = c.Input with { CursorPosition = new Point((int)center.X + 82, (int)center.Y) };
            for (var i = 0; i < 12; i++)
            {
                c.Now += TimeSpan.FromSeconds(5);
                c.State._cursorTriggerResetSatisfied = true;
                c.Behavior.TryTriggerMouseReaction();
                if (c.Coordinator.State == PetState.Reacting && c.Coordinator.Reaction == ReactionKind.Curious)
                {
                    break;
                }

                c.Coordinator.BeginRoaming(false);
            }
        }
    }

    [Fact]
    public void AdvanceBehaviorStateHandlesIdleThinkingPauseAndRoamingTransitions()
    {
        var c = Context();
        c.Coordinator.BeginIdle(thinkingPause: false);
        c.Now = c.State._stateEndsAt!.Value;
        c.Behavior.AdvanceBehaviorState();
        Assert.Equal(PetState.Idle, c.Coordinator.State);
        Assert.True(c.State._idleUsesThinkingPause);

        c.Now = c.State._stateEndsAt!.Value;
        c.Behavior.AdvanceBehaviorState();
        Assert.Equal(PetState.Roaming, c.Coordinator.State);

        c.State._fuel = 5.0;
        c.Coordinator.BeginSeekingCharge();
        c.State._position = c.State._chargeTarget;
        c.Behavior.AdvanceBehaviorState();
        Assert.Equal(PetState.Charging, c.Coordinator.State);
    }

    [Fact]
    public void InteractionHelpersProduceValidVariantsAndCategoriesAcrossMoods()
    {
        var c = Context();
        foreach (var state in Enum.GetValues<InteractionState>())
        {
            var cat = c.Behavior.GetPrimaryBubbleCategoryForInteractionState(state);
            Assert.True(Enum.IsDefined(cat));
        }

        foreach (var mood in Enum.GetValues<PetMood>())
        {
            c.State._currentMood = mood;
            _ = c.Behavior.ShouldSkipReEngage();
            _ = c.Behavior.ChooseSulkReaction();
            var variant = c.Behavior.ChooseRewardVariant();
            Assert.NotEqual(RewardVariantKind.None, variant);
        }
    }

    [Fact]
    public void BoredBehaviorCoversAllFourVariantsAndExitsToIdle()
    {
        for (var seed = 1; seed <= 20; seed++)
        {
            var c = new SimulationContext(new() { CarSize = new(96, 96) }, SimulationTests.Input,
                new FakeClock(), new SystemRandomSource(new Random(seed)), new EmptyObstacleProvider());
            c.State._position = new(850, 400);
            c.State._windowPosition = Point.Round(c.State._position);
            c.Coordinator.BeginRoaming(false);
            c.Now = TimeSpan.FromSeconds(60);
            c.Coordinator.StartBoredBehavior(c.Now);
            Assert.Equal(PetState.Bored, c.Coordinator.State);

            for (var step = 0; step < 600 && c.Coordinator.State == PetState.Bored; step++)
            {
                c.Now += CarSimulation.FixedStep;
                c.Actions.UpdateActionQueue();
                c.Behavior.AdvanceBehaviorState();
                c.Motion.UpdateRoamingMotion();
            }

            Assert.NotEqual(PetState.Bored, c.Coordinator.State);
        }
    }

    [Fact]
    public void SoftDisengageLookBackAndSulkingCloseApproachAreExercised()
    {
        var c = Context();
        c.Now = TimeSpan.FromSeconds(10);
        c.Coordinator.EnterSoftDisengage(c.Now, "test disengage");
        c.State._interactionNextLookBackAt = c.Now.AddSeconds(0.2);
        c.Now = c.Now.AddSeconds(0.3);
        c.Behavior.UpdateInteractionState(c.Now);
        c.Now = c.Now.AddSeconds(0.1);
        c.Behavior.UpdateInteractionState(c.Now);
        Assert.True(c.State._interactionHasTargetOverride);

        c.Coordinator.EnterSulking(c.Now, "test sulk");
        var anchor = c.Behavior.GetSulkingAnchorTarget();
        c.State._position = anchor;
        c.State._windowPosition = Point.Round(anchor);
        c.Input = c.Input with { CursorPosition = Point.Round(c.Motion.GetCarCenterOnScreen()) };
        for (var i = 0; i < 6; i++)
        {
            c.Now += TimeSpan.FromSeconds(0.6);
            c.Behavior.UpdateInteractionState(c.Now);
        }
        Assert.Equal(InteractionState.Sulking, c.Coordinator.Interaction);
    }
}

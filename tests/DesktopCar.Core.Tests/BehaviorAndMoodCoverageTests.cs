using System.Drawing;
using DesktopCar.Core;
using Xunit;
using static DesktopCar.Core.Tests.SimulationTests;

namespace DesktopCar.Core.Tests;

public sealed class BehaviorAndMoodCoverageTests
{
    private sealed class FixedRandom : IRandomSource
    {
        private readonly double[] _doubles;
        private int _index;

        public FixedRandom(params double[] doubles) => _doubles = doubles.Length > 0 ? doubles : new[] { 0.5 };
        public double NextDouble() => _doubles[_index++ % _doubles.Length];
        public int Next(int maximum) => maximum <= 0 ? 0 : Math.Min(maximum - 1, (int)(NextDouble() * maximum));
        public int Next(int minimum, int maximum) => minimum >= maximum ? minimum : minimum + Next(maximum - minimum);
    }

    private sealed class ListObstacleProvider : IObstacleProvider
    {
        private readonly Obstacle[] _obstacles;
        public ListObstacleProvider(params Obstacle[] obstacles) => _obstacles = obstacles;
        public IEnumerable<Obstacle> GetObstacles() => _obstacles;
    }

    private static SimulationOptions RichOptions(BehaviorMode mode = BehaviorMode.Playful, PersonalityProfile profile = PersonalityProfile.Balanced)
    {
        return new SimulationOptions
        {
            CarSize = new Size(96, 96),
            BehaviorMode = mode,
            PersonalityProfile = profile,
            EmotionIcons = new Dictionary<EmotionCategory, List<string>>
            {
                [EmotionCategory.Neutral] = new() { "icon_1.png", "icon_4.png" },
                [EmotionCategory.Attention] = new() { "icon_15.png", "icon_16.png" },
                [EmotionCategory.Happy] = new() { "icon_10.png", "icon_17.png" },
                [EmotionCategory.Love] = new() { "icon_9.png", "icon_20.png" },
                [EmotionCategory.Annoyed] = new() { "icon_13.png", "icon_14.png" },
                [EmotionCategory.ConfusedThinking] = new() { "icon_44.png" }
            },
            AvailableBubbleIcons = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "icon_1.png", "icon_4.png", "icon_15.png", "icon_16.png",
                "icon_10.png", "icon_17.png", "icon_9.png", "icon_20.png",
                "icon_13.png", "icon_14.png", "icon_44.png"
            }
        };
    }

    [Theory]
    [InlineData(BehaviorMode.Calm, PersonalityProfile.Aloof)]
    [InlineData(BehaviorMode.Playful, PersonalityProfile.Balanced)]
    [InlineData(BehaviorMode.Shy, PersonalityProfile.Playful)]
    [InlineData(BehaviorMode.Playful, PersonalityProfile.Clingy)]
    [InlineData(BehaviorMode.Calm, PersonalityProfile.Curious)]
    public void AllBehaviorModesAndPersonalityProfilesExecuteFullLifecycleCleanly(BehaviorMode mode, PersonalityProfile profile)
    {
        var c = BehaviorPriorityTests.Context();
        c.Behavior.ApplyBehaviorMode(mode);
        c.Behavior.ApplyPersonalityProfile(profile);

        Assert.True(c.Behavior.GetCurrentAttentionTimeoutSeconds() > 0);
        Assert.True(c.Behavior.GetRoamingDurationSeconds() > 0);
        Assert.True(c.Behavior.GetIdleDurationSeconds() > 0);
        Assert.True(c.Behavior.GetThinkingDurationSeconds() > 0);
        Assert.True(c.Behavior.GetSpeedScale() > 0);
        Assert.True(c.Behavior.GetAccelerationScale() > 0);
        Assert.True(c.Behavior.GetIdleDecelerationScale() > 0);
        Assert.True(c.Behavior.GetTurnBlendScale() > 0);
        Assert.True(c.Behavior.GetCurrentCursorAttentionRadius() > 0);
        Assert.True(c.Behavior.GetCurrentCloseObserveRadius() > 0);
        Assert.True(c.Behavior.GetCurrentObserveTurnRate() > 0);
        Assert.True(c.Behavior.GetCurrentObserveDurationSeconds() > 0);
        Assert.True(c.Behavior.GetCurrentObserveApproachDistance() > 0);
        Assert.True(c.Behavior.GetCurrentBoredomTimeoutSeconds() > 0);
        Assert.True(c.Behavior.GetCurrentBoredMiniActionDurationSeconds() > 0);
        Assert.True(c.Behavior.GetFearTriggerDistance() > 0);
        Assert.True(c.Behavior.GetCurrentFleeThreatRadius() > 0);
        Assert.True(c.Behavior.GetCurrentFleeRetriggerRadius() > 0);
        Assert.True(c.Behavior.GetCuriosityTriggerDistance() > 0);
        Assert.InRange(c.Behavior.GetCurrentCuriosityChance(), 0.0, 1.0);
        Assert.True(c.Behavior.GetCurrentCursorTriggerCooldownSeconds() > 0);
    }

    [Fact]
    public void InteractionStatesExerciseSeekSoftDisengageSulkAllReactionsReEngageAndRewardedVariants()
    {
        var c = BehaviorPriorityTests.Context();
        c.Coordinator.BeginRoaming(false);

        foreach (var mood in new[] { PetMood.Calm, PetMood.Curious, PetMood.Skittish })
        {
            c.State._currentMood = mood;

            // SeekAttention (normal + hesitating + close cursor comfort push)
            c.Coordinator.EnterSeekAttention(c.Now, "test seek");
            c.State._interactionHesitationStartsAt = c.Now.AddSeconds(10);
            c.Input = c.Input with { CursorPosition = Point.Round(c.Motion.GetCarCenterOnScreen()) };
            c.Behavior.UpdateSeekAttentionIntent(c.Now);
            Assert.True(c.State._interactionHasTargetOverride);

            c.State._interactionHesitationStartsAt = c.Now;
            c.Behavior.UpdateSeekAttentionIntent(c.Now);

            // SoftDisengage (normal + look-back trigger + active look-back)
            c.Coordinator.EnterSoftDisengage(c.Now, "test disengage");
            c.State._interactionNextLookBackAt = c.Now;
            c.Behavior.UpdateSoftDisengageIntent(c.Now);
            Assert.NotNull(c.State._interactionLookBackEndsAt);
            c.Behavior.UpdateSoftDisengageIntent(c.Now);

            // Sulking (approaching anchor + arrived + all 3 SulkReactionKind)
            c.Coordinator.EnterSulking(c.Now, "test sulk");
            c.Behavior.UpdateSulkingIntent(c.Now);

            var sulkTarget = c.Behavior.GetSulkingAnchorTarget();
            c.State._position = sulkTarget;
            c.State._windowPosition = Point.Round(sulkTarget);
            c.Input = c.Input with { CursorPosition = new Point(sulkTarget.X > 900 ? 100 : 1800, 500) };
            c.Behavior.UpdateSulkingIntent(c.Now);
            Assert.Equal(SulkReactionKind.None, c.State._interactionSulkReaction);

            var center = Point.Round(c.Motion.GetCarCenterOnScreen());
            c.Input = c.Input with { CursorPosition = new Point(center.X + 10, center.Y + 5) };
            // Also hit auto-choose branch when None
            c.State._interactionSulkReaction = SulkReactionKind.None;
            c.Behavior.UpdateSulkingIntent(c.Now);
            Assert.NotEqual(SulkReactionKind.None, c.State._interactionSulkReaction);

            foreach (var reaction in new[] { SulkReactionKind.TurnAway, SulkReactionKind.FreezeThenMove, SulkReactionKind.SideStep })
            {
                c.State._interactionSulkReaction = reaction;
                c.State._interactionPauseEndsAt = c.Now.AddSeconds(1);
                c.Behavior.UpdateSulkingIntent(c.Now);
                c.State._interactionPauseEndsAt = c.Now.AddSeconds(-1);
                c.Behavior.UpdateSulkingIntent(c.Now);
            }

            // ReEngage (normal + hesitating)
            c.Coordinator.EnterReEngage(c.Now, "test reengage");
            c.State._interactionHesitationStartsAt = c.Now.AddSeconds(10);
            c.Behavior.UpdateReEngageIntent(c.Now);
            c.State._interactionHesitationStartsAt = c.Now;
            c.Behavior.UpdateReEngageIntent(c.Now);

            // Rewarded (all 3 variants)
            c.Coordinator.EnterRewarded(c.Now, "test reward");
            foreach (var variant in new[] { RewardVariantKind.TightCircle, RewardVariantKind.QuickArcReturn, RewardVariantKind.BurstStop })
            {
                c.State._interactionRewardVariant = variant;
                c.State._lastInteractionStateChangeAt = c.Now;
                c.Behavior.UpdateRewardedIntent(c.Now);
                c.State._lastInteractionStateChangeAt = c.Now.AddSeconds(-5);
                c.Behavior.UpdateRewardedIntent(c.Now);
            }
        }

        // Verify interaction state bubble categories across low and high RNG rolls
        Assert.Equal(EmotionCategory.Attention, c.Behavior.GetPrimaryBubbleCategoryForInteractionState(InteractionState.SeekAttention));
        c.State._currentMood = PetMood.Calm;
        Assert.Equal(EmotionCategory.Neutral, c.Behavior.GetPrimaryBubbleCategoryForInteractionState(InteractionState.SoftDisengage));
        c.State._currentMood = PetMood.Curious;
        Assert.Contains(c.Behavior.GetPrimaryBubbleCategoryForInteractionState(InteractionState.SoftDisengage),
            new[] { EmotionCategory.ConfusedThinking, EmotionCategory.Annoyed });
        Assert.Equal(EmotionCategory.Annoyed, c.Behavior.GetPrimaryBubbleCategoryForInteractionState(InteractionState.Sulking));
        Assert.Contains(c.Behavior.GetPrimaryBubbleCategoryForInteractionState(InteractionState.ReEngage),
            new[] { EmotionCategory.Attention, EmotionCategory.ConfusedThinking });
        Assert.Contains(c.Behavior.GetPrimaryBubbleCategoryForInteractionState(InteractionState.Rewarded),
            new[] { EmotionCategory.Happy, EmotionCategory.Love });
        Assert.Equal(EmotionCategory.Neutral, c.Behavior.GetPrimaryBubbleCategoryForInteractionState(InteractionState.Passive));
    }

    [Fact]
    public void InteractionStateMachineProgressesThroughFullAutomaticCycleAndRequestReward()
    {
        var c = BehaviorPriorityTests.Context();
        c.Coordinator.BeginRoaming(false);

        // Passive -> SeekAttention -> SoftDisengage -> Sulking -> ReEngage -> SeekAttention
        c.State._nextInteractionStateAllowedAt = TimeSpan.Zero;
        c.State._lastMeaningfulInteractionAt = TimeSpan.Zero;
        c.Now = TimeSpan.FromSeconds(c.Behavior.GetCurrentAttentionTimeoutSeconds() + 5.0);
        c.Behavior.UpdateInteractionState(c.Now);
        Assert.Equal(InteractionState.SeekAttention, c.Coordinator.Interaction);

        c.Now = c.State._interactionStateEndsAt!.Value.AddSeconds(0.1);
        c.Behavior.UpdateInteractionState(c.Now);
        Assert.Equal(InteractionState.SoftDisengage, c.Coordinator.Interaction);

        c.Now = c.State._interactionStateEndsAt!.Value.AddSeconds(0.1);
        c.Behavior.UpdateInteractionState(c.Now);
        Assert.Equal(InteractionState.Sulking, c.Coordinator.Interaction);

        // Sulk expiration -> ReEngage or Passive depending on skip roll
        c.Now = c.State._interactionStateEndsAt!.Value.AddSeconds(0.1);
        c.Behavior.UpdateInteractionState(c.Now);
        Assert.True(c.Coordinator.Interaction is InteractionState.ReEngage or InteractionState.Passive);

        // ReEngage expiration -> SeekAttention
        c.Coordinator.EnterReEngage(c.Now, "force reengage");
        c.Now = c.State._interactionStateEndsAt!.Value.AddSeconds(0.1);
        c.Behavior.UpdateInteractionState(c.Now);
        Assert.Equal(InteractionState.SeekAttention, c.Coordinator.Interaction);

        // RequestInteractionReward transitions into Rewarded, then expires back to Passive
        c.Behavior.RequestInteractionReward("test reward");
        c.Behavior.UpdateInteractionState(c.Now);
        Assert.Equal(InteractionState.Rewarded, c.Coordinator.Interaction);

        c.Now = c.State._interactionStateEndsAt!.Value.AddSeconds(0.1);
        c.Behavior.UpdateInteractionState(c.Now);
        Assert.Equal(InteractionState.Passive, c.Coordinator.Interaction);
    }

    [Fact]
    public void BehaviorControllerCoversMouseReactionsMoodChangesSulkRewardSelectionAndBoredom()
    {
        var clock = new FixedTestClock();
        var options = RichOptions(BehaviorMode.Shy, PersonalityProfile.Aloof);

        // Exercise all ChooseSulkReaction and ChooseRewardVariant branches using controlled RNG
        foreach (var roll in new[] { 0.01, 0.50, 0.99 })
        {
            var c = new SimulationContext(options, Input, clock, new FixedRandom(roll), new EmptyObstacleProvider());
            c.Coordinator.BeginRoaming(false);

            var sulk1 = c.Behavior.ChooseSulkReaction();
            c.State._lastSulkReaction = sulk1;
            var sulk2 = c.Behavior.ChooseSulkReaction();
            Assert.NotEqual(SulkReactionKind.None, sulk2);

            var reward1 = c.Behavior.ChooseRewardVariant();
            c.State._lastRewardVariant = reward1;
            var reward2 = c.Behavior.ChooseRewardVariant();
            Assert.NotEqual(RewardVariantKind.None, reward2);

            c.Behavior.ShouldSkipReEngage();
            c.Coordinator.StartBoredBehavior(c.Now);
            Assert.Equal(PetState.Bored, c.Coordinator.State);
        }

        // Tiny work area fallback in PickNewTarget
        var tinyInput = new SimulationInput(new Point(10, 10), new Rectangle(0, 0, 80, 80));
        var cTiny = new SimulationContext(options, tinyInput, clock, new FixedRandom(0.1), new EmptyObstacleProvider());
        cTiny.State._position = new PointF(20, 20);
        cTiny.Behavior.PickNewTarget(biasAwayFromCurrent: true);
        Assert.Equal(cTiny.State._position, cTiny.State._target);

        // Mouse reactions: Panic (close), Curious (mid), Passive, cooldown blocked
        var cReact = new SimulationContext(RichOptions(BehaviorMode.Playful, PersonalityProfile.Curious), Input, clock, new FixedRandom(0.05, 0.05, 0.5, 0.95), new EmptyObstacleProvider());
        cReact.State._position = new PointF(500, 500);
        cReact.State._windowPosition = new Point(500, 500);
        cReact.Coordinator.BeginRoaming(false);

        // Very close -> Panic reaction
        cReact.Now = TimeSpan.FromSeconds(10);
        cReact.Input = cReact.Input with { CursorPosition = new Point(548, 548) };
        cReact.Behavior.TryTriggerMouseReaction();
        Assert.Equal(ReactionKind.Panic, cReact.Coordinator.Reaction);

        // Reset cursor far away, return to roaming, approach to curious range
        cReact.Now = TimeSpan.FromSeconds(25);
        cReact.Coordinator.BeginRoaming(false);
        cReact.Input = cReact.Input with { CursorPosition = new Point(1500, 900) };
        cReact.Behavior.TryTriggerMouseReaction(); // resets strict cursor trigger
        cReact.Now = TimeSpan.FromSeconds(30);
        cReact.Input = cReact.Input with { CursorPosition = new Point(680, 548) };
        cReact.Behavior.TryTriggerMouseReaction();

        // Observing cursor entry, motion, close-observe deceleration, and exit
        cReact.Coordinator.BeginRoaming(false);
        cReact.Now = TimeSpan.FromSeconds(45);
        cReact.State._nextObserveAllowedAt = TimeSpan.Zero;
        cReact.Input = cReact.Input with { CursorPosition = new Point(620, 548) };
        cReact.Coordinator.TryEnterObservingCursor(cReact.Now);
        cReact.Motion.UpdateObservingCursorMotion(cReact.Now);
        // Zero cursor distance -> falls back to idle motion
        cReact.Input = cReact.Input with { CursorPosition = Point.Round(cReact.Motion.GetCarCenterOnScreen()) };
        cReact.Motion.UpdateObservingCursorMotion(cReact.Now);
        // Exit observing on far cursor
        cReact.Input = cReact.Input with { CursorPosition = new Point(1800, 900) };
        cReact.Behavior.AdvanceBehaviorState();

        // Dynamic mood updates (Skittish -> Calm/Curious recovery + cooldown log)
        cReact.State._currentMood = PetMood.Skittish;
        cReact.State._lastSkittishTriggerAt = TimeSpan.FromSeconds(45);
        cReact.Now = TimeSpan.FromSeconds(46);
        cReact.Behavior.RequestMoodChange(PetMood.Calm, "cooldown check");
        cReact.Now = TimeSpan.FromSeconds(120);
        cReact.Behavior.UpdateDynamicMood(cReact.Now);
        Assert.NotEqual(PetMood.Skittish, cReact.State._currentMood);
    }

    [Fact]
    public void MotionControllerCoversStuntsAvoidanceBranchesVisualPolishChargingWatchAndBounce()
    {
        var clock = new FixedTestClock();
        // Obstacles on both sides and ahead to exercise all ChooseManualAvoidanceDirection branches
        var obstacles = new ListObstacleProvider(
            new Obstacle(new Rectangle(620, 480, 120, 120), "BlockAhead"),
            new Obstacle(new Rectangle(580, 350, 120, 110), "BlockLeft"));
        var c = new SimulationContext(RichOptions(), Input, clock, new FixedRandom(0.05, 0.2, 0.8), obstacles);
        c.State._position = new PointF(500, 500);
        c.State._windowPosition = new Point(500, 500);
        c.State._heading = 0f;
        c.State._velocity = new PointF(4f, 0f);
        c.Coordinator.BeginGoToTargetAction(new PointF(1200, 500), ActionOrigin.User);

        // Avoidance steers around ahead obstacle (non-zero offset)
        var offset = c.Motion.GetManualAvoidanceOffset(0f, 4.0);
        Assert.NotEqual(0f, offset);

        // Exercise ChooseManualAvoidanceDirection branches directly (left-clear, right-clear, cross-product, heading-tie)
        var onlyLeftObstacle = new[] { new Obstacle(new Rectangle(620, 420, 80, 80), "LeftObs") };
        var onlyRightObstacle = new[] { new Obstacle(new Rectangle(620, 580, 80, 80), "RightObs") };
        var dirWhenLeftBlocked = c.Motion.ChooseManualAvoidanceDirection(0f, 4.0, new Rectangle(620, 480, 100, 100), onlyLeftObstacle);
        var dirWhenRightBlocked = c.Motion.ChooseManualAvoidanceDirection(0f, 4.0, new Rectangle(620, 480, 100, 100), onlyRightObstacle);
        Assert.Equal(1, dirWhenLeftBlocked);
        Assert.Equal(-1, dirWhenRightBlocked);
        // Symmetric ahead obstacle -> cross-product / heading / random tie-break
        c.State._heading = 10f;
        Assert.NotEqual(0, c.Motion.ChooseManualAvoidanceDirection(0f, 4.0, new Rectangle(640, 498, 100, 100), Array.Empty<Obstacle>()));
        c.State._heading = 0f;
        Assert.NotEqual(0, c.Motion.ChooseManualAvoidanceDirection(0f, 4.0, new Rectangle(640, 498, 100, 100), Array.Empty<Obstacle>()));

        // Zero-distance cursor helpers
        var exactCenter = Point.Round(c.Motion.GetCarCenterOnScreen());
        c.Input = c.Input with { CursorPosition = exactCenter };
        Assert.Equal(c.Motion.GetCarCenterOnScreen(), c.Motion.GetTowardCursorTarget(50f));
        c.Motion.GetAwayTargetFromCursor(50f);
        c.Motion.GetFollowCursorTarget();

        // Avoidance lock release when clear
        c.State._heading = 180f;
        c.State._manualAvoidanceLockedUntil = c.Now.AddSeconds(1);
        var releaseOffset = c.Motion.GetManualAvoidanceOffset(180f, 4.0);
        Assert.NotEqual(0f, releaseOffset);

        // Skipping avoidance when speed is too low
        Assert.Equal(0f, c.Motion.GetManualAvoidanceOffset(0f, 0.1));

        // Burst, brake, stunt, hesitation triggers
        c.Coordinator.BeginRoaming(false);
        c.Now = TimeSpan.FromSeconds(20);
        c.State._nextBurstCheckAt = TimeSpan.Zero;
        c.Motion.TryTriggerBurst();
        c.Motion.ClearBurst();
        c.State._nextBrakeCheckAt = TimeSpan.Zero;
        c.Motion.TryTriggerBrake();
        c.Motion.ClearBrake();
        c.State._nextStuntCheckAt = TimeSpan.Zero;
        c.Motion.TryTriggerStunt();
        c.Motion.TryStartHesitation();

        // Stunt lifecycle: HalfCircle, FullCircle, Random + abort conditions
        foreach (var kind in new[] { PlayfulStuntKind.HalfCircle, PlayfulStuntKind.FullCircle, PlayfulStuntKind.Random })
        {
            c.Motion.StartPlayfulStunt(c.Now, kind);
            Assert.True(c.Motion.TryApplyPlayfulStunt(PointF.Empty, out _));
            Assert.False(c.Motion.TryApplyPlayfulStunt(new PointF(0.6f, 0f), out _));
        }

        c.Motion.StartPlayfulStunt(c.Now, PlayfulStuntKind.HalfCircle);
        c.Now = c.State._stuntEndsAt!.Value.AddSeconds(1);
        Assert.False(c.Motion.TryApplyPlayfulStunt(PointF.Empty, out _));

        c.Motion.StartPlayfulStunt(c.Now, PlayfulStuntKind.HalfCircle);
        c.State._stuntCenter = c.Motion.GetCarCenterOnScreen();
        Assert.False(c.Motion.TryApplyPlayfulStunt(PointF.Empty, out _));

        // Visual polish wake pulse (visually idle -> moving) and charging cursor watch
        c.State._wasVisuallyIdle = true;
        c.State._velocity = new PointF(3f, 0f);
        c.Motion.UpdateVisualPolish(c.Now);
        c.Motion.UpdateVisualPolish(c.Now.AddMilliseconds(32));

        c.Coordinator.BeginSeekingCharge();
        c.Coordinator.BeginCharging();
        c.Input = c.Input with { CursorPosition = new Point(560, 540) };
        c.Motion.UpdateChargingMotion(c.Now);

        // Corner edge bounce & low-speed no-bounce guard
        c.Coordinator.FinishCharging();
        c.State._position = new PointF(16, 16);
        c.State._heading = 10f;
        c.Motion.ApplyEdgeBounce(1, 0, new PointF(-0.1f, 0f)); // Below EdgeBounceMinSpeed -> no-op
        c.Motion.ApplyEdgeBounce(1, 1, new PointF(-4f, -4f));
        Assert.True(c.State._velocity.X > 0 && c.State._velocity.Y > 0);

        // EnsureActionTargetAhead near edge picks a new target
        c.State._position = new PointF(1800, 500);
        c.State._target = new PointF(1805, 500);
        c.State._heading = 0f;
        c.Motion.EnsureActionTargetAhead();

        // PresentationController bubbles, duplicate avoidance, expiry, and sounds
        c.Now = TimeSpan.FromSeconds(50);
        c.Presentation.TryShowEmotionBubble(EmotionCategory.Happy, force: true);
        Assert.NotNull(c.State._activeBubbleIcon);
        c.Presentation.ClearExpiredBubble(c.State._bubbleEndsAt!.Value.AddSeconds(1));
        Assert.Null(c.State._activeBubbleIcon);

        c.Coordinator.BeginIdle();
        c.State._nextIdleSoundAt = TimeSpan.Zero;
        c.Presentation.TryQueueIdleSound(c.Now);
        c.Presentation.QueueSound(SoundCue.Curious);
        c.Presentation.QueueSound(SoundCue.Panic);
        c.Now = c.Now.AddSeconds(2);
        c.Presentation.TryPlayQueuedSound();
        c.IsMuted = true;
        c.Presentation.QueueSound(SoundCue.Click);
        c.Presentation.TryPlayQueuedSound();
        Assert.Equal(SoundCue.None, c.State._pendingSoundCue);
    }

    [Fact]
    public void WorkAreaNavigatorCoversVerticalLShapedAlignmentAndSuppressionAndClampRecovery()
    {
        // Vertical L-shape: Top monitor wide [0, -1080, 1920, 1040], Bottom monitor narrow [0, 0, 1000, 1040]
        var areas = new[]
        {
            new Rectangle(0, -1080, 1920, 1040),
            new Rectangle(0, 0, 1000, 1040)
        };
        var carSize = new Size(96, 96);

        // Car in right wing of top monitor (x=1600, y=-500), target in bottom monitor (x=400, y=500) -> needs horizontal prep before vertical crossing
        var wp1 = WorkAreaNavigator.GetSteeringWaypoint(new PointF(1600, -500), new PointF(400, 500), carSize, areas, out var inter1);
        Assert.True(inter1);
        Assert.True(wp1.Y < 0);

        // Once aligned horizontally (x=400, y=-200), still passing down through vertical bridge
        var wp2 = WorkAreaNavigator.GetSteeringWaypoint(new PointF(400, -200), new PointF(400, 500), carSize, areas, out _);
        Assert.Equal(400f, wp2.X, 1);

        // Going UP from bottom monitor to right wing of top monitor
        var wpUp = WorkAreaNavigator.GetSteeringWaypoint(new PointF(400, 200), new PointF(1600, -500), carSize, areas, out var interUp);
        Assert.True(interUp);
        Assert.True(wpUp.Y < 0);

        // Vertical edge suppression when crossing downward and upward
        var supDown = WorkAreaNavigator.GetEdgeSuppression(new PointF(400, -160), new PointF(400, 500), carSize, areas);
        Assert.True(supDown.Bottom);
        var supUp = WorkAreaNavigator.GetEdgeSuppression(new PointF(400, 20), new PointF(400, -500), carSize, areas);
        Assert.True(supUp.Top);

        // Clamping a position outside all monitors in dead zone pulls back cleanly
        var clamped = WorkAreaNavigator.ClampPosition(new PointF(1500, 400), new PointF(400, 500), carSize, areas, out var hitX, out var hitY);
        Assert.True(hitX != 0 || hitY != 0);
        Assert.True(WorkAreaNavigator.GetInnerBounds(areas[0], carSize).Contains(clamped) ||
                    WorkAreaNavigator.GetInnerBounds(areas[1], carSize).Contains(clamped));

        // Leftward L-shape prep & exit alignment + left edge suppression
        var leftAreas = new[]
        {
            new Rectangle(-1280, 0, 1280, 680),
            new Rectangle(0, 0, 1920, 1040)
        };
        var wpLeftPrep = WorkAreaNavigator.GetSteeringWaypoint(new PointF(100, 900), new PointF(-600, 300), carSize, leftAreas, out var interLeftPrep);
        Assert.True(interLeftPrep);
        Assert.True(wpLeftPrep.X >= 16f);
        var wpLeftExit = WorkAreaNavigator.GetSteeringWaypoint(new PointF(40, 300), new PointF(-600, 300), carSize, leftAreas, out _);
        Assert.True(wpLeftExit.X < 0f);
        var supLeft = WorkAreaNavigator.GetEdgeSuppression(new PointF(20, 300), new PointF(-600, 300), carSize, leftAreas);
        Assert.True(supLeft.Left);
    }

    private sealed class FixedTestClock : ISimulationClock
    {
        public TimeSpan Elapsed { get; set; }
        public DateTime LocalNow { get; set; } = new(2026, 12, 17, 12, 0, 0);
    }
}

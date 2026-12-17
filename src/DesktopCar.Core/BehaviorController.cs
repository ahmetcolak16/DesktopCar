using static DesktopCar.Core.SimulationTime;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using static DesktopCar.Core.SimulationTuning;
using static DesktopCar.Core.SimulationMath;
namespace DesktopCar.Core
{
    internal sealed class BehaviorController
    {
        private readonly SimulationContext c;
        private SimulationState s => c.State;
        internal BehaviorController(SimulationContext context) { c = context; }
        internal void PickNewTarget(bool biasAwayFromCurrent)
        {
            var area = c.GetWorkArea(Point.Round(c.Motion.GetCarCenterOnScreen()));
            var minX = area.Left + RoamPadding;
            var minY = area.Top + RoamPadding;
            var maxX = area.Right - c.Options.CarSize.Width - RoamPadding;
            var maxY = area.Bottom - c.Options.CarSize.Height - RoamPadding;

            if (maxX <= minX || maxY <= minY)
            {
                s._target = s._position;
                return;
            }

            PointF candidate;
            var attempts = 0;

            do
            {
                candidate = new PointF(
                    c.Random.Next(minX, maxX),
                    c.Random.Next(minY, maxY));
                attempts++;
            }
            while (biasAwayFromCurrent && attempts < 12 && Distance(candidate, s._position) < 180);

            s._target = candidate;
        }

        internal void ApplyBehaviorMode(BehaviorMode mode)
        {
            s._behaviorMode = mode;

            RequestMoodChange(GetBaseMoodPreference(), "base preference updated");

            c.Coordinator.RefreshFreeBehaviorDeadline();
        }

        internal void ApplyPersonalityProfile(PersonalityProfile profile)
        {
            s._personalityProfile = profile;
            var tuning = GetActivePersonalityTuning();
            s._nextInteractionStateAllowedAt = c.Now.AddSeconds(c.Motion.RandomBetween(
                GetCurrentAttentionTimeoutSeconds() * 0.85,
                GetCurrentAttentionTimeoutSeconds() * 1.15));
            s._nextObserveAllowedAt = c.Now.AddSeconds(ObserveCooldownSeconds * tuning.ObservationCooldownMultiplier);
            c.Presentation.TraceCursorBehavior(string.Format(CultureInfo.InvariantCulture, "personality profile={0}", s._personalityProfile));

        }

        internal void AdvanceBehaviorState()
        {
            var now = c.Now;
            var interactionActive = c.Coordinator.Interaction != InteractionState.Passive;

            if (c.Coordinator.State == PetState.SeekingCharge)
            {
                if (Distance(s._position, s._chargeTarget) <= ChargeArrivalDistance)
                {
                    c.Coordinator.BeginCharging();
                }

                return;
            }

            if (c.Coordinator.State == PetState.Charging)
            {
                return;
            }

            if (c.Coordinator.HasActionTarget)
            {
                var distanceToManualTarget = Distance(s._target, s._position);
                if (distanceToManualTarget < ManualGotoArrivalDistance || IsDue(now, s._stateEndsAt))
                {
                    c.Coordinator.ClearActionTarget();
                    c.Coordinator.BeginIdle(reason: distanceToManualTarget < ManualGotoArrivalDistance ? "target reached" : "target timeout");
                }

                return;
            }

            if (interactionActive)
            {
                if (c.Coordinator.State == PetState.ObservingCursor || c.Coordinator.State == PetState.Bored || c.Coordinator.State == PetState.Idle)
                {
                    c.Coordinator.BeginRoaming(false, "interaction movement");
                }

                return;
            }

            if (c.Coordinator.State == PetState.Bored)
            {
                if (c.Actions.CurrentAction == null)
                {
                    c.Coordinator.BeginIdle(reason: "bored sequence complete");
                }

                return;
            }

            if (c.Coordinator.State == PetState.ObservingCursor)
            {
                var cursorDistance = Distance(c.Motion.GetCarCenterOnScreen(), c.Input.CursorPosition);
                if (cursorDistance > GetCurrentCursorAttentionRadius() || IsDue(now, s._stateEndsAt))
                {
                    c.Coordinator.ExitObservingCursor("exit observing");
                }

                return;
            }

            if (c.Coordinator.State == PetState.Roaming || c.Coordinator.State == PetState.Reacting)
            {
                var dx = s._target.X - s._position.X;
                var dy = s._target.Y - s._position.Y;
                var distance = Math.Sqrt((dx * dx) + (dy * dy));

                if (distance < 14 || IsDue(now, s._stateEndsAt))
                {
                    c.Coordinator.BeginIdle(reason: distance < 14 ? "target reached" : "state timeout");
                }

                return;
            }

            if (IsBefore(now, s._stateEndsAt))
            {
                return;
            }

            if (c.Coordinator.State == PetState.Idle && !s._idleUsesThinkingPause)
            {
                c.Coordinator.BeginIdle(true, "thinking pause");
                return;
            }

            c.Coordinator.BeginRoaming(false, "idle complete");
        }

        internal void TryEnterBored(TimeSpan now)
        {
            if (!c.Coordinator.CanRunAutonomous) return;
            if (c.Coordinator.Interaction != InteractionState.Passive ||
                c.Actions.CurrentAction != null ||
                c.Coordinator.HasActionTarget ||
                c.Coordinator.State == PetState.ObservingCursor ||
                c.Coordinator.State == PetState.Bored)
            {
                return;
            }

            if (IsBefore(now, s._nextBoredAllowedAt) || Elapsed(now, s._lastMeaningfulInteractionAt).TotalSeconds < GetCurrentBoredomTimeoutSeconds())
            {
                return;
            }

            if (c.Random.NextDouble() > BoredActionChance)
            {
                s._nextBoredAllowedAt = now.AddSeconds(AttentionSeekCooldownSeconds * 0.6);
                return;
            }

            c.Presentation.TraceCursorBehavior("enter bored");
            c.Coordinator.StartBoredBehavior(now);
        }





        internal void MarkMeaningfulInteraction()
        {
            s._lastMeaningfulInteractionAt = c.Now;
            s._nextBoredAllowedAt = s._lastMeaningfulInteractionAt.AddSeconds(AttentionSeekCooldownSeconds);
        }

        internal void RequestInteractionReward(string reason)
        {
            s._interactionRewardRequested = true;
            s._interactionRewardReason = reason;
        }

        internal EmotionCategory GetPrimaryBubbleCategoryForInteractionState(InteractionState state)
        {
            switch (state)
            {
                case InteractionState.SeekAttention:
                    return EmotionCategory.Attention;
                case InteractionState.SoftDisengage:
                    var thinking = c.Random.NextDouble() < 0.55;
                    if (s._currentMood == PetMood.Calm) return EmotionCategory.Neutral;
                    return thinking ? EmotionCategory.ConfusedThinking : EmotionCategory.Annoyed;
                case InteractionState.Sulking:
                    return EmotionCategory.Annoyed;
                case InteractionState.ReEngage:
                    return c.Random.NextDouble() < 0.65 ? EmotionCategory.Attention : EmotionCategory.ConfusedThinking;
                case InteractionState.Rewarded:
                    return c.Random.NextDouble() < 0.62 ? EmotionCategory.Happy : EmotionCategory.Love;
                default:
                    return EmotionCategory.Neutral;
            }
        }

        internal double GetRandomizedInteractionDuration(double baseSeconds)
        {
            return baseSeconds * c.Motion.RandomBetween(InteractionDurationJitterMin, InteractionDurationJitterMax);
        }

        internal void InitializeInteractionFeel(double baseOrbitRadius)
        {
            s._interactionSpeedBias = c.Motion.RandomBetween(0.94, 1.08);
            s._interactionTurnBias = c.Motion.RandomBetween(0.96, 1.08);
            s._interactionOrbitRadiusBias = c.Motion.RandomBetween(-baseOrbitRadius * 0.14, baseOrbitRadius * 0.14);
            s._interactionWobblePhase = (float)c.Motion.RandomBetween(0.0, Math.PI * 2.0);
            s._interactionHesitationStartsAt = null;
            s._interactionPauseEndsAt = null;
        }

        internal bool IsInteractionHesitating(TimeSpan now)
        {
            return s._interactionHesitationStartsAt != null &&
                IsDue(now, s._interactionHesitationStartsAt) &&
                IsBefore(now, s._interactionPauseEndsAt);
        }

        internal double GetInteractionOrbitWobble(TimeSpan now)
        {
            return Math.Sin(Elapsed(now, s._lastInteractionStateChangeAt).TotalSeconds * InteractionOrbitWobbleSpeed + s._interactionWobblePhase) *
                InteractionOrbitWobbleAmplitude;
        }

        internal double GetInteractionSpeedPulse(TimeSpan now)
        {
            return 1.0 + (Math.Sin(Elapsed(now, s._lastInteractionStateChangeAt).TotalSeconds * 2.2 + s._interactionWobblePhase) * InteractionSpeedFluctuation);
        }

        internal double GetInteractionTurnPulse(TimeSpan now)
        {
            return 1.0 + (Math.Cos(Elapsed(now, s._lastInteractionStateChangeAt).TotalSeconds * 1.7 + s._interactionWobblePhase) * InteractionTurnFluctuation);
        }

        internal void ScheduleInteractionHesitation(TimeSpan now, double startDelayMin, double startDelayMax)
        {
            s._interactionHesitationStartsAt = now.AddSeconds(c.Motion.RandomBetween(startDelayMin, startDelayMax));
            s._interactionPauseEndsAt = s._interactionHesitationStartsAt.AddSeconds(c.Motion.RandomBetween(InteractionHesitationMinSeconds, InteractionHesitationMaxSeconds));
        }

        internal bool ShouldSkipReEngage()
        {
            var skipChance = GetActivePersonalityTuning().ReEngageSkipChance;
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    skipChance += 0.08;
                    break;
                case PetMood.Skittish:
                    skipChance += 0.12;
                    break;
                default:
                    skipChance -= 0.06;
                    break;
            }

            return c.Random.NextDouble() < Math.Max(0.06, Math.Min(0.42, skipChance));
        }

        internal double GetCurrentAttentionTimeoutSeconds()
        {
            var tuning = GetActivePersonalityTuning();
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return AttentionTimeoutSeconds * 1.22 * tuning.AttentionTimeoutMultiplier;
                case PetMood.Skittish:
                    return AttentionTimeoutSeconds * 1.08 * tuning.AttentionTimeoutMultiplier;
                default:
                    return AttentionTimeoutSeconds * 0.82 * tuning.AttentionTimeoutMultiplier;
            }
        }

        private static readonly PersonalityTuning AloofTuning = new()
        {
            AttentionTimeoutMultiplier = 2.15,
            SeekDurationMultiplier = 0.62,
            DisengageDurationMultiplier = 0.78,
            SulkDurationMultiplier = 1.34,
            ReEngageDurationMultiplier = 0.58,
            RewardDurationMultiplier = 0.82,
            OrbitRadiusMultiplier = 1.42,
            CursorComfortRadiusMultiplier = 1.46,
            CursorAttentionRadiusMultiplier = 0.62,
            CursorCloseObserveRadiusMultiplier = 1.24,
            CursorTriggerCooldownMultiplier = 1.15,
            ObservationCooldownMultiplier = 1.0,
            BoredomTimeoutMultiplier = 1.75,
            SeekSpeedMultiplier = 0.74,
            ReEngageSkipChance = 0.58,
            LookBackChance = 0.32,
            HesitationChance = 0.30,
            RewardIntensity = 0.75,
            SulkTurnAwayWeight = 0.70,
            SulkFreezeWeight = 0.22,
            SulkSideStepWeight = 0.10
        };

        private static readonly PersonalityTuning PlayfulTuning = new()
        {
            AttentionTimeoutMultiplier = 1.02,
            SeekDurationMultiplier = 1.0,
            DisengageDurationMultiplier = 1.0,
            SulkDurationMultiplier = 0.82,
            ReEngageDurationMultiplier = 1.05,
            RewardDurationMultiplier = 1.08,
            OrbitRadiusMultiplier = 0.98,
            CursorComfortRadiusMultiplier = 1.0,
            CursorAttentionRadiusMultiplier = 1.02,
            CursorCloseObserveRadiusMultiplier = 0.95,
            CursorTriggerCooldownMultiplier = 0.96,
            ObservationCooldownMultiplier = 0.9,
            BoredomTimeoutMultiplier = 1.0,
            SeekSpeedMultiplier = 1.1,
            ReEngageSkipChance = 0.16,
            LookBackChance = 0.54,
            HesitationChance = 0.42,
            RewardIntensity = 1.22,
            SulkTurnAwayWeight = 0.46,
            SulkFreezeWeight = 0.28,
            SulkSideStepWeight = 0.26
        };

        private static readonly PersonalityTuning ClingyTuning = new()
        {
            AttentionTimeoutMultiplier = 0.66,
            SeekDurationMultiplier = 1.25,
            DisengageDurationMultiplier = 1.12,
            SulkDurationMultiplier = 0.66,
            ReEngageDurationMultiplier = 1.18,
            RewardDurationMultiplier = 1.05,
            OrbitRadiusMultiplier = 0.72,
            CursorComfortRadiusMultiplier = 0.76,
            CursorAttentionRadiusMultiplier = 1.18,
            CursorCloseObserveRadiusMultiplier = 0.82,
            CursorTriggerCooldownMultiplier = 0.92,
            ObservationCooldownMultiplier = 0.66,
            BoredomTimeoutMultiplier = 0.78,
            SeekSpeedMultiplier = 1.12,
            ReEngageSkipChance = 0.10,
            LookBackChance = 0.62,
            HesitationChance = 0.30,
            RewardIntensity = 1.14,
            SulkTurnAwayWeight = 0.36,
            SulkFreezeWeight = 0.34,
            SulkSideStepWeight = 0.30
        };

        private static readonly PersonalityTuning CuriousTuning = new()
        {
            AttentionTimeoutMultiplier = 1.28,
            SeekDurationMultiplier = 0.96,
            DisengageDurationMultiplier = 0.96,
            SulkDurationMultiplier = 1.0,
            ReEngageDurationMultiplier = 0.82,
            RewardDurationMultiplier = 0.98,
            OrbitRadiusMultiplier = 1.28,
            CursorComfortRadiusMultiplier = 1.42,
            CursorAttentionRadiusMultiplier = 1.08,
            CursorCloseObserveRadiusMultiplier = 1.22,
            CursorTriggerCooldownMultiplier = 1.0,
            ObservationCooldownMultiplier = 0.70,
            BoredomTimeoutMultiplier = 1.28,
            SeekSpeedMultiplier = 0.86,
            ReEngageSkipChance = 0.34,
            LookBackChance = 0.66,
            HesitationChance = 0.56,
            RewardIntensity = 0.96,
            SulkTurnAwayWeight = 0.58,
            SulkFreezeWeight = 0.30,
            SulkSideStepWeight = 0.12
        };

        private static readonly PersonalityTuning BalancedTuning = new()
        {
            AttentionTimeoutMultiplier = 1.72,
            SeekDurationMultiplier = 0.74,
            DisengageDurationMultiplier = 0.88,
            SulkDurationMultiplier = 1.12,
            ReEngageDurationMultiplier = 0.72,
            RewardDurationMultiplier = 0.88,
            OrbitRadiusMultiplier = 1.24,
            CursorComfortRadiusMultiplier = 1.30,
            CursorAttentionRadiusMultiplier = 0.78,
            CursorCloseObserveRadiusMultiplier = 1.18,
            CursorTriggerCooldownMultiplier = 1.08,
            ObservationCooldownMultiplier = 0.92,
            BoredomTimeoutMultiplier = 1.55,
            SeekSpeedMultiplier = 0.82,
            ReEngageSkipChance = 0.44,
            LookBackChance = 0.40,
            HesitationChance = 0.46,
            RewardIntensity = 0.84,
            SulkTurnAwayWeight = 0.62,
            SulkFreezeWeight = 0.26,
            SulkSideStepWeight = 0.14
        };

        internal PersonalityTuning GetActivePersonalityTuning()
        {
            return s._personalityProfile switch
            {
                PersonalityProfile.Aloof => AloofTuning,
                PersonalityProfile.Playful => PlayfulTuning,
                PersonalityProfile.Clingy => ClingyTuning,
                PersonalityProfile.Curious => CuriousTuning,
                _ => BalancedTuning
            };
        }

        internal SulkReactionKind ChooseSulkReaction()
        {
            var tuning = GetActivePersonalityTuning();
            var roll = c.Random.NextDouble();
            SulkReactionKind selected;
            if (roll < tuning.SulkTurnAwayWeight)
            {
                selected = SulkReactionKind.TurnAway;
            }
            else if (roll < tuning.SulkTurnAwayWeight + tuning.SulkFreezeWeight)
            {
                selected = SulkReactionKind.FreezeThenMove;
            }
            else
            {
                selected = SulkReactionKind.SideStep;
            }

            if (selected == s._lastSulkReaction)
            {
                selected = selected == SulkReactionKind.TurnAway
                    ? SulkReactionKind.FreezeThenMove
                    : SulkReactionKind.TurnAway;
            }

            s._lastSulkReaction = selected;
            return selected;
        }

        internal RewardVariantKind ChooseRewardVariant()
        {
            var roll = c.Random.NextDouble();
            RewardVariantKind selected;
            if (roll < 0.36)
            {
                selected = RewardVariantKind.TightCircle;
            }
            else if (roll < 0.72)
            {
                selected = RewardVariantKind.QuickArcReturn;
            }
            else
            {
                selected = RewardVariantKind.BurstStop;
            }

            if (s._currentMood == PetMood.Calm && selected == RewardVariantKind.TightCircle)
            {
                selected = RewardVariantKind.BurstStop;
            }
            else if (s._currentMood == PetMood.Skittish && selected == RewardVariantKind.TightCircle)
            {
                selected = RewardVariantKind.QuickArcReturn;
            }

            if (selected == s._lastRewardVariant)
            {
                selected = selected == RewardVariantKind.TightCircle
                    ? RewardVariantKind.QuickArcReturn
                    : RewardVariantKind.TightCircle;
            }

            s._lastRewardVariant = selected;
            return selected;
        }

        internal void UpdateInteractionState(TimeSpan now)
        {
            ResetInteractionIntent();

            if (c.Coordinator.BlocksInteraction)
            {
                if (c.Coordinator.Interaction != InteractionState.Passive)
                {
                    c.Coordinator.EnterPassiveInteraction(now, "priority override");
                }

                s._interactionRewardRequested = false;
                s._interactionRewardReason = null;
                return;
            }

            if (s._interactionRewardRequested)
            {
                c.Coordinator.EnterRewarded(now, string.IsNullOrEmpty(s._interactionRewardReason) ? "interaction" : s._interactionRewardReason);
                s._interactionRewardRequested = false;
                s._interactionRewardReason = null;
                return;
            }

            switch (c.Coordinator.Interaction)
            {
                case InteractionState.Passive:
                    if (IsDue(now, s._nextInteractionStateAllowedAt) &&
                        Elapsed(now, s._lastMeaningfulInteractionAt).TotalSeconds >= GetCurrentAttentionTimeoutSeconds())
                    {
                        c.Coordinator.EnterSeekAttention(now, "attention timeout");
                    }
                    break;

                case InteractionState.SeekAttention:
                    UpdateSeekAttentionIntent(now);
                    if (IsDue(now, s._interactionStateEndsAt))
                    {
                        c.Coordinator.EnterSoftDisengage(now, "seek expired");
                    }
                    break;

                case InteractionState.SoftDisengage:
                    UpdateSoftDisengageIntent(now);
                    if (IsDue(now, s._interactionStateEndsAt))
                    {
                        c.Coordinator.EnterSulking(now, "disengage expired");
                    }
                    break;

                case InteractionState.Sulking:
                    UpdateSulkingIntent(now);
                    if (IsDue(now, s._interactionStateEndsAt))
                    {
                        if (ShouldSkipReEngage())
                        {
                            c.Coordinator.EnterPassiveInteraction(now, "sulk cooled off");
                        }
                        else
                        {
                            c.Coordinator.EnterReEngage(now, "sulk expired");
                        }
                    }
                    break;

                case InteractionState.ReEngage:
                    UpdateReEngageIntent(now);
                    if (IsDue(now, s._interactionStateEndsAt))
                    {
                        c.Coordinator.EnterSeekAttention(now, "re-engage retry");
                    }
                    break;

                case InteractionState.Rewarded:
                    UpdateRewardedIntent(now);
                    if (IsDue(now, s._interactionStateEndsAt))
                    {
                        c.Coordinator.EnterPassiveInteraction(now, "reward complete");
                    }
                    break;
            }
        }

        internal void ResetInteractionIntent()
        {
            s._interactionHasTargetOverride = false;
            s._interactionSpeedMultiplier = 1.0;
            s._interactionTurnMultiplier = 1.0;
            s._interactionTarget = s._position;
        }

        internal void SetInteractionIntent(PointF target, double speedMultiplier, double turnMultiplier)
        {
            s._interactionHasTargetOverride = true;
            s._interactionTarget = c.Motion.ClampTargetToWorkArea(target);
            s._interactionSpeedMultiplier = speedMultiplier;
            s._interactionTurnMultiplier = turnMultiplier;
        }

        // Interaction states only steer the existing movement core by choosing
        // a target plus a small speed/turn profile override.

        internal void EnsureInteractionRoaming()
        {
            if (c.Coordinator.State == PetState.Roaming || c.Coordinator.State == PetState.Reacting)
            {
                return;
            }

            c.Coordinator.BeginRoaming(false);
        }

        internal PointF GetTargetFromScreenPoint(PointF screenPoint)
        {
            return c.Motion.ClampTargetToWorkArea(new PointF(
                screenPoint.X - (c.Options.CarSize.Width / 2f),
                screenPoint.Y - (c.Options.CarSize.Height / 2f)));
        }

        internal PointF GetInteractionOrbitScreenPoint(Point screenCursor, double radius)
        {
            var orbitX = screenCursor.X + (Math.Cos(s._interactionOrbitAngle) * radius);
            var orbitY = screenCursor.Y + (Math.Sin(s._interactionOrbitAngle) * radius);
            return new PointF((float)orbitX, (float)orbitY);
        }

        internal void BeginInteractionOrbit(double radius)
        {
            var center = c.Motion.GetCarCenterOnScreen();
            var cursor = c.Input.CursorPosition;
            s._interactionOrbitAngle = (float)Math.Atan2(center.Y - cursor.Y, center.X - cursor.X);
            s._interactionOrbitDirection = c.Random.NextDouble() < 0.5 ? -1f : 1f;
            if (Distance(center, cursor) < radius * 0.65)
            {
                s._interactionOrbitAngle += (float)Math.PI;
            }
        }

        internal PointF GetSulkingAnchorTarget()
        {
            if (!s._interactionHasSulkAnchor)
            {
                var screen = c.GetWorkArea(Point.Round(c.Motion.GetCarCenterOnScreen()));
                var inset = RoamPadding + 14f;
                var anchors = new[]
                {
                    new PointF(screen.Left + inset, screen.Top + inset),
                    new PointF(screen.Right - inset, screen.Top + inset),
                    new PointF(screen.Left + inset, screen.Bottom - inset),
                    new PointF(screen.Right - inset, screen.Bottom - inset)
                };

                var cursor = c.Input.CursorPosition;
                var bestIndex = 0;
                var bestDistance = double.MinValue;
                for (var i = 0; i < anchors.Length; i++)
                {
                    var distance = Distance(anchors[i], cursor);
                    if (distance > bestDistance)
                    {
                        bestDistance = distance;
                        bestIndex = i;
                    }
                }

                s._interactionSulkAnchor = anchors[bestIndex];
                s._interactionHasSulkAnchor = true;
            }

            return GetTargetFromScreenPoint(s._interactionSulkAnchor);
        }

        internal void UpdateSeekAttentionIntent(TimeSpan now)
        {
            EnsureInteractionRoaming();

            var tuning = GetActivePersonalityTuning();
            var cursor = c.Input.CursorPosition;
            var center = c.Motion.GetCarCenterOnScreen();
            var cursorDistance = Distance(center, cursor);
            var orbitRadius = (SeekOrbitRadius * tuning.OrbitRadiusMultiplier) + s._interactionOrbitRadiusBias + GetInteractionOrbitWobble(now);
            var speedMultiplier = 0.92;
            var turnMultiplier = 1.08;

            switch (s._currentMood)
            {
                case PetMood.Calm:
                    orbitRadius += 12.0;
                    speedMultiplier = 0.82;
                    turnMultiplier = 1.0;
                    break;
                case PetMood.Skittish:
                    orbitRadius += 18.0;
                    speedMultiplier = 0.86;
                    turnMultiplier = 1.02;
                    break;
                default:
                    orbitRadius -= 8.0;
                    speedMultiplier = 0.98;
                    turnMultiplier = 1.14;
                    break;
            }

            speedMultiplier *= tuning.SeekSpeedMultiplier * s._interactionSpeedBias * GetInteractionSpeedPulse(now);
            turnMultiplier *= s._interactionTurnBias * GetInteractionTurnPulse(now);

            if (IsInteractionHesitating(now))
            {
                var lookTarget = c.Motion.GetTowardCursorTarget((float)Math.Max(22.0, orbitRadius * 0.35));
                SetInteractionIntent(lookTarget, 0.22, turnMultiplier + 0.08);
                return;
            }

            var orbitStep = 0.06f * s._interactionOrbitDirection;
            s._interactionOrbitAngle += orbitStep;

            var comfortRadius = SeekCursorComfortRadius * tuning.CursorComfortRadiusMultiplier;
            if (cursorDistance < comfortRadius)
            {
                orbitRadius += (comfortRadius - cursorDistance) * 0.75;
            }

            var orbitScreen = GetInteractionOrbitScreenPoint(cursor, orbitRadius);
            SetInteractionIntent(GetTargetFromScreenPoint(orbitScreen), speedMultiplier, turnMultiplier);
        }

        internal void UpdateSoftDisengageIntent(TimeSpan now)
        {
            EnsureInteractionRoaming();

            var tuning = GetActivePersonalityTuning();
            var center = c.Motion.GetCarCenterOnScreen();
            var cursor = c.Input.CursorPosition;
            var awayTarget = c.Motion.GetAwayTargetFromCursor((float)SoftDisengageDistance);
            var speedMultiplier = 0.58;
            var turnMultiplier = 0.9;

            switch (s._currentMood)
            {
                case PetMood.Calm:
                    speedMultiplier = 0.48;
                    turnMultiplier = 0.84;
                    break;
                case PetMood.Skittish:
                    speedMultiplier = 0.66;
                    turnMultiplier = 0.94;
                    break;
            }

            speedMultiplier *= tuning.SeekSpeedMultiplier * s._interactionSpeedBias * GetInteractionSpeedPulse(now);
            turnMultiplier *= s._interactionTurnBias;

            if (s._interactionLookBackEndsAt != null && IsBefore(now, s._interactionLookBackEndsAt))
            {
                var towardTarget = c.Motion.GetTowardCursorTarget(28);
                var lookBackTarget = Lerp(awayTarget, towardTarget, 0.42f);
                SetInteractionIntent(lookBackTarget, speedMultiplier * 0.86, turnMultiplier + 0.1);
                return;
            }

            if (s._interactionNextLookBackAt != null && IsDue(now, s._interactionNextLookBackAt))
            {
                s._interactionLookBackEndsAt = now.AddSeconds(0.52);
                s._interactionNextLookBackAt = null;
            }

            var dx = center.X - cursor.X;
            var dy = center.Y - cursor.Y;
            var length = Math.Sqrt((dx * dx) + (dy * dy));
            if (length > 0.001)
            {
                var lateralX = -dy / length;
                var lateralY = dx / length;
                var driftedScreen = new PointF(
                    (float)(center.X + ((dx / length) * SoftDisengageDistance) + (lateralX * 22.0)),
                    (float)(center.Y + ((dy / length) * SoftDisengageDistance) + (lateralY * 12.0)));
                awayTarget = GetTargetFromScreenPoint(driftedScreen);
            }

            SetInteractionIntent(awayTarget, speedMultiplier, turnMultiplier);
        }

        internal void UpdateSulkingIntent(TimeSpan now)
        {
            EnsureInteractionRoaming();

            var tuning = GetActivePersonalityTuning();
            var sulkTarget = GetSulkingAnchorTarget();
            var cursor = c.Input.CursorPosition;
            var center = c.Motion.GetCarCenterOnScreen();
            var sulkDistance = Distance(s._position, sulkTarget);
            var cursorDistance = Distance(center, cursor);

            if (sulkDistance > SulkAnchorArrivalDistance)
            {
                SetInteractionIntent(sulkTarget, 0.46 * tuning.SeekSpeedMultiplier * s._interactionSpeedBias, 0.82 * s._interactionTurnBias);
                return;
            }

            var cursorHeading = (float)(Math.Atan2(cursor.Y - center.Y, cursor.X - center.X) * 180.0 / Math.PI);
            var grumpyHeading = cursorHeading + (center.X < cursor.X ? (float)SulkWatchOffsetDegrees : (float)-SulkWatchOffsetDegrees);
            var grumpyRadians = grumpyHeading * Math.PI / 180.0;
            var grumpyScreen = new PointF(
                (float)(center.X + (Math.Cos(grumpyRadians) * 18.0)),
                (float)(center.Y + (Math.Sin(grumpyRadians) * 18.0)));

            if (cursorDistance < SulkCursorPushRadius * tuning.CursorComfortRadiusMultiplier)
            {
                if (s._interactionSulkReaction == SulkReactionKind.None)
                {
                    s._interactionSulkReaction = ChooseSulkReaction();
                    s._interactionPauseEndsAt = now.AddSeconds(c.Motion.RandomBetween(0.45, 0.9));
                    c.Presentation.TraceCursorBehavior(string.Format(CultureInfo.InvariantCulture, "sulk reaction={0}", s._interactionSulkReaction));
                }

                if (s._interactionSulkReaction == SulkReactionKind.TurnAway)
                {
                    SetInteractionIntent(GetTargetFromScreenPoint(grumpyScreen), 0.08, 0.96);
                }
                else if (s._interactionSulkReaction == SulkReactionKind.FreezeThenMove)
                {
                    if (IsBefore(now, s._interactionPauseEndsAt))
                    {
                        SetInteractionIntent(GetTargetFromScreenPoint(grumpyScreen), 0.06, 0.94);
                    }
                    else
                    {
                        var pushTarget = c.Motion.GetAwayTargetFromCursor(52);
                        SetInteractionIntent(pushTarget, 0.26, 0.84);
                    }
                }
                else
                {
                    var awayDx = center.X - cursor.X;
                    var awayDy = center.Y - cursor.Y;
                    var awayLength = Math.Sqrt((awayDx * awayDx) + (awayDy * awayDy));
                    if (awayLength < 0.001)
                    {
                        awayLength = 1.0;
                    }

                    var lateralX = (float)(-awayDy / awayLength);
                    var lateralY = (float)(awayDx / awayLength);
                    var sidestepScreen = new PointF(
                        (float)(center.X + (lateralX * 42.0 * s._interactionOrbitDirection)),
                        (float)(center.Y + (lateralY * 42.0 * s._interactionOrbitDirection)));
                    SetInteractionIntent(GetTargetFromScreenPoint(sidestepScreen), 0.22, 0.88);
                }

                return;
            }

            s._interactionSulkReaction = SulkReactionKind.None;
            SetInteractionIntent(GetTargetFromScreenPoint(grumpyScreen), 0.1, 0.86);
        }

        internal void UpdateReEngageIntent(TimeSpan now)
        {
            EnsureInteractionRoaming();

            var tuning = GetActivePersonalityTuning();
            var orbitRadius = ReEngageStandOffDistance * tuning.OrbitRadiusMultiplier;
            var speedMultiplier = 0.74;
            var turnMultiplier = 1.0;

            switch (s._currentMood)
            {
                case PetMood.Calm:
                    orbitRadius += 10.0;
                    speedMultiplier = 0.66;
                    turnMultiplier = 0.94;
                    break;
                case PetMood.Skittish:
                    orbitRadius += 18.0;
                    speedMultiplier = 0.62;
                    turnMultiplier = 0.9;
                    break;
            }

            orbitRadius += (s._interactionOrbitRadiusBias * 0.75) + (GetInteractionOrbitWobble(now) * 0.6);
            speedMultiplier *= tuning.SeekSpeedMultiplier * s._interactionSpeedBias * GetInteractionSpeedPulse(now);
            turnMultiplier *= s._interactionTurnBias;

            if (IsInteractionHesitating(now))
            {
                var watchTarget = c.Motion.GetTowardCursorTarget((float)(orbitRadius * 0.55));
                SetInteractionIntent(watchTarget, 0.18, turnMultiplier + 0.06);
                return;
            }

            s._interactionOrbitAngle += 0.045f * s._interactionOrbitDirection;
            var orbitScreen = GetInteractionOrbitScreenPoint(c.Input.CursorPosition, orbitRadius);
            SetInteractionIntent(GetTargetFromScreenPoint(orbitScreen), speedMultiplier, turnMultiplier);
        }

        internal void UpdateRewardedIntent(TimeSpan now)
        {
            EnsureInteractionRoaming();

            var tuning = GetActivePersonalityTuning();
            var rewardRadius = (RewardOrbitRadius * tuning.OrbitRadiusMultiplier) + (s._interactionOrbitRadiusBias * 0.55);
            var speedMultiplier = 1.22;
            var turnMultiplier = 1.18;

            switch (s._currentMood)
            {
                case PetMood.Calm:
                    rewardRadius += 10.0;
                    speedMultiplier = 1.08;
                    break;
                case PetMood.Skittish:
                    rewardRadius += 14.0;
                    speedMultiplier = 1.14;
                    turnMultiplier = 1.1;
                    break;
                default:
                    rewardRadius -= 6.0;
                    speedMultiplier = 1.28;
                    turnMultiplier = 1.24;
                    break;
            }

            speedMultiplier *= tuning.RewardIntensity * s._interactionSpeedBias * GetInteractionSpeedPulse(now);
            turnMultiplier *= s._interactionTurnBias * GetInteractionTurnPulse(now);

            switch (s._interactionRewardVariant)
            {
                case RewardVariantKind.QuickArcReturn:
                    rewardRadius += 18.0 + (Math.Sin(Elapsed(now, s._lastInteractionStateChangeAt).TotalSeconds * 4.2) * 10.0);
                    s._interactionOrbitAngle += 0.1f * s._interactionOrbitDirection;
                    break;
                case RewardVariantKind.BurstStop:
                    if (Elapsed(now, s._lastInteractionStateChangeAt).TotalSeconds < (RewardDurationSeconds * 0.45))
                    {
                        var burstTarget = c.Motion.GetTowardCursorTarget((float)Math.Max(20.0, rewardRadius * 0.45));
                        SetInteractionIntent(burstTarget, speedMultiplier * 1.08, turnMultiplier);
                        return;
                    }

                    var stopTarget = c.Motion.GetTowardCursorTarget((float)(rewardRadius + 12.0));
                    SetInteractionIntent(stopTarget, 0.2, turnMultiplier + 0.08);
                    return;
                default:
                    rewardRadius += GetInteractionOrbitWobble(now) * 0.35;
                    s._interactionOrbitAngle += 0.12f * s._interactionOrbitDirection;
                    break;
            }

            var orbitScreen = GetInteractionOrbitScreenPoint(c.Input.CursorPosition, rewardRadius);
            SetInteractionIntent(GetTargetFromScreenPoint(orbitScreen), speedMultiplier, turnMultiplier);
        }













        internal void UpdateDynamicMood(TimeSpan now)
        {
            var cursorDistance = Distance(c.Motion.GetCarCenterOnScreen(), c.Input.CursorPosition);
            if (c.Actions.CurrentAction is FleeCursorAction || cursorDistance <= GetFearTriggerDistance())
            {
                s._lastSkittishTriggerAt = now;
                RequestMoodChange(PetMood.Skittish, "fear trigger");
                return;
            }

            if (c.Coordinator.State == PetState.ObservingCursor || cursorDistance <= GetCuriosityTriggerDistance())
            {
                RequestMoodChange(PetMood.Curious, "cursor attention");
                return;
            }

            var calmThreshold = Math.Max(CalmReturnDelaySeconds, BoredomTimeoutSeconds * IdleInfluenceStrength);
            if (Elapsed(now, s._lastSkittishTriggerAt).TotalSeconds >= CalmReturnDelaySeconds &&
                Elapsed(now, s._lastMeaningfulInteractionAt).TotalSeconds >= calmThreshold)
            {
                RequestMoodChange(PetMood.Calm, "long idle");
                return;
            }

            var baseMood = GetBaseMoodPreference();
            if (Elapsed(now, s._lastMoodChangeAt).TotalSeconds >= (MoodSwitchCooldownSeconds * 1.4) &&
                Elapsed(now, s._lastMeaningfulInteractionAt).TotalSeconds >= (CalmReturnDelaySeconds * 0.75))
            {
                RequestMoodChange(baseMood, "base settle");
            }
        }

        internal void RequestMoodChange(PetMood targetMood, string reason)
        {
            if (s._currentMood == targetMood)
            {
                return;
            }

            var now = c.Now;
            if (Elapsed(now, s._lastMoodChangeAt).TotalSeconds < MoodSwitchCooldownSeconds)
            {
                if (IsDue(now, s._nextMoodCooldownLogAt))
                {
                    s._nextMoodCooldownLogAt = now.AddSeconds(1.5);
                    c.Presentation.TraceCursorBehavior("mood cooldown active");
                }
                return;
            }

            var previous = s._currentMood;
            s._currentMood = targetMood;
            s._lastMoodChangeAt = now;
            c.Presentation.TraceCursorBehavior(string.Format(CultureInfo.InvariantCulture, "mood change reason={0} {1}->{2}", reason, previous, s._currentMood));
        }

        internal PetMood GetBaseMoodPreference()
        {
            switch (s._behaviorMode)
            {
                case BehaviorMode.Calm:
                    return PetMood.Calm;
                case BehaviorMode.Shy:
                    return PetMood.Skittish;
                default:
                    return PetMood.Curious;
            }
        }











        internal void TryTriggerMouseReaction()
        {
            if (!c.Coordinator.CanReactAutomatically) return;
            if (c.Coordinator.State == PetState.Charging)
            {
                return;
            }

            var now = c.Now;
            if (IsBefore(now, s._nextMouseReactionAt))
            {
                return;
            }

            var cursor = c.Input.CursorPosition;
            var center = c.Motion.GetCarCenterOnScreen();
            var dx = cursor.X - center.X;
            var dy = cursor.Y - center.Y;
            var distance = Math.Sqrt((dx * dx) + (dy * dy));

            if (distance <= GetFearTriggerDistance())
            {
                if (!CanReactToCursorStrict(CursorTriggerSource.PanicReaction, distance, now))
                {
                    return;
                }

                RegisterCursorTrigger(CursorTriggerSource.PanicReaction, now);
                c.Coordinator.BeginPanic(c.Motion.GetAwayTargetFromCursor(180));
                return;
            }

            var reactionRadius = MouseReactionDistance * GetActivePersonalityTuning().CursorAttentionRadiusMultiplier;
            if (distance > reactionRadius)
            {
                UpdateCursorTriggerResetStrict(distance);
                return;
            }

            if (IsCursorTriggerBlockedByInteractionState())
            {
                return;
            }

            if (c.Random.NextDouble() < GetCurrentCuriosityChance() &&
                CanReactToCursorStrict(CursorTriggerSource.CuriousReaction, distance, now))
            {
                RegisterCursorTrigger(CursorTriggerSource.CuriousReaction, now);
                c.Coordinator.BeginCurious();
                return;
            }

            if (ShouldPreferPassiveMouseResponse() &&
                c.Random.NextDouble() < 0.72 &&
                CanReactToCursorStrict(CursorTriggerSource.PassiveReaction, distance, now))
            {
                RegisterCursorTrigger(CursorTriggerSource.PassiveReaction, now);
                c.Coordinator.BeginIdle(true);
                s._nextMouseReactionAt = c.Now.AddSeconds(c.Motion.RandomBetween(1.3, 2.4));
                return;
            }

            if (!CanReactToCursorStrict(CursorTriggerSource.PanicReaction, distance, now))
            {
                return;
            }

            RegisterCursorTrigger(CursorTriggerSource.PanicReaction, now);
            c.Coordinator.BeginPanic(c.Motion.GetAwayTargetFromCursor(180));
        }

        internal bool ShouldPreferPassiveMouseResponse()
        {
            return s._behaviorMode == BehaviorMode.Calm ||
                s._personalityProfile == PersonalityProfile.Aloof ||
                s._personalityProfile == PersonalityProfile.Balanced ||
                s._personalityProfile == PersonalityProfile.Curious;
        }

        internal bool IsCursorTriggerBlockedByInteractionState()
        {
            return c.Coordinator.Interaction == InteractionState.SeekAttention ||
                c.Coordinator.Interaction == InteractionState.SoftDisengage ||
                c.Coordinator.Interaction == InteractionState.ReEngage ||
                c.Coordinator.Interaction == InteractionState.Rewarded;
        }

        internal double GetGlobalCursorTriggerRadius()
        {
            var tuning = GetActivePersonalityTuning();
            return Math.Max(
                GetCurrentCursorAttentionRadius(),
                Math.Max(
                    MouseReactionDistance * tuning.CursorAttentionRadiusMultiplier,
                    GetFearTriggerDistance()));
        }

        internal void UpdateCursorTriggerResetStrict(double cursorDistance)
        {
            var resetRadius = GetGlobalCursorTriggerRadius() * CursorTriggerResetRadiusMultiplier;
            if (cursorDistance >= resetRadius)
            {
                s._cursorTriggerResetSatisfied = true;
            }
        }

        internal bool CanReactToCursorStrict(CursorTriggerSource source, double cursorDistance, TimeSpan now)
        {
            if (IsCursorTriggerBlockedByInteractionState())
            {
                if (IsDue(now, s._nextCursorBlockedLogAt))
                {
                    s._nextCursorBlockedLogAt = now.AddSeconds(1.0);
                    c.Presentation.TraceCursorBehavior(string.Format(
                        CultureInfo.InvariantCulture,
                        "cursor trigger blocked reason=state source={0} interaction={1}",
                        source,
                        c.Coordinator.Interaction));
                }
                return false;
            }

            UpdateCursorTriggerResetStrict(cursorDistance);
            if (!s._cursorTriggerResetSatisfied)
            {
                if (IsDue(now, s._nextCursorBlockedLogAt))
                {
                    s._nextCursorBlockedLogAt = now.AddSeconds(1.0);
                    c.Presentation.TraceCursorBehavior(string.Format(
                        CultureInfo.InvariantCulture,
                        "cursor trigger blocked reason=reset source={0} distance={1:0.0}",
                        source,
                        cursorDistance));
                }
                return false;
            }

            var cooldownSeconds = GetCurrentCursorTriggerCooldownSeconds();
            if (IsBefore(now, s._lastCursorTriggerAt.AddSeconds(cooldownSeconds)))
            {
                if (IsDue(now, s._nextCursorBlockedLogAt))
                {
                    s._nextCursorBlockedLogAt = now.AddSeconds(1.0);
                    c.Presentation.TraceCursorBehavior(string.Format(
                        CultureInfo.InvariantCulture,
                        "cursor trigger blocked reason=cooldown source={0} remaining={1:0.00}",
                        source,
                        Remaining(s._lastCursorTriggerAt.AddSeconds(cooldownSeconds), now).TotalSeconds));
                }
                return false;
            }

            c.Presentation.TraceCursorBehavior(string.Format(
                CultureInfo.InvariantCulture,
                "cursor trigger allowed source={0} distance={1:0.0} cooldown={2:0.00}",
                source,
                cursorDistance,
                cooldownSeconds));
            return true;
        }

        internal void RegisterCursorTrigger(CursorTriggerSource source, TimeSpan now)
        {
            s._lastCursorTriggerAt = now;
            s._cursorTriggerResetSatisfied = false;
        }

        internal double GetCurrentCuriosityChance()
        {
            var tuning = GetActivePersonalityTuning();
            var profileMultiplier = tuning.CursorAttentionRadiusMultiplier * tuning.SeekSpeedMultiplier;
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return 0.10 * profileMultiplier;
                case PetMood.Skittish:
                    return 0.07 * profileMultiplier;
                default:
                    return 0.28 * profileMultiplier;
            }
        }

        internal double GetCurrentCursorTriggerCooldownSeconds()
        {
            return CursorTriggerCooldownSeconds * GetActivePersonalityTuning().CursorTriggerCooldownMultiplier;
        }

        internal double GetRoamingDurationSeconds()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return c.Motion.RandomBetween(2.5, 5.0);
                case PetMood.Skittish:
                    return c.Motion.RandomBetween(1.8, 4.5);
                default:
                    return c.Motion.RandomBetween(2.5, 6.8);
            }
        }

        internal double GetIdleDurationSeconds()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return c.Motion.RandomBetween(2.4, 4.2);
                case PetMood.Skittish:
                    return c.Motion.RandomBetween(1.6, 3.4);
                default:
                    return c.Motion.RandomBetween(0.8, 2.0);
            }
        }

        internal double GetThinkingDurationSeconds()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return c.Motion.RandomBetween(0.45, 1.0);
                case PetMood.Skittish:
                    return c.Motion.RandomBetween(0.7, 1.35);
                default:
                    return c.Motion.RandomBetween(0.25, 0.7);
            }
        }

        internal double GetCurrentIdlePhaseDurationSeconds()
        {
            return s._idleUsesThinkingPause ? GetThinkingDurationSeconds() : GetIdleDurationSeconds();
        }

        internal double GetSpeedScale()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return 0.82;
                case PetMood.Skittish:
                    return 0.92;
                default:
                    return 1.08;
            }
        }

        internal double GetAccelerationScale()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return 0.9;
                case PetMood.Skittish:
                    return 0.88;
                default:
                    return 1.12;
            }
        }

        internal double GetIdleDecelerationScale()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return 0.8;
                case PetMood.Skittish:
                    return 0.92;
                default:
                    return 1.15;
            }
        }

        internal double GetTurnBlendScale()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return 0.85;
                case PetMood.Skittish:
                    return 0.9;
                default:
                    return 1.1;
            }
        }

        internal double GetCurrentCursorAttentionRadius()
        {
            var tuning = GetActivePersonalityTuning();
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return CursorAttentionRadius * (1.0 - (0.12 * IdleInfluenceStrength)) * tuning.CursorAttentionRadiusMultiplier;
                case PetMood.Skittish:
                    return CursorAttentionRadius * (1.0 - (0.08 * InteractionInfluenceStrength)) * tuning.CursorAttentionRadiusMultiplier;
                default:
                    return CursorAttentionRadius * (1.0 + (0.12 * InteractionInfluenceStrength)) * tuning.CursorAttentionRadiusMultiplier;
            }
        }

        internal double GetCurrentCloseObserveRadius()
        {
            var tuning = GetActivePersonalityTuning();
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return CursorCloseObserveRadius * 1.08 * tuning.CursorCloseObserveRadiusMultiplier;
                case PetMood.Skittish:
                    return CursorCloseObserveRadius * 0.9 * tuning.CursorCloseObserveRadiusMultiplier;
                default:
                    return CursorCloseObserveRadius * tuning.CursorCloseObserveRadiusMultiplier;
            }
        }

        internal double GetCurrentObserveTurnRate()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return ObserveHeadingTurnRate * 0.88;
                case PetMood.Skittish:
                    return ObserveHeadingTurnRate * 1.08;
                default:
                    return ObserveHeadingTurnRate * 1.12;
            }
        }

        internal double GetCurrentObserveDurationSeconds()
        {
            var tuning = GetActivePersonalityTuning();
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return ObserveMaxDurationSeconds * 0.9 * tuning.SeekDurationMultiplier;
                case PetMood.Skittish:
                    return ObserveMaxDurationSeconds * 0.72 * tuning.SeekDurationMultiplier;
                default:
                    return ObserveMaxDurationSeconds * 1.08 * tuning.SeekDurationMultiplier;
            }
        }

        internal double GetCurrentObserveApproachDistance()
        {
            var tuning = GetActivePersonalityTuning();
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return ObserveSmallApproachDistance * 0.7 / Math.Max(tuning.CursorComfortRadiusMultiplier, 0.1);
                case PetMood.Skittish:
                    return ObserveSmallApproachDistance * 0.45 / Math.Max(tuning.CursorComfortRadiusMultiplier, 0.1);
                default:
                    return ObserveSmallApproachDistance * 1.1 / Math.Max(tuning.CursorComfortRadiusMultiplier, 0.1);
            }
        }

        internal double GetCurrentBoredomTimeoutSeconds()
        {
            var tuning = GetActivePersonalityTuning();
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return BoredomTimeoutSeconds * 0.82 * tuning.BoredomTimeoutMultiplier;
                case PetMood.Skittish:
                    return BoredomTimeoutSeconds * 1.18 * tuning.BoredomTimeoutMultiplier;
                default:
                    return BoredomTimeoutSeconds * tuning.BoredomTimeoutMultiplier;
            }
        }

        internal double GetCurrentBoredMiniActionDurationSeconds()
        {
            var tuning = GetActivePersonalityTuning();
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return BoredMiniActionDurationSeconds * 0.9 * tuning.SeekDurationMultiplier;
                case PetMood.Skittish:
                    return BoredMiniActionDurationSeconds * 0.78 * tuning.SeekDurationMultiplier;
                default:
                    return BoredMiniActionDurationSeconds * 1.08 * tuning.SeekDurationMultiplier;
            }
        }

        internal double GetFearTriggerDistance()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return FearTriggerDistance * 0.9;
                case PetMood.Skittish:
                    return FearTriggerDistance * 1.22;
                default:
                    return FearTriggerDistance;
            }
        }

        internal double GetCurrentFleeThreatRadius()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return FleeThreatRadius * 0.92;
                case PetMood.Skittish:
                    return FleeThreatRadius * 1.14;
                default:
                    return FleeThreatRadius;
            }
        }

        internal double GetCurrentFleeRetriggerRadius()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return FleeRetriggerRadius * 0.9;
                case PetMood.Skittish:
                    return FleeRetriggerRadius * 1.12;
                default:
                    return FleeRetriggerRadius;
            }
        }

        internal double GetCuriosityTriggerDistance()
        {
            switch (s._currentMood)
            {
                case PetMood.Calm:
                    return CuriosityTriggerDistance * 0.9;
                case PetMood.Skittish:
                    return CuriosityTriggerDistance * 0.82;
                default:
                    return CuriosityTriggerDistance * 1.1;
            }
        }

    }
}


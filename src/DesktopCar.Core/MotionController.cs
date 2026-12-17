using static DesktopCar.Core.SimulationTime;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using static DesktopCar.Core.SimulationTuning;
using static DesktopCar.Core.SimulationMath;
namespace DesktopCar.Core
{
    internal sealed class MotionController
    {
        private readonly SimulationContext c;
        private SimulationState s => c.State;
        internal MotionController(SimulationContext context) { c = context; }
        internal void UpdateRoamingMotion()
        {
            var allowCrossMonitor = IsCrossMonitorTargetAllowed();
            var activeTarget = s._interactionHasTargetOverride ? s._interactionTarget : s._target;
            activeTarget = ClampTargetToWorkArea(activeTarget, allowCrossMonitor);
            if (s._interactionHasTargetOverride)
            {
                s._interactionTarget = activeTarget;
            }
            else
            {
                s._target = activeTarget;
            }

            var steeringTarget = GetSteeringTarget(activeTarget, allowCrossMonitor, out var isIntermediateWaypoint);
            var dx = steeringTarget.X - s._position.X;
            var dy = steeringTarget.Y - s._position.Y;
            var edgeSteering = GetEdgeSteeringVector(activeTarget, allowCrossMonitor);
            dx += edgeSteering.X * EdgeTargetBias;
            dy += edgeSteering.Y * EdgeTargetBias;
            var distance = Math.Sqrt((dx * dx) + (dy * dy));
            var finalDx = activeTarget.X - s._position.X;
            var finalDy = activeTarget.Y - s._position.Y;
            var distanceToFinalTarget = isIntermediateWaypoint
                ? Math.Max(distance, Math.Sqrt((finalDx * finalDx) + (finalDy * finalDy)))
                : distance;
            var interactionActive = c.Coordinator.Interaction != InteractionState.Passive;

            if (distance < 0.001)
            {
                UpdateIdleMotion();
                return;
            }

            var targetHeading = (float)(Math.Atan2(dy, dx) * 180.0 / Math.PI);
            var baseTargetHeading = targetHeading;
            var hesitationPause = IsHesitationPauseActive();
            if (hesitationPause)
            {
                targetHeading = s._heading;
            }
            else
            {
                targetHeading += GetCurrentHesitationSteeringOffset();
            }

            float stuntHeading;
            var stuntActive = TryApplyPlayfulStunt(edgeSteering, out stuntHeading);
            if (stuntActive)
            {
                targetHeading = stuntHeading;
            }
            var currentSpeed = Math.Sqrt((s._velocity.X * s._velocity.X) + (s._velocity.Y * s._velocity.Y));
            if (!stuntActive)
            {
                targetHeading += GetManualAvoidanceOffset(baseTargetHeading, currentSpeed);
                if (!interactionActive)
                {
                    targetHeading += GetCurrentPathWobbleOffset(edgeSteering, false);
                }
            }
            else
            {
                ClearManualAvoidance();
            }
            var headingDelta = ShortestAngleDelta(s._heading, targetHeading);
            var turnRate = GetCurrentTurnRate(currentSpeed) * s._interactionTurnMultiplier;
            s._heading = MoveAngleTowards(s._heading, targetHeading, turnRate);

            var desiredSpeed = GetDesiredRoamingSpeed(currentSpeed, distanceToFinalTarget, headingDelta, hesitationPause, stuntActive) * s._interactionSpeedMultiplier;

            var nextSpeed = currentSpeed + ((desiredSpeed - currentSpeed) * GetCurrentAcceleration());
            var headingRadians = s._heading * Math.PI / 180.0;
            s._velocity = new PointF(
                (float)(Math.Cos(headingRadians) * nextSpeed),
                (float)(Math.Sin(headingRadians) * nextSpeed));

            ApplyMotion();
        }

        internal void UpdateObservingCursorMotion(TimeSpan now)
        {
            var center = GetCarCenterOnScreen();
            var cursor = c.Input.CursorPosition;
            var dx = cursor.X - center.X;
            var dy = cursor.Y - center.Y;
            var cursorDistance = Math.Sqrt((dx * dx) + (dy * dy));
            if (cursorDistance < 0.001)
            {
                UpdateIdleMotion();
                return;
            }

            var watchHeading = (float)(Math.Atan2(dy, dx) * 180.0 / Math.PI);
            s._heading = MoveAngleTowards(s._heading, watchHeading, c.Behavior.GetCurrentObserveTurnRate());

            if (IsDue(now, s._nextObserveLogAt))
            {
                s._nextObserveLogAt = now.AddMilliseconds(650);
                c.Presentation.TraceCursorBehavior("observing cursor");
            }

            var desiredSpeed = 0.0;
            if (cursorDistance > c.Behavior.GetCurrentCloseObserveRadius())
            {
                var closeRadius = c.Behavior.GetCurrentCloseObserveRadius();
                var approachDistance = Math.Min(c.Behavior.GetCurrentObserveApproachDistance(), cursorDistance - closeRadius);
                desiredSpeed = Math.Min(1.05, approachDistance / Math.Max(c.Behavior.GetCurrentObserveApproachDistance(), 1.0));
            }

            var currentSpeed = Math.Sqrt((s._velocity.X * s._velocity.X) + (s._velocity.Y * s._velocity.Y));
            var nextSpeed = currentSpeed + ((desiredSpeed - currentSpeed) * (GetCurrentAcceleration() * 0.85));
            var headingRadians = s._heading * Math.PI / 180.0;
            s._velocity = new PointF(
                (float)(Math.Cos(headingRadians) * nextSpeed),
                (float)(Math.Sin(headingRadians) * nextSpeed));

            if (cursorDistance <= c.Behavior.GetCurrentCloseObserveRadius())
            {
                s._velocity = new PointF(s._velocity.X * 0.78f, s._velocity.Y * 0.78f);
            }

            ApplyMotion();
        }

        internal PointF GetBoredVisibleTarget()
        {
            float minX;
            float minY;
            float maxX;
            float maxY;
            GetMovementBounds(out minX, out minY, out maxX, out maxY);

            var screen = c.GetWorkArea(Point.Round(GetCarCenterOnScreen()));
            var visibleBiasX = screen.Left + (screen.Width * 0.5f);
            var visibleBiasY = screen.Top + (screen.Height * 0.58f);

            var target = new PointF(
                (float)RandomBetween(minX, maxX),
                (float)RandomBetween(minY, maxY));

            target = new PointF(
                (float)((target.X * (1.0 - BoredVisibleRegionBias)) + (visibleBiasX * BoredVisibleRegionBias) - (c.Options.CarSize.Width / 2f)),
                (float)((target.Y * (1.0 - (BoredVisibleRegionBias * 0.85))) + (visibleBiasY * (BoredVisibleRegionBias * 0.85)) - (c.Options.CarSize.Height / 2f)));

            return ClampTargetToWorkArea(target);
        }

        internal PointF GetBoredNudgeTarget()
        {
            var headingRadians = s._heading * Math.PI / 180.0;
            var target = new PointF(
                (float)(s._position.X + (Math.Cos(headingRadians) * RandomBetween(48.0, 90.0))),
                (float)(s._position.Y + (Math.Sin(headingRadians) * RandomBetween(48.0, 90.0))));
            return ClampTargetToWorkArea(target);
        }

        internal void UpdateIdleMotion()
        {
            UpdateIdleMicroMotion();

            s._velocity = new PointF(
                (float)((s._velocity.X * (1.0 - GetCurrentIdleDeceleration())) + s._idleNudge.X),
                (float)((s._velocity.Y * (1.0 - GetCurrentIdleDeceleration())) + s._idleNudge.Y));

            s._velocity = ClampVector(s._velocity, IdleMicroMoveMaxSpeed);

            if (Math.Abs(s._velocity.X) < 0.05f)
            {
                s._velocity.X = 0f;
            }

            if (Math.Abs(s._velocity.Y) < 0.05f)
            {
                s._velocity.Y = 0f;
            }

            ApplyMotion();
        }

        internal void UpdateChargingMotion(TimeSpan now)
        {
            s._velocity = new PointF(s._velocity.X * 0.72f, s._velocity.Y * 0.72f);

            var center = GetCarCenterOnScreen();
            var cursor = c.Input.CursorPosition;
            var dx = cursor.X - center.X;
            var dy = cursor.Y - center.Y;
            var cursorDistance = Math.Sqrt((dx * dx) + (dy * dy));
            if (cursorDistance <= c.Behavior.GetCurrentCursorAttentionRadius())
            {
                var watchHeading = (float)(Math.Atan2(dy, dx) * 180.0 / Math.PI);
                s._heading = MoveAngleTowards(s._heading, watchHeading, c.Behavior.GetCurrentObserveTurnRate() * 0.75);
            }

            ApplyMotion();
        }

        internal void ApplyMotion()
        {
            s._position = new PointF(s._position.X + s._velocity.X, s._position.Y + s._velocity.Y);
            KeepPositionInsideWorkArea();

            s._visualHeading = LerpAngle(s._visualHeading, s._heading + s._idleHeadingOffset, GetCurrentTurnBlend());
            s._windowPosition = Point.Round(s._position);

        }

        internal void UpdateVisualPolish(TimeSpan now)
        {
            var currentSpeed = (float)Math.Sqrt((s._velocity.X * s._velocity.X) + (s._velocity.Y * s._velocity.Y));
            var speedDelta = currentSpeed - s._lastObservedSpeed;
            var headingDelta = ShortestAngleDelta(s._lastObservedHeading, s._heading);
            var isVisuallyIdle = currentSpeed <= WakePulseIdleSpeedThreshold && c.Coordinator.State == PetState.Idle;

            if (s._wasVisuallyIdle && currentSpeed >= WakePulseTriggerSpeed)
            {
                s._wakePulseEndsAt = now.AddSeconds(WakePulseDurationSeconds);
                s._idlePulsePhase = 0.0;
            }

            UpdateIdleVisuals(now);
            UpdateBodyFeel(currentSpeed, speedDelta, headingDelta);

            s._lastObservedSpeed = currentSpeed;
            s._lastObservedHeading = s._heading;
            s._wasVisuallyIdle = isVisuallyIdle;
        }

        internal void UpdateIdleVisuals(TimeSpan now)
        {
            var idleVisualWeight = c.Coordinator.State == PetState.Idle ? 1f : 0f;
            var followWeight = IsFollowCursorActive() ? 0.55f : 0f;
            var wakePulseWeight = IsBefore(now, s._wakePulseEndsAt) ? 1f : 0f;

            var targetScale = 1f;
            if (wakePulseWeight > 0.01f)
            {
                // A short damped pulse sells "engine waking up" without constant breathing while moving.
                s._idlePulsePhase += IdlePulseSpeed * 0.016f;
                var normalizedTime = (float)Math.Max(0.0, Remaining(s._wakePulseEndsAt, now).TotalSeconds / WakePulseDurationSeconds);
                var envelope = normalizedTime * normalizedTime;
                var oscillation = (float)Math.Sin(s._idlePulsePhase * Math.PI * 2.4);
                var pulse = oscillation * envelope;
                if (pulse >= 0f)
                {
                    targetScale = 1f + ((IdleScalePulseMax - 1f) * pulse);
                }
                else
                {
                    targetScale = 1f + ((1f - IdleScalePulseMin) * pulse);
                }
            }
            else if (followWeight > 0.01f)
            {
                targetScale = 1.0f + (0.006f * followWeight);
            }

            s._visualScale = Lerp(s._visualScale, targetScale, 0.16f);

            var jitterStrength = idleVisualWeight > 0.01f
                ? MicroJitterStrength
                : (followWeight > 0.01f ? MicroJitterStrength * 0.45f : 0f);
            var jitterTime = s._idlePulsePhase * 0.33;
            var targetJitter = new PointF(
                (float)(Math.Sin(jitterTime * 1.7) * jitterStrength),
                (float)(Math.Cos((jitterTime * 1.15) + 0.8) * jitterStrength * 0.55));
            s._visualJitter = Lerp(s._visualJitter, targetJitter, 0.14f);
        }

        internal void UpdateBodyFeel(float currentSpeed, float speedDelta, float headingDelta)
        {
            var speedWeight = Math.Min(1f, currentSpeed / 6.0f);
            var fleeMultiplier = IsFleeCursorActive() ? 1.35f : 1f;
            var followMultiplier = IsFollowCursorActive() ? 1.12f : 1f;

            // A tiny front/back weight shift helps acceleration and braking feel less flat.
            var pitchPixels = Clamp(
                (float)(-speedDelta * AccelerationTiltStrength * fleeMultiplier),
                -VisualPitchClamp,
                VisualPitchClamp);
            var headingRadians = s._visualHeading * Math.PI / 180.0;
            var targetOffset = new PointF(
                (float)(-Math.Cos(headingRadians) * pitchPixels),
                (float)(-Math.Sin(headingRadians) * pitchPixels));
            s._visualDrawOffset = Lerp(s._visualDrawOffset, targetOffset, 0.18f);

            var turnTilt = Clamp(
                (float)(headingDelta * TurnTiltStrength * Math.Max(0.15f, speedWeight) * fleeMultiplier * followMultiplier),
                -VisualTiltClamp,
                VisualTiltClamp);
            if (c.Coordinator.State == PetState.Idle)
            {
                turnTilt *= 0.18f;
            }

            s._visualTiltDegrees = Lerp(s._visualTiltDegrees, turnTilt, IsFleeCursorActive() ? 0.28f : 0.18f);
        }

        internal double RandomBetween(double min, double max)
        {
            return min + (c.Random.NextDouble() * (max - min));
        }

        internal void UpdateIdleMicroMotion()
        {
            var now = c.Now;
            if (IsBefore(now, s._nextIdleNudgeAt))
            {
                s._idleNudge = new PointF(s._idleNudge.X * 0.82f, s._idleNudge.Y * 0.82f);
                s._idleHeadingOffset *= 0.92f;
                c.Presentation.TryQueueIdleSound(now);
                return;
            }

            s._nextIdleNudgeAt = now.AddSeconds(RandomBetween(0.18, 0.55));
            s._idleNudge = new PointF(
                (float)RandomBetween(-IdleMicroMoveAcceleration, IdleMicroMoveAcceleration),
                (float)RandomBetween(-IdleMicroMoveAcceleration, IdleMicroMoveAcceleration));
            s._idleHeadingOffset = (float)RandomBetween(-4.0, 4.0);

            if (c.Random.NextDouble() < 0.28)
            {
                s._idleNudge = new PointF(s._idleNudge.X * 1.6f, s._idleNudge.Y * 1.6f);
            }

            c.Presentation.TryQueueIdleSound(now);
        }

        internal void TryTriggerBurst()
        {
            if (!c.Coordinator.CanRunAutonomous) return;
            var now = c.Now;
            if (c.Coordinator.State != PetState.Roaming || c.Fuel.IsFuelLow())
            {
                return;
            }

            if (IsBefore(now, s._burstEndsAt) || IsBefore(now, s._nextBurstCheckAt))
            {
                return;
            }

            if (c.Random.NextDouble() < BurstTriggerChance)
            {
                s._burstSpeedMultiplier = RandomBetween(1.55, 1.9);
                s._burstEndsAt = now.AddSeconds(RandomBetween(0.35, 0.75));
                ScheduleNextBurstCheck(now, true);
                return;
            }

            ScheduleNextBurstCheck(now, false);
        }

        internal void StartBurst(double multiplier, double durationSeconds, bool manualTrigger)
        {
            s._burstSpeedMultiplier = multiplier;
            s._burstEndsAt = c.Now.AddSeconds(durationSeconds);

            if (manualTrigger)
            {
                ScheduleNextBurstCheck(c.Now, true);
            }
        }

        internal void TryTriggerBrake()
        {
            if (!c.Coordinator.CanRunAutonomous) return;
            var now = c.Now;
            if (c.Coordinator.State != PetState.Roaming)
            {
                return;
            }

            if (IsBefore(c.Now, s._burstEndsAt) || IsBefore(now, s._brakeEndsAt) || IsBefore(now, s._nextBrakeCheckAt))
            {
                return;
            }

            if (c.Random.NextDouble() < BrakeTriggerChance)
            {
                s._brakeSpeedMultiplier = RandomBetween(0.35, 0.5);
                s._brakeEndsAt = now.AddSeconds(RandomBetween(0.2, 0.6));
                ScheduleNextBrakeCheck(now, true);
                return;
            }

            ScheduleNextBrakeCheck(now, false);
        }

        internal void TryTriggerStunt()
        {
            if (!c.Coordinator.CanRunAutonomous) return;
            var now = c.Now;
            if (c.Coordinator.State != PetState.Roaming || c.Fuel.IsFuelLow())
            {
                return;
            }

            if (IsBefore(now, s._stuntEndsAt) ||
                IsBefore(now, s._nextStuntCheckAt) ||
                IsBefore(now, s._burstEndsAt) ||
                IsBefore(now, s._brakeEndsAt) ||
                IsBefore(c.Now, s._hesitationEndsAt))
            {
                return;
            }

            if (c.Random.NextDouble() < StuntTriggerChance)
            {
                StartPlayfulStunt(now, PlayfulStuntKind.Random);
                ScheduleNextStuntCheck(now, true);
                return;
            }

            ScheduleNextStuntCheck(now, false);
        }

        internal double GetCurrentMaxSpeed()
        {
            var speedModifier = GetBurstSpeedMultiplier() * GetBrakeSpeedMultiplier();
            if (c.Coordinator.State == PetState.Reacting && c.Coordinator.Reaction == ReactionKind.Panic)
            {
                return PanicSpeed * c.Behavior.GetSpeedScale();
            }

            if (c.Coordinator.State == PetState.Reacting && c.Coordinator.Reaction == ReactionKind.Curious)
            {
                return CuriousSpeed * c.Behavior.GetSpeedScale() * GetFuelSpeedModifier();
            }

            if (c.Coordinator.State == PetState.SeekingCharge)
            {
                return MaxSpeed * c.Behavior.GetSpeedScale() * Math.Max(0.82, GetFuelSpeedModifier()) * 0.92;
            }

            return MaxSpeed * c.Behavior.GetSpeedScale() * speedModifier * GetFuelSpeedModifier();
        }

        internal double GetFuelSpeedModifier()
        {
            if (s._fuel <= CriticalFuelThreshold)
            {
                return 0.76;
            }

            if (s._fuel <= LowFuelThreshold)
            {
                return 0.88;
            }

            return 1.0;
        }

        internal double GetCurrentAcceleration()
        {
            return Acceleration * c.Behavior.GetAccelerationScale();
        }

        internal double GetCurrentIdleDeceleration()
        {
            return IdleDeceleration * c.Behavior.GetIdleDecelerationScale();
        }

        internal double GetCurrentTurnBlend()
        {
            return TurnBlend * c.Behavior.GetTurnBlendScale();
        }

        internal double GetCurrentTurnRate(double currentSpeed)
        {
            var speedRatio = Math.Min(currentSpeed / Math.Max(GetCurrentMaxSpeed(), 0.001), 1.0);
            var rate = MaxTurnRateDegrees * (1.0 - (speedRatio * HighSpeedTurnPenalty));
            return Math.Max(1.6, rate);
        }

        internal double GetDesiredRoamingSpeed(double currentSpeed, double distanceToTarget, float headingDelta, bool hesitationPause, bool stuntActive)
        {
            if (hesitationPause)
            {
                return 0.0;
            }

            var desiredSpeed = GetCurrentMaxSpeed();
            if (stuntActive)
            {
                desiredSpeed *= s._stuntSpeedMultiplier;
            }

            var turnRatio = Math.Min(Math.Abs(headingDelta) / 180.0, 1.0);
            var turnSlowdown = 1.0 - (turnRatio * SharpTurnSlowdown);
            desiredSpeed *= Math.Max(0.22, turnSlowdown);

            var arrivalSpeedCap = GetArrivalSpeedCap(currentSpeed, distanceToTarget, desiredSpeed);
            return Math.Min(desiredSpeed, arrivalSpeedCap);
        }

        internal double GetArrivalSpeedCap(double currentSpeed, double distanceToTarget, double cruiseSpeed)
        {
            if (distanceToTarget <= 0.0 || cruiseSpeed <= 0.0)
            {
                return 0.0;
            }

            var brakingDistance = (currentSpeed * currentSpeed) / Math.Max(GetCurrentAcceleration() * 2.0, 0.001);
            brakingDistance = Math.Max(MinArrivalBrakeDistance, Math.Min(ArrivalSlowdownDistance, brakingDistance));

            var normalizedDistance = Math.Min(distanceToTarget / brakingDistance, 1.0);
            var arrivalFactor = Math.Pow(normalizedDistance, ArrivalBrakeExponent);
            return cruiseSpeed * arrivalFactor;
        }

        internal double GetBurstSpeedMultiplier()
        {
            if (c.Coordinator.State != PetState.Roaming &&
                c.Coordinator.State != PetState.PerformingAction &&
                c.Coordinator.State != PetState.GoToTarget)
            {
                return 1.0;
            }

            if (IsBefore(c.Now, s._burstEndsAt))
            {
                return s._burstSpeedMultiplier;
            }

            return 1.0;
        }

        internal float GetCurrentPathWobbleOffset(PointF edgeSteering, bool stuntActive)
        {
            if (c.Coordinator.HasActionTarget || stuntActive || (c.Coordinator.State == PetState.Reacting && c.Coordinator.Reaction == ReactionKind.Panic))
            {
                s._pathWobbleTargetOffset = 0f;
                s._pathWobbleOffset *= 0.82f;
                return s._pathWobbleOffset;
            }

            var edgePressure = Math.Abs(edgeSteering.X) + Math.Abs(edgeSteering.Y);
            if (edgePressure > 0.22f)
            {
                s._pathWobbleTargetOffset = 0f;
                s._pathWobbleOffset *= 0.88f;
                return s._pathWobbleOffset;
            }

            var now = c.Now;
            if (IsDue(now, s._nextPathWobbleShiftAt))
            {
                var amplitude = GetPathWobbleAmplitude();
                s._pathWobbleTargetOffset = (float)RandomBetween(-amplitude, amplitude);
                s._nextPathWobbleShiftAt = now.AddSeconds(RandomBetween(0.8, 1.9));
            }

            s._pathWobbleOffset = (float)((s._pathWobbleOffset * (1.0 - PathWobbleLerp)) + (s._pathWobbleTargetOffset * PathWobbleLerp));
            return s._pathWobbleOffset;
        }

        internal double GetPathWobbleAmplitude()
        {
            if (c.Coordinator.State == PetState.Reacting && c.Coordinator.Reaction == ReactionKind.Curious)
            {
                return 2.6;
            }

            if (c.Coordinator.State == PetState.Roaming)
            {
                return s._behaviorMode == BehaviorMode.Calm ? 2.2 : 3.8;
            }

            return 0.0;
        }

        internal double GetBrakeSpeedMultiplier()
        {
            if (c.Coordinator.State != PetState.Roaming)
            {
                return 1.0;
            }

            if (IsBefore(c.Now, s._brakeEndsAt))
            {
                return s._brakeSpeedMultiplier;
            }

            return 1.0;
        }

        internal float GetManualAvoidanceOffset(float baseTargetHeading, double currentSpeed)
        {
            if (!c.Coordinator.HasActionTarget)
            {
                ClearManualAvoidance();
                return 0f;
            }

            var targetDelta = Math.Abs(ShortestAngleDelta(s._heading, baseTargetHeading));
            if (currentSpeed < ManualAvoidanceMinSpeed || targetDelta > ManualAvoidanceMaxTargetDelta)
            {
                c.Presentation.TraceManualAvoidance(string.Format(
                    CultureInfo.InvariantCulture,
                    "skipping manual avoidance: speed={0:0.00} angleDelta={1:0.0}",
                    currentSpeed,
                    targetDelta));
                ClearManualAvoidance();
                return 0f;
            }

            Rectangle blockingRect;
            string blockingClassName;
            var obstacles = SnapshotObstacles();
            var forwardBlocked = TryGetManualBlockingWindowRect(baseTargetHeading, currentSpeed, true, out blockingRect, out blockingClassName, obstacles);
            var now = c.Now;

            if (!forwardBlocked)
            {
                if (IsDue(now, s._manualAvoidanceLockedUntil) || s._manualAvoidanceDirection == 0)
                {
                    s._manualAvoidanceDirection = 0;
                    return 0f;
                }

                c.Presentation.TraceManualAvoidance("releasing manual avoidance lock");
                return s._manualAvoidanceDirection * ManualAvoidanceReleaseDegrees;
            }

            if (s._manualAvoidanceDirection == 0 || IsDue(now, s._manualAvoidanceLockedUntil))
            {
                s._manualAvoidanceDirection = ChooseManualAvoidanceDirection(baseTargetHeading, currentSpeed, blockingRect, obstacles);
            }

            s._manualAvoidanceLockedUntil = now.AddSeconds(0.45);
            var offset = s._manualAvoidanceDirection * ManualAvoidanceSteerDegrees;
            c.Presentation.TraceManualAvoidance(string.Format(
                CultureInfo.InvariantCulture,
                "blocked by {0}, steering {1:+0.0;-0.0} deg toward {2}",
                string.IsNullOrEmpty(blockingClassName) ? "window" : blockingClassName,
                offset,
                s._manualAvoidanceDirection < 0 ? "left" : "right"));
            return offset;
        }

        private IReadOnlyList<Obstacle> SnapshotObstacles()
        {
            var raw = c.Obstacles.GetObstacles();
            return raw as IReadOnlyList<Obstacle> ?? new List<Obstacle>(raw);
        }

        internal bool TryGetManualBlockingWindowRect(float probeHeading, double currentSpeed, bool logDetection, out Rectangle blockingRect, out string blockingClassName, IReadOnlyList<Obstacle> cachedObstacles = null)
        {
            var center = GetCarCenterOnScreen();
            var headingRadians = probeHeading * Math.PI / 180.0;
            var forwardUnit = new PointF((float)Math.Cos(headingRadians), (float)Math.Sin(headingRadians));
            var probeDistance = ManualAvoidanceBaseProbeDistance + (float)Math.Min(ManualAvoidanceMaxProbeBonus, currentSpeed * ManualAvoidanceSpeedProbeFactor);
            var probeEnd = new PointF(
                center.X + (forwardUnit.X * probeDistance),
                center.Y + (forwardUnit.Y * probeDistance));

            var closestProjection = float.MaxValue;
            var closestRect = Rectangle.Empty;
            var closestClassName = string.Empty;
            foreach (var obstacle in cachedObstacles ?? c.Obstacles.GetObstacles())
            {
                var obstacleRect = obstacle.Bounds;
                var className = obstacle.ClassName;

                var inflatedRect = Rectangle.Inflate(
                    obstacleRect,
                    (int)Math.Ceiling(ManualAvoidancePathPadding),
                    (int)Math.Ceiling(ManualAvoidancePathPadding));
                var rectCenter = GetRectangleCenter(inflatedRect);
                var toRect = new PointF(rectCenter.X - center.X, rectCenter.Y - center.Y);
                var forwardProjection = (forwardUnit.X * toRect.X) + (forwardUnit.Y * toRect.Y);
                if (forwardProjection <= 0f ||
                    forwardProjection > probeDistance + Math.Max(inflatedRect.Width, inflatedRect.Height))
                {
                    continue;
                }

                if (!SegmentIntersectsRectangle(center, probeEnd, inflatedRect))
                {
                    continue;
                }

                if (forwardProjection < closestProjection)
                {
                    closestProjection = forwardProjection;
                    closestRect = inflatedRect;
                    closestClassName = className;
                }

                continue;
            }

            blockingRect = closestRect;
            blockingClassName = closestClassName;
            if (!blockingRect.IsEmpty && logDetection)
            {
                c.Presentation.TraceManualAvoidance(string.Format(
                    CultureInfo.InvariantCulture,
                    "detected obstacle {0} at [{1},{2},{3},{4}]",
                    string.IsNullOrEmpty(blockingClassName) ? "window" : blockingClassName,
                    blockingRect.Left,
                    blockingRect.Top,
                    blockingRect.Width,
                    blockingRect.Height));
            }

            return !blockingRect.IsEmpty;
        }

        internal int ChooseManualAvoidanceDirection(float baseTargetHeading, double currentSpeed, Rectangle blockingRect, IReadOnlyList<Obstacle> cachedObstacles = null)
        {
            var leftBlocked = IsManualHeadingBlocked(baseTargetHeading - ManualAvoidanceSteerDegrees, currentSpeed, cachedObstacles);
            var rightBlocked = IsManualHeadingBlocked(baseTargetHeading + ManualAvoidanceSteerDegrees, currentSpeed, cachedObstacles);
            if (!leftBlocked && rightBlocked)
            {
                return -1;
            }

            if (!rightBlocked && leftBlocked)
            {
                return 1;
            }

            var center = GetCarCenterOnScreen();
            var rectCenter = GetRectangleCenter(blockingRect);
            var headingRadians = baseTargetHeading * Math.PI / 180.0;
            var forwardUnit = new PointF((float)Math.Cos(headingRadians), (float)Math.Sin(headingRadians));
            var toRect = new PointF(rectCenter.X - center.X, rectCenter.Y - center.Y);
            var cross = (forwardUnit.X * toRect.Y) - (forwardUnit.Y * toRect.X);
            if (Math.Abs(cross) > 4f)
            {
                return cross < 0f ? 1 : -1;
            }

            var preferredDirection = Math.Sign(ShortestAngleDelta(s._heading, baseTargetHeading));
            if (preferredDirection != 0)
            {
                return preferredDirection;
            }

            return c.Random.NextDouble() < 0.5 ? -1 : 1;
        }

        internal bool IsManualHeadingBlocked(float probeHeading, double currentSpeed, IReadOnlyList<Obstacle> cachedObstacles = null)
        {
            Rectangle blockingRect;
            string blockingClassName;
            return TryGetManualBlockingWindowRect(probeHeading, currentSpeed, false, out blockingRect, out blockingClassName, cachedObstacles);
        }

        internal void TryStartHesitation()
        {
            ClearHesitation();

            if (c.Random.NextDouble() >= HesitationChance)
            {
                return;
            }

            var now = c.Now;
            if (c.Random.NextDouble() < 0.5)
            {
                s._hesitationEndsAt = now.AddSeconds(RandomBetween(0.2, 0.5));
                s._hesitationSteeringOffset = 0f;
                return;
            }

            s._hesitationEndsAt = now.AddSeconds(RandomBetween(0.3, 0.7));
            s._hesitationSteeringOffset = (float)RandomBetween(18.0, 42.0);
            if (c.Random.NextDouble() < 0.5)
            {
                s._hesitationSteeringOffset *= -1f;
            }
        }

        internal bool IsHesitationPauseActive()
        {
            return IsBefore(c.Now, s._hesitationEndsAt) && Math.Abs(s._hesitationSteeringOffset) < 0.001f;
        }

        internal float GetCurrentHesitationSteeringOffset()
        {
            if (IsDue(c.Now, s._hesitationEndsAt))
            {
                s._hesitationSteeringOffset = 0f;
                return 0f;
            }

            return s._hesitationSteeringOffset;
        }

        internal PointF GetCarCenterOnScreen()
        {
            return new PointF(
                s._windowPosition.X + (c.Options.CarSize.Width / 2f),
                s._windowPosition.Y + (c.Options.CarSize.Height / 2f));
        }

        internal PointF GetTowardCursorTarget(float distance)
        {
            var cursor = c.Input.CursorPosition;
            var center = GetCarCenterOnScreen();
            var dx = cursor.X - center.X;
            var dy = cursor.Y - center.Y;
            var length = Math.Sqrt((dx * dx) + (dy * dy));

            if (length < 0.001)
            {
                return center;
            }

            var target = new PointF(
                (float)(center.X + ((dx / length) * distance) - (c.Options.CarSize.Width / 2f)),
                (float)(center.Y + ((dy / length) * distance) - (c.Options.CarSize.Height / 2f)));

            return ClampTargetToWorkArea(target, allowCrossMonitor: true);
        }

        internal PointF GetAwayTargetFromCursor(float distance)
        {
            var cursor = c.Input.CursorPosition;
            var center = GetCarCenterOnScreen();
            var dx = center.X - cursor.X;
            var dy = center.Y - cursor.Y;
            var length = Math.Sqrt((dx * dx) + (dy * dy));

            if (length < 0.001)
            {
                var angle = RandomBetween(0.0, Math.PI * 2.0);
                dx = (float)Math.Cos(angle);
                dy = (float)Math.Sin(angle);
                length = 1.0;
            }

            var target = new PointF(
                (float)(center.X + ((dx / length) * distance) - (c.Options.CarSize.Width / 2f)),
                (float)(center.Y + ((dy / length) * distance) - (c.Options.CarSize.Height / 2f)));

            return ClampTargetToWorkArea(target, allowCrossMonitor: true);
        }

        internal PointF GetFollowCursorTarget()
        {
            var cursor = c.Input.CursorPosition;
            var center = GetCarCenterOnScreen();
            var dx = cursor.X - center.X;
            var dy = cursor.Y - center.Y;
            var length = Math.Sqrt((dx * dx) + (dy * dy));
            if (length < 0.001)
            {
                return ClampTargetToWorkArea(new PointF(cursor.X - (c.Options.CarSize.Width / 2f), cursor.Y - (c.Options.CarSize.Height / 2f)), allowCrossMonitor: true);
            }

            var now = c.Now.TotalSeconds;
            var followDistance = 56.0 + (Math.Sin(now * 1.3) * 8.0);
            var lateralOffset = Math.Sin(now * 1.8) * 12.0;
            var unitX = dx / length;
            var unitY = dy / length;
            var lateralX = -unitY;
            var lateralY = unitX;

            var target = new PointF(
                (float)(cursor.X - (unitX * followDistance) + (lateralX * lateralOffset) - (c.Options.CarSize.Width / 2f)),
                (float)(cursor.Y - (unitY * followDistance) + (lateralY * lateralOffset * 0.6) - (c.Options.CarSize.Height / 2f)));
            return ClampTargetToWorkArea(target, allowCrossMonitor: true);
        }

        internal bool IsCrossMonitorTargetAllowed()
        {
            if (c.Coordinator.State == PetState.SeekingCharge || c.Coordinator.State == PetState.Charging)
            {
                return false;
            }

            if (c.Coordinator.HasActionTarget && c.Actions.CurrentAction?.Origin == ActionOrigin.User)
            {
                return true;
            }

            return IsFollowCursorActive() || c.Actions.CurrentAction is GoToPointAction;
        }

        private PointF GetSteeringTarget(PointF activeTarget, bool allowCrossMonitor, out bool isIntermediateWaypoint)
        {
            isIntermediateWaypoint = false;
            if (!allowCrossMonitor || c.Screens == null)
            {
                return activeTarget;
            }

            var carCenter = Point.Round(GetCarCenterOnScreen());
            var targetCenter = new Point(
                (int)Math.Round(activeTarget.X + (c.Options.CarSize.Width / 2f)),
                (int)Math.Round(activeTarget.Y + (c.Options.CarSize.Height / 2f)));
            var areas = c.GetWorkAreasForNavigation(carCenter, targetCenter);
            if (areas.Count <= 1)
            {
                return activeTarget;
            }

            return WorkAreaNavigator.GetSteeringWaypoint(s._position, activeTarget, c.Options.CarSize, areas, out isIntermediateWaypoint);
        }

        internal PointF ClampTargetToWorkArea(PointF target, bool allowCrossMonitor = false)
        {
            if (!allowCrossMonitor || c.Screens == null)
            {
                float minX;
                float minY;
                float maxX;
                float maxY;
                GetMovementBounds(out minX, out minY, out maxX, out maxY);

                return new PointF(
                    Math.Min(Math.Max(target.X, minX), maxX),
                    Math.Min(Math.Max(target.Y, minY), maxY));
            }

            var carCenter = GetCarCenterOnScreen();
            var targetCenter = new Point(
                (int)Math.Round(target.X + (c.Options.CarSize.Width / 2f)),
                (int)Math.Round(target.Y + (c.Options.CarSize.Height / 2f)));
            var areas = c.GetWorkAreasForNavigation(Point.Round(carCenter), targetCenter);
            return WorkAreaNavigator.ClampTarget(target, carCenter, c.Options.CarSize, areas, allowCrossMonitor: true);
        }

        internal PointF GetEdgeSteeringVector()
            => GetEdgeSteeringVector(s._interactionHasTargetOverride ? s._interactionTarget : s._target, IsCrossMonitorTargetAllowed());

        private PointF GetEdgeSteeringVector(PointF activeTarget, bool allowCrossMonitor)
        {
            var carCenter = Point.Round(GetCarCenterOnScreen());
            Rectangle singleArea = default;
            var isSingleFastPath = !allowCrossMonitor && c.TryGetSingleMonitorWorkArea(carCenter, out singleArea);
            float minX;
            float minY;
            float maxX;
            float maxY;
            if (isSingleFastPath)
            {
                GetMovementBoundsForArea(singleArea, out minX, out minY, out maxX, out maxY);
            }
            else
            {
                GetMovementBounds(out minX, out minY, out maxX, out maxY);
            }

            var leftPush = GetEdgePush(s._position.X - minX);
            var rightPush = GetEdgePush(maxX - s._position.X);
            var topPush = GetEdgePush(s._position.Y - minY);
            var bottomPush = GetEdgePush(maxY - s._position.Y);

            if (!isSingleFastPath && c.Screens != null)
            {
                var targetCenter = allowCrossMonitor
                    ? new Point(
                        (int)Math.Round(activeTarget.X + (c.Options.CarSize.Width / 2f)),
                        (int)Math.Round(activeTarget.Y + (c.Options.CarSize.Height / 2f)))
                    : (Point?)null;
                var areas = c.GetWorkAreasForNavigation(carCenter, targetCenter);
                if (areas.Count > 1)
                {
                    var suppression = WorkAreaNavigator.GetEdgeSuppression(
                        s._position,
                        allowCrossMonitor ? activeTarget : s._position,
                        c.Options.CarSize,
                        areas);
                    if (suppression.Left) leftPush = 0f;
                    if (suppression.Right) rightPush = 0f;
                    if (suppression.Top) topPush = 0f;
                    if (suppression.Bottom) bottomPush = 0f;
                }
            }

            var steerX = leftPush - rightPush;
            var steerY = topPush - bottomPush;
            return new PointF(steerX, steerY);
        }

        internal void KeepPositionInsideWorkArea()
        {
            var preClampVelocity = s._velocity;
            var hitX = 0;
            var hitY = 0;
            var allowCrossMonitor = IsCrossMonitorTargetAllowed();
            var carCenter = Point.Round(GetCarCenterOnScreen());

            if (!allowCrossMonitor && c.TryGetSingleMonitorWorkArea(carCenter, out var singleArea))
            {
                GetMovementBoundsForArea(singleArea, out var minX, out var minY, out var maxX, out var maxY);

                if (s._position.X < minX)
                {
                    s._position.X = minX;
                    hitX = 1;
                }
                else if (s._position.X > maxX)
                {
                    s._position.X = maxX;
                    hitX = -1;
                }

                if (s._position.Y < minY)
                {
                    s._position.Y = minY;
                    hitY = 1;
                }
                else if (s._position.Y > maxY)
                {
                    s._position.Y = maxY;
                    hitY = -1;
                }
            }
            else
            {
                var activeTarget = s._interactionHasTargetOverride ? s._interactionTarget : s._target;
                var targetCenter = allowCrossMonitor
                    ? new Point(
                        (int)Math.Round(activeTarget.X + (c.Options.CarSize.Width / 2f)),
                        (int)Math.Round(activeTarget.Y + (c.Options.CarSize.Height / 2f)))
                    : (Point?)null;
                var areas = c.GetWorkAreasForNavigation(carCenter, targetCenter);
                var clamped = WorkAreaNavigator.ClampPosition(
                    s._position,
                    allowCrossMonitor ? activeTarget : s._position,
                    c.Options.CarSize,
                    areas,
                    out hitX,
                    out hitY);
                s._position = clamped;
            }

            if ((hitX > 0 && s._velocity.X < 0f) || (hitX < 0 && s._velocity.X > 0f))
            {
                s._velocity.X = 0f;
            }

            if ((hitY > 0 && s._velocity.Y < 0f) || (hitY < 0 && s._velocity.Y > 0f))
            {
                s._velocity.Y = 0f;
            }

            if ((hitX != 0 || hitY != 0) &&
                (c.Coordinator.State == PetState.Roaming ||
                 c.Coordinator.State == PetState.GoToTarget ||
                 c.Coordinator.State == PetState.PerformingAction ||
                 c.Coordinator.State == PetState.Reacting))
            {
                ApplyEdgeBounce(hitX, hitY, preClampVelocity);
            }
        }

        private void GetMovementBoundsForArea(Rectangle area, out float minX, out float minY, out float maxX, out float maxY)
        {
            minX = area.Left + EdgePadding;
            minY = area.Top + EdgePadding;
            maxX = area.Right - c.Options.CarSize.Width - EdgePadding;
            maxY = area.Bottom - c.Options.CarSize.Height - EdgePadding;

            if (maxX < minX)
            {
                maxX = minX;
            }

            if (maxY < minY)
            {
                maxY = minY;
            }
        }

        internal void GetMovementBounds(out float minX, out float minY, out float maxX, out float maxY)
        {
            var center = GetCarCenterOnScreen();
            var area = c.GetWorkArea(new Point((int)Math.Round(center.X), (int)Math.Round(center.Y)));

            minX = area.Left + EdgePadding;
            minY = area.Top + EdgePadding;
            maxX = area.Right - c.Options.CarSize.Width - EdgePadding;
            maxY = area.Bottom - c.Options.CarSize.Height - EdgePadding;

            if (maxX < minX)
            {
                maxX = minX;
            }

            if (maxY < minY)
            {
                maxY = minY;
            }
        }

        internal static float GetEdgePush(float distanceToEdge)
        {
            if (distanceToEdge >= EdgeAvoidanceDistance)
            {
                return 0f;
            }

            if (distanceToEdge <= 0f)
            {
                return 1f;
            }

            return 1f - (distanceToEdge / EdgeAvoidanceDistance);
        }

        internal void ScheduleNextBurstCheck(TimeSpan fromTime, bool afterBurst)
        {
            s._nextBurstCheckAt = fromTime.AddSeconds(afterBurst
                ? RandomBetween(3.8, 7.2)
                : RandomBetween(1.8, 4.5));
        }

        internal void ClearBurst()
        {
            s._burstSpeedMultiplier = 1.0;
            s._burstEndsAt = null;
        }

        internal void ScheduleNextBrakeCheck(TimeSpan fromTime, bool afterBrake)
        {
            s._nextBrakeCheckAt = fromTime.AddSeconds(afterBrake
                ? RandomBetween(4.4, 8.0)
                : RandomBetween(2.2, 5.0));
        }

        internal void ClearBrake()
        {
            s._brakeSpeedMultiplier = 1.0;
            s._brakeEndsAt = null;
        }

        internal void ScheduleNextStuntCheck(TimeSpan fromTime, bool afterStunt)
        {
            s._nextStuntCheckAt = fromTime.AddSeconds(afterStunt
                ? RandomBetween(6.5, 12.0)
                : RandomBetween(3.5, 8.0));
        }

        internal void StartPlayfulStunt(TimeSpan now, PlayfulStuntKind kind)
        {
            ClearStunt("restart");
            var variant = kind == PlayfulStuntKind.Random ? c.Random.Next(3) : (int)kind;
            s._stuntTurnDirection = c.Random.NextDouble() < 0.5 ? -1f : 1f;
            s._stuntHasLastOrbitAngle = false;
            s._stuntAccumulatedOrbitAngleRadians = 0.0;
            s._nextStuntLogAt = null;

            switch (variant)
            {
                case 0:
                    s._stuntLabel = "HalfCircle";
                    s._stuntTargetOrbitAngleRadians = Math.PI;
                    s._stuntRadius = RandomBetween(62.0, 78.0);
                    s._stuntSpeedMultiplier = RandomBetween(0.84, 0.92);
                    break;
                case 1:
                    s._stuntLabel = "FullCircle";
                    s._stuntTargetOrbitAngleRadians = Math.PI * 2.0;
                    s._stuntRadius = RandomBetween(54.0, 68.0);
                    s._stuntSpeedMultiplier = RandomBetween(0.78, 0.86);
                    break;
                default:
                    s._stuntLabel = "CircleTurn";
                    s._stuntTargetOrbitAngleRadians = RandomBetween(Math.PI * 1.2, Math.PI * 1.55);
                    s._stuntRadius = RandomBetween(58.0, 74.0);
                    s._stuntSpeedMultiplier = RandomBetween(0.80, 0.88);
                    break;
            }

            var center = GetCarCenterOnScreen();
            var headingRadians = s._heading * Math.PI / 180.0;
            var leftNormal = new PointF((float)-Math.Sin(headingRadians), (float)Math.Cos(headingRadians));
            var normal = s._stuntTurnDirection > 0f
                ? leftNormal
                : new PointF(-leftNormal.X, -leftNormal.Y);
            s._stuntCenter = new PointF(
                (float)(center.X + (normal.X * s._stuntRadius)),
                (float)(center.Y + (normal.Y * s._stuntRadius)));
            s._stuntLastOrbitAngleRadians = Math.Atan2(center.Y - s._stuntCenter.Y, center.X - s._stuntCenter.X);

            var estimatedSeconds = Math.Max(0.65, (s._stuntTargetOrbitAngleRadians * s._stuntRadius) / 140.0);
            s._stuntEndsAt = now.AddSeconds(estimatedSeconds + StuntOrbitProgressTimeoutSeconds);
            c.Presentation.TraceCircleAction(string.Format(
                CultureInfo.InvariantCulture,
                "action start {0} targetAngle={1:0.000} radius={2:0.0} direction={3}",
                s._stuntLabel,
                s._stuntTargetOrbitAngleRadians,
                s._stuntRadius,
                s._stuntTurnDirection > 0f ? "ccw" : "cw"));
        }

        internal void StartManualStunt(PlayfulStuntKind kind)
        {
            if (!c.Coordinator.PrepareManualStunt()) return;
            StartPlayfulStunt(c.Now, kind);
            ScheduleNextStuntCheck(c.Now, true);
        }

        internal bool TryApplyPlayfulStunt(PointF edgeSteering, out float stuntHeading)
        {
            stuntHeading = s._heading;

            if (s._stuntTargetOrbitAngleRadians <= 0.0)
            {
                return false;
            }

            if (IsDue(c.Now, s._stuntEndsAt))
            {
                ClearStunt("timeout");
                return false;
            }

            var edgePressure = Math.Abs(edgeSteering.X) + Math.Abs(edgeSteering.Y);
            if (edgePressure > 0.45f)
            {
                ClearStunt("edge pressure");
                return false;
            }

            var center = GetCarCenterOnScreen();
            var radiusVector = new PointF(center.X - s._stuntCenter.X, center.Y - s._stuntCenter.Y);
            var currentRadius = Math.Sqrt((radiusVector.X * radiusVector.X) + (radiusVector.Y * radiusVector.Y));
            if (currentRadius < 8.0)
            {
                ClearStunt("radius collapsed");
                return false;
            }

            var orbitAngle = Math.Atan2(radiusVector.Y, radiusVector.X);
            if (s._stuntHasLastOrbitAngle)
            {
                var orbitDelta = NormalizeRadians(orbitAngle - s._stuntLastOrbitAngleRadians);
                var signedProgress = orbitDelta * s._stuntTurnDirection;
                if (signedProgress > 0.0)
                {
                    s._stuntAccumulatedOrbitAngleRadians += signedProgress;
                }
            }
            else
            {
                s._stuntHasLastOrbitAngle = true;
            }

            s._stuntLastOrbitAngleRadians = orbitAngle;
            if (s._stuntAccumulatedOrbitAngleRadians >= s._stuntTargetOrbitAngleRadians - StuntOrbitCompletionToleranceRadians)
            {
                ClearStunt("target reached");
                return false;
            }

            var tangentAngle = orbitAngle + (s._stuntTurnDirection > 0f ? Math.PI / 2.0 : -Math.PI / 2.0);
            var toCenterUnit = new PointF(
                (float)((s._stuntCenter.X - center.X) / currentRadius),
                (float)((s._stuntCenter.Y - center.Y) / currentRadius));
            var tangentUnit = new PointF(
                (float)Math.Cos(tangentAngle),
                (float)Math.Sin(tangentAngle));
            var radiusError = currentRadius - s._stuntRadius;
            var correctionScale = Math.Max(-0.65, Math.Min(0.65, (radiusError / Math.Max(s._stuntRadius, 1.0)) * StuntOrbitRadiusCorrectionStrength));
            var desiredVector = new PointF(
                tangentUnit.X + (toCenterUnit.X * (float)correctionScale),
                tangentUnit.Y + (toCenterUnit.Y * (float)correctionScale));
            stuntHeading = (float)(Math.Atan2(desiredVector.Y, desiredVector.X) * 180.0 / Math.PI);

            if (IsDue(c.Now, s._nextStuntLogAt))
            {
                s._nextStuntLogAt = c.Now.AddMilliseconds(180);
                c.Presentation.TraceCircleAction(string.Format(
                    CultureInfo.InvariantCulture,
                    "targetAngle={0:0.000} accumulated={1:0.000} currentRadius={2:0.0}",
                    s._stuntTargetOrbitAngleRadians,
                    s._stuntAccumulatedOrbitAngleRadians,
                    currentRadius));
            }

            return true;
        }

        internal void ClearHesitation()
        {
            s._hesitationEndsAt = null;
            s._hesitationSteeringOffset = 0f;
        }

        internal void ClearManualAvoidance()
        {
            s._manualAvoidanceDirection = 0;
            s._manualAvoidanceLockedUntil = null;
        }

        internal void ResetPathWobble()
        {
            s._pathWobbleOffset = 0f;
            s._pathWobbleTargetOffset = 0f;
            s._nextPathWobbleShiftAt = c.Now.AddSeconds(RandomBetween(0.6, 1.4));
        }

        internal void ClearStunt(string reason = null)
        {
            if (s._stuntTargetOrbitAngleRadians > 0.0 && !string.IsNullOrEmpty(reason))
            {
                var center = GetCarCenterOnScreen();
                var currentRadius = Distance(center, s._stuntCenter);
                c.Presentation.TraceCircleAction(string.Format(
                    CultureInfo.InvariantCulture,
                    "completion reason={0} accumulated={1:0.000} radius={2:0.0}",
                    reason,
                    s._stuntAccumulatedOrbitAngleRadians,
                    currentRadius));
            }

            s._stuntEndsAt = null;
            s._stuntTurnDirection = 0f;
            s._stuntSpeedMultiplier = 1.0;
            s._stuntTargetOrbitAngleRadians = 0.0;
            s._stuntAccumulatedOrbitAngleRadians = 0.0;
            s._stuntLastOrbitAngleRadians = 0.0;
            s._stuntHasLastOrbitAngle = false;
            s._stuntRadius = 0.0;
            s._stuntLabel = null;
        }



        internal void EnsureActionTargetAhead()
        {
            if (Distance(s._target, s._position) > 120)
            {
                return;
            }

            var headingRadians = s._heading * Math.PI / 180.0;
            var projectedTarget = new PointF(
                (float)(s._position.X + (Math.Cos(headingRadians) * 220.0)),
                (float)(s._position.Y + (Math.Sin(headingRadians) * 220.0)));
            projectedTarget = ClampTargetToWorkArea(projectedTarget);

            if (Distance(projectedTarget, s._position) < 90)
            {
                c.Behavior.PickNewTarget(false);
                return;
            }

            s._target = projectedTarget;
        }

        internal double GetManualGotoTimeoutSeconds(PointF target)
        {
            var distance = Distance(target, s._position);
            var expectedTravelSeconds = distance / 220.0;
            return Math.Max(8.0, Math.Min(45.0, expectedTravelSeconds + 4.0));
        }

        internal void ApplyEdgeBounce(int hitX, int hitY, PointF impactVelocity)
        {
            if (c.Coordinator.HasActionTarget)
            {
                return;
            }

            ClearStunt();

            var impactSpeed = Math.Sqrt((impactVelocity.X * impactVelocity.X) + (impactVelocity.Y * impactVelocity.Y));
            if (impactSpeed < EdgeBounceMinSpeed)
            {
                return;
            }

            var normal = new PointF(hitX, hitY);
            var normalLength = Math.Sqrt((normal.X * normal.X) + (normal.Y * normal.Y));
            if (normalLength > 1.001)
            {
                normal = new PointF(
                    (float)(normal.X / normalLength),
                    (float)(normal.Y / normalLength));
            }

            var tangent = new PointF(-normal.Y, normal.X);
            var tangentBias = (float)RandomBetween(-0.45, 0.45);
            var bounceDistance = hitX != 0 && hitY != 0 ? EdgeCornerTargetDistance : EdgeBounceTargetDistance;
            var playfulTarget = new PointF(
                s._position.X + (normal.X * bounceDistance) + (tangent.X * bounceDistance * tangentBias),
                s._position.Y + (normal.Y * bounceDistance) + (tangent.Y * bounceDistance * tangentBias));
            s._target = ClampTargetToWorkArea(playfulTarget);

            var retention = hitX != 0 && hitY != 0 ? EdgeCornerVelocityRetention : EdgeBounceVelocityRetention;
            var reboundHeading = (float)(Math.Atan2(normal.Y, normal.X) * 180.0 / Math.PI);
            reboundHeading += (float)(tangentBias * EdgeBounceTurnNudge);
            s._heading = LerpAngle(s._heading, reboundHeading, 0.55);

            var reboundRadians = s._heading * Math.PI / 180.0;
            var reboundSpeed = (float)(impactSpeed * retention);
            s._velocity = new PointF(
                (float)(Math.Cos(reboundRadians) * reboundSpeed),
                (float)(Math.Sin(reboundRadians) * reboundSpeed));
        }

        internal bool IsFollowCursorActive()
        {
            return c.Actions.CurrentAction is FollowCursorAction;
        }

        internal bool IsFleeCursorActive()
        {
            return c.Actions.CurrentAction is FleeCursorAction;
        }
    }
}

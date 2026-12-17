using static DesktopCar.Core.SimulationTime;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using static DesktopCar.Core.SimulationTuning;
using static DesktopCar.Core.SimulationMath;
namespace DesktopCar.Core
{
    internal abstract class PetAction
    {
        protected PetAction(ActionOrigin origin = ActionOrigin.User) { Origin = origin; }
        internal ActionOrigin Origin { get; }
        public abstract string Name { get; }

        public abstract void Begin(ActionContext pet);

        public virtual void Update(ActionContext pet, TimeSpan now)
        {
        }

        public abstract bool IsComplete(ActionContext pet, TimeSpan now);

        public virtual void End(ActionContext pet)
        {
        }
    }

    internal sealed class GoToPointAction : PetAction
    {
        private readonly PointF _target;

        public GoToPointAction(PointF target)
        {
            _target = target;
        }

        public override string Name
        {
            get { return "GoToPoint"; }
        }

        public override void Begin(ActionContext pet)
        {
            pet.BeginGoToTargetAction(_target);
        }

        public override bool IsComplete(ActionContext pet, TimeSpan now)
        {
            return Distance(pet.Target, pet.Position) < ManualGotoArrivalDistance || IsDue(now, pet.StateEndsAt);
        }
    }

    internal abstract class BoredAction : PetAction
    {
        protected BoredAction() : base(ActionOrigin.Autonomous) { }
        protected static void BeginBored(ActionContext pet) => pet.BeginBored();

    }

    internal sealed class BoredGoVisibleAction : BoredAction
    {
        private readonly PointF _target;

        public BoredGoVisibleAction(PointF target)
        {
            _target = target;
        }

        public override string Name
        {
            get { return "BoredGoVisible"; }
        }

        public override void Begin(ActionContext pet)
        {
            pet.BeginBoredGoTo(_target);
        }

        public override bool IsComplete(ActionContext pet, TimeSpan now)
        {
            return Distance(pet.Target, pet.Position) < ManualGotoArrivalDistance || IsDue(now, pet.StateEndsAt);
        }
    }

    internal sealed class BoredLookAroundAction : BoredAction
    {
        private readonly float _headingOffset;
        private readonly double _durationSeconds;
        private TimeSpan? _endsAt;
        private float _targetHeading;

        public BoredLookAroundAction(float headingOffset, double durationSeconds)
        {
            _headingOffset = headingOffset;
            _durationSeconds = durationSeconds;
        }

        public override string Name
        {
            get { return "BoredLookAround"; }
        }

        public override void Begin(ActionContext pet)
        {
            BeginBored(pet);
            _targetHeading = pet.Heading + _headingOffset;
            _endsAt = pet.Now.AddSeconds(_durationSeconds);
            pet.Target = pet.Position;
            var velocity = pet.Velocity;
            pet.Velocity = new PointF(velocity.X * 0.55f, velocity.Y * 0.55f);
        }

        public override void Update(ActionContext pet, TimeSpan now)
        {
            pet.Heading = MoveAngleTowards(pet.Heading, _targetHeading, ObserveHeadingTurnRate * 0.75);
            var velocity = pet.Velocity;
            pet.Velocity = new PointF(velocity.X * 0.84f, velocity.Y * 0.84f);
        }

        public override bool IsComplete(ActionContext pet, TimeSpan now)
        {
            return IsDue(now, _endsAt);
        }
    }

    internal sealed class FollowCursorAction : PetAction
    {
        private PointF _smoothedTarget;
        private bool _hasSmoothedTarget;

        public override string Name
        {
            get { return "FollowCursor"; }
        }

        public override void Begin(ActionContext pet)
        {
            pet.TraceCursorBehavior("enter follow");
            pet.BeginGoToTargetAction(pet.GetFollowCursorTarget());
        }

        public override void Update(ActionContext pet, TimeSpan now)
        {
            var desiredTarget = pet.GetFollowCursorTarget();
            if (!_hasSmoothedTarget)
            {
                _smoothedTarget = desiredTarget;
                _hasSmoothedTarget = true;
            }
            else
            {
                _smoothedTarget = new PointF(
                    (float)((_smoothedTarget.X * 0.82) + (desiredTarget.X * 0.18)),
                    (float)((_smoothedTarget.Y * 0.82) + (desiredTarget.Y * 0.18)));
            }

            pet.FollowTarget(_smoothedTarget, now.AddSeconds(4.0));
        }

        public override bool IsComplete(ActionContext pet, TimeSpan now)
        {
            return false;
        }
    }

    internal sealed class FleeCursorAction : PetAction
    {
        private enum FleePhase
        {
            Escaping,
            WatchingFromSafety
        }

        private FleePhase _phase;
        private int _lastAnchorIndex = -1;
        private TimeSpan? _lastAnchorSelectedAt;
        private bool _watchingTurnRateLogged;

        public override string Name
        {
            get { return "FleeCursor"; }
        }

        public override void Begin(ActionContext pet)
        {
            pet.TraceCursorBehavior("enter flee");
            pet.MarkMeaningfulInteraction();
            StartEscaping(pet, pet.Now, "fleeing start");
        }

        public override void Update(ActionContext pet, TimeSpan now)
        {
            var cursorDistance = Distance(pet.GetCarCenterOnScreen(), pet.CursorPosition);
            if (_phase == FleePhase.WatchingFromSafety)
            {
                if (cursorDistance <= pet.GetCurrentFleeThreatRadius())
                {
                    pet.TraceCursorBehavior("threat re-detected");
                    StartEscaping(pet, now, "fleeing start");
                    return;
                }

                // Hold position and gently look at the cursor from safety.
                pet.WatchFromSafety(now.AddSeconds(3.0));
                pet.Target = pet.Position;
                var velocity = pet.Velocity;
                pet.Velocity = new PointF(velocity.X * 0.82f, velocity.Y * 0.82f);
                pet.IdleNudge = PointF.Empty;
                pet.IdleHeadingOffset = 0f;

                var center = pet.GetCarCenterOnScreen();
                var watchHeading = (float)(Math.Atan2(pet.CursorPosition.Y - center.Y, pet.CursorPosition.X - center.X) * 180.0 / Math.PI);
                pet.Heading = MoveAngleTowards(pet.Heading, watchHeading, FleeWatchTurnRateDegrees);
                if (!_watchingTurnRateLogged)
                {
                    pet.TraceCursorBehavior("watching turn rate applied");
                    _watchingTurnRateLogged = true;
                }
                return;
            }

            var distanceToTarget = Distance(pet.Target, pet.Position);
            if (distanceToTarget <= FleeAnchorArrivalDistance && cursorDistance >= FleeSafeWatchDistance)
            {
                _phase = FleePhase.WatchingFromSafety;
                pet.TraceCursorBehavior("entered watching");
                return;
            }

            if (cursorDistance <= pet.GetCurrentFleeRetriggerRadius() && IsDue(now, _lastAnchorSelectedAt.AddSeconds(0.35)))
            {
                pet.TraceCursorBehavior("threat re-detected");
                StartEscaping(pet, now, "fleeing start");
                return;
            }

            var centerOnScreen = pet.GetCarCenterOnScreen();
            var target = pet.Target;
            var movementVelocity = pet.Velocity;
            var desiredHeading = (float)(Math.Atan2((target.Y + (pet.CarSize.Height / 2f)) - centerOnScreen.Y, (target.X + (pet.CarSize.Width / 2f)) - centerOnScreen.X) * 180.0 / Math.PI);
            var currentSpeed = Math.Sqrt((movementVelocity.X * movementVelocity.X) + (movementVelocity.Y * movementVelocity.Y));
            var tunedTurnRate = pet.GetCurrentTurnRate(currentSpeed) * FleeSteeringResponsiveness;
            pet.Heading = MoveAngleTowards(pet.Heading, desiredHeading, tunedTurnRate);
        }

        public override bool IsComplete(ActionContext pet, TimeSpan now)
        {
            return false;
        }

        private void StartEscaping(ActionContext pet, TimeSpan now, string reason)
        {
            _phase = FleePhase.Escaping;
            _watchingTurnRateLogged = false;
            var anchorIndex = SelectSafeAnchorIndex(pet, now);
            _lastAnchorIndex = anchorIndex;
            _lastAnchorSelectedAt = now;
            var anchor = GetAnchorTarget(pet, anchorIndex);
            pet.TraceCursorBehavior(reason);
            pet.TraceCursorBehavior("panic flee triggered");
            pet.TraceCursorBehavior(string.Format(CultureInfo.InvariantCulture, "selected safe anchor {0} at ({1:0.0},{2:0.0})", anchorIndex, anchor.X, anchor.Y));
            pet.BeginGoToTargetAction(anchor);
            pet.StartBurst(FleeEscapeSpeedMultiplier, FleePanicBurstDurationSeconds, true);
            pet.TraceCursorBehavior("flee burst active");
            var centerOnScreen = pet.GetCarCenterOnScreen();
            var fleeHeading = (float)(Math.Atan2((anchor.Y + (pet.CarSize.Height / 2f)) - centerOnScreen.Y, (anchor.X + (pet.CarSize.Width / 2f)) - centerOnScreen.X) * 180.0 / Math.PI);
            pet.Heading = MoveAngleTowards(pet.Heading, fleeHeading, 18.0);
        }

        private int SelectSafeAnchorIndex(ActionContext pet, TimeSpan now)
        {
            var bestIndex = 0;
            var bestScore = double.MinValue;
            var cursor = pet.CursorPosition;
            var center = pet.GetCarCenterOnScreen();

            for (var i = 0; i < 8; i++)
            {
                var anchor = GetAnchorTarget(pet, i);
                var anchorCenter = new PointF(anchor.X + (pet.CarSize.Width / 2f), anchor.Y + (pet.CarSize.Height / 2f));
                var score = Distance(anchorCenter, cursor);
                score += Distance(anchor, pet.Position) * 0.22;
                score += Distance(anchorCenter, center) * 0.12;

                if (i == _lastAnchorIndex && IsBefore(now, _lastAnchorSelectedAt.AddSeconds(FleeAnchorReuseCooldownSeconds)))
                {
                    score -= 220.0;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private static PointF GetAnchorTarget(ActionContext pet, int index)
        {
            float minX;
            float minY;
            float maxX;
            float maxY;
            pet.GetMovementBounds(out minX, out minY, out maxX, out maxY);

            var midX = minX + ((maxX - minX) / 2f);
            var midY = minY + ((maxY - minY) / 2f);
            switch (index)
            {
                case 0: return new PointF(minX, minY);
                case 1: return new PointF(midX, minY);
                case 2: return new PointF(maxX, minY);
                case 3: return new PointF(minX, midY);
                case 4: return new PointF(maxX, midY);
                case 5: return new PointF(minX, maxY);
                case 6: return new PointF(midX, maxY);
                default: return new PointF(maxX, maxY);
            }
        }
    }

    internal sealed class HalfCircleAction : PetAction
    {
        public override string Name
        {
            get { return "HalfCircle"; }
        }

        public override void Begin(ActionContext pet)
        {
            pet.StartManualStunt(PlayfulStuntKind.HalfCircle);
        }

        public override bool IsComplete(ActionContext pet, TimeSpan now)
        {
            return pet.StuntTargetOrbitAngleRadians <= 0.0;
        }
    }

    internal sealed class FullCircleAction : PetAction
    {
        public override string Name
        {
            get { return "FullCircle"; }
        }

        public override void Begin(ActionContext pet)
        {
            pet.StartManualStunt(PlayfulStuntKind.FullCircle);
        }

        public override bool IsComplete(ActionContext pet, TimeSpan now)
        {
            return pet.StuntTargetOrbitAngleRadians <= 0.0;
        }
    }

    internal sealed class BoostAction : PetAction
    {
        private readonly double _multiplier;
        private readonly double _durationSeconds;

        public BoostAction(double multiplier, double durationSeconds)
        {
            _multiplier = multiplier;
            _durationSeconds = durationSeconds;
        }

        public override string Name
        {
            get { return "Boost"; }
        }

        public override void Begin(ActionContext pet)
        {
            pet.BeginPerformingActionState();
            pet.StartBurst(_multiplier, _durationSeconds, true);
        }

        public override bool IsComplete(ActionContext pet, TimeSpan now)
        {
            return IsDue(now, pet.BurstEndsAt);
        }
    }

    internal sealed class WaitAction : PetAction
    {
        private readonly double _durationSeconds;
        private TimeSpan? _endsAt;

        public WaitAction(double durationSeconds) : base(ActionOrigin.Autonomous)
        {
            _durationSeconds = durationSeconds;
        }

        public override string Name
        {
            get { return "Wait"; }
        }

        public override void Begin(ActionContext pet)
        {
            pet.BeginIdle();
            _endsAt = pet.Now.AddSeconds(_durationSeconds);
        }

        public override bool IsComplete(ActionContext pet, TimeSpan now)
        {
            return IsDue(now, _endsAt);
        }
    }

}

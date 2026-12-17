using System;
using System.Collections.Generic;
using System.Drawing;
using static DesktopCar.Core.SimulationTuning;
using static DesktopCar.Core.SimulationMath;
namespace DesktopCar.Core
{
    internal sealed class ActionContext
    {
        private readonly SimulationContext c;
        internal ActionContext(SimulationContext context, ActionOrigin origin) { c = context; Origin = origin; }
        internal ActionOrigin Origin { get; }
        internal TimeSpan Now => c.Now;
        internal Point CursorPosition => c.Input.CursorPosition;
        internal Rectangle WorkArea => c.Input.WorkArea;
        internal Size CarSize => c.Options.CarSize;
        internal TimeSpan? BurstEndsAt { get => c.State._burstEndsAt; }
        internal float Heading { get => c.State._heading; set => c.State._heading = value; }
        internal float IdleHeadingOffset { get => c.State._idleHeadingOffset; set => c.State._idleHeadingOffset = value; }
        internal PointF IdleNudge { get => c.State._idleNudge; set => c.State._idleNudge = value; }
        internal PointF Position { get => c.State._position; }
        internal TimeSpan? StateEndsAt { get => c.State._stateEndsAt; }
        internal double StuntTargetOrbitAngleRadians { get => c.State._stuntTargetOrbitAngleRadians; }
        internal PointF Target { get => c.State._target; set => c.State._target = value; }
        internal PointF Velocity { get => c.State._velocity; set => c.State._velocity = value; }
        internal void BeginGoToTargetAction(PointF target) => c.Coordinator.BeginGoToTargetAction(target, Origin);
        internal void BeginBored() => c.Coordinator.BeginBored();
        internal void BeginBoredGoTo(PointF target) => c.Coordinator.BeginBoredGoTo(target);
        internal void FollowTarget(PointF target, TimeSpan deadline) => c.Coordinator.FollowTarget(target, deadline);
        internal void WatchFromSafety(TimeSpan deadline) => c.Coordinator.WatchFromSafety(deadline);
        internal void BeginClickFlee() => c.Coordinator.BeginClickFlee();
        internal void BeginIdle(bool thinkingPause = false) => c.Coordinator.BeginIdle(thinkingPause);
        internal void BeginPerformingActionState() => c.Coordinator.BeginPerformingActionState(Origin);
        internal PointF ClampTargetToWorkArea(PointF target) => c.Motion.ClampTargetToWorkArea(target);
        internal PointF GetCarCenterOnScreen() => c.Motion.GetCarCenterOnScreen();
        internal double GetCurrentFleeRetriggerRadius() => c.Behavior.GetCurrentFleeRetriggerRadius();
        internal double GetCurrentFleeThreatRadius() => c.Behavior.GetCurrentFleeThreatRadius();
        internal double GetCurrentTurnRate(double currentSpeed) => c.Motion.GetCurrentTurnRate(currentSpeed);
        internal PointF GetFollowCursorTarget() => c.Motion.GetFollowCursorTarget();
        internal void GetMovementBounds(out float minX, out float minY, out float maxX, out float maxY) => c.Motion.GetMovementBounds(out minX, out minY, out maxX, out maxY);
        internal void MarkMeaningfulInteraction() => c.Behavior.MarkMeaningfulInteraction();
        internal void StartBurst(double multiplier, double durationSeconds, bool manualTrigger) => c.Motion.StartBurst(multiplier, durationSeconds, manualTrigger);
        internal void StartManualStunt(PlayfulStuntKind kind) => c.Motion.StartManualStunt(kind);
        internal void TraceCursorBehavior(string message) => c.Presentation.TraceCursorBehavior(message);
    }
}

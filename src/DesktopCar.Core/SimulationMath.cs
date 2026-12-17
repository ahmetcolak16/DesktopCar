using System;
using System.Collections.Generic;
using System.Drawing;
using static DesktopCar.Core.SimulationTuning;
namespace DesktopCar.Core
{
    internal static class SimulationMath
    {
        internal static PointF GetRectangleCenter(Rectangle rectangle)
        {
            return new PointF(rectangle.Left + (rectangle.Width / 2f), rectangle.Top + (rectangle.Height / 2f));
        }

        internal static bool SegmentIntersectsRectangle(PointF start, PointF end, Rectangle rectangle)
        {
            var rect = RectangleF.FromLTRB(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);
            if (rect.Contains(start) || rect.Contains(end))
            {
                return true;
            }

            var topLeft = new PointF(rect.Left, rect.Top);
            var topRight = new PointF(rect.Right, rect.Top);
            var bottomRight = new PointF(rect.Right, rect.Bottom);
            var bottomLeft = new PointF(rect.Left, rect.Bottom);

            return SegmentsIntersect(start, end, topLeft, topRight) ||
                   SegmentsIntersect(start, end, topRight, bottomRight) ||
                   SegmentsIntersect(start, end, bottomRight, bottomLeft) ||
                   SegmentsIntersect(start, end, bottomLeft, topLeft);
        }

        internal static bool SegmentsIntersect(PointF a1, PointF a2, PointF b1, PointF b2)
        {
            var denominator = ((a2.X - a1.X) * (b2.Y - b1.Y)) - ((a2.Y - a1.Y) * (b2.X - b1.X));
            if (Math.Abs(denominator) < 0.001f)
            {
                return false;
            }

            var numeratorA = ((a1.Y - b1.Y) * (b2.X - b1.X)) - ((a1.X - b1.X) * (b2.Y - b1.Y));
            var numeratorB = ((a1.Y - b1.Y) * (a2.X - a1.X)) - ((a1.X - b1.X) * (a2.Y - a1.Y));
            var ua = numeratorA / denominator;
            var ub = numeratorB / denominator;
            return ua >= 0f && ua <= 1f && ub >= 0f && ub <= 1f;
        }

        internal static PointF ClampVector(PointF vector, double maxMagnitude)
        {
            var magnitude = Math.Sqrt((vector.X * vector.X) + (vector.Y * vector.Y));
            if (magnitude <= maxMagnitude || magnitude < 0.001)
            {
                return vector;
            }

            var scale = maxMagnitude / magnitude;
            return new PointF((float)(vector.X * scale), (float)(vector.Y * scale));
        }

        internal static float MoveAngleTowards(float current, float target, double maxDelta)
        {
            var delta = ShortestAngleDelta(current, target);
            if (Math.Abs(delta) <= maxDelta)
            {
                return target;
            }

            return (float)(current + (Math.Sign(delta) * maxDelta));
        }

        internal static float ShortestAngleDelta(float from, float to)
        {
            return (((to - from) % 360f) + 540f) % 360f - 180f;
        }

        internal static float LerpAngle(float from, float to, double amount)
        {
            var delta = ShortestAngleDelta(from, to);
            return (float)(from + (delta * amount));
        }

        internal static double Distance(PointF a, PointF b)
        {
            var dx = a.X - b.X;
            var dy = a.Y - b.Y;
            return Math.Sqrt((dx * dx) + (dy * dy));
        }

        internal static float Clamp(float value, float min, float max)
        {
            if (value < min)
            {
                return min;
            }

            if (value > max)
            {
                return max;
            }

            return value;
        }

        internal static float Lerp(float from, float to, float amount)
        {
            return from + ((to - from) * amount);
        }

        internal static PointF Lerp(PointF from, PointF to, float amount)
        {
            return new PointF(
                Lerp(from.X, to.X, amount),
                Lerp(from.Y, to.Y, amount));
        }

        internal static double NormalizeRadians(double angle)
        {
            while (angle <= -Math.PI)
            {
                angle += Math.PI * 2.0;
            }

            while (angle > Math.PI)
            {
                angle -= Math.PI * 2.0;
            }

            return angle;
        }

    }
}

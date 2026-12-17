using System;
using System.Collections.Generic;
using System.Drawing;
using static DesktopCar.Core.SimulationTuning;

namespace DesktopCar.Core
{
    internal readonly record struct FloatBounds(float MinX, float MinY, float MaxX, float MaxY)
    {
        public bool Contains(PointF point)
            => point.X >= MinX && point.X <= MaxX && point.Y >= MinY && point.Y <= MaxY;

        public PointF Clamp(PointF point)
            => new PointF(
                Math.Min(Math.Max(point.X, MinX), MaxX),
                Math.Min(Math.Max(point.Y, MinY), MaxY));

        public double DistanceSquaredTo(PointF point)
        {
            var clamped = Clamp(point);
            var dx = point.X - clamped.X;
            var dy = point.Y - clamped.Y;
            return (dx * dx) + (dy * dy);
        }
    }

    internal enum BridgeAxis
    {
        Horizontal,
        Vertical
    }

    internal readonly record struct MonitorBridge(
        int FromIndex,
        int ToIndex,
        BridgeAxis Axis,
        int Direction, // +1 = right or down, -1 = left or up
        FloatBounds Bounds);

    internal readonly record struct EdgeSuppression(bool Left, bool Right, bool Top, bool Bottom);

    internal static class WorkAreaNavigator
    {
        // Supports standard and high-DPI taskbars positioned along a shared monitor seam.
        internal const int MaxSeamGapPixels = 120;
        private const int SeamOverlapTolerancePixels = 2;

        internal static FloatBounds GetInnerBounds(Rectangle area, Size carSize)
        {
            var minX = area.Left + EdgePadding;
            var minY = area.Top + EdgePadding;
            var maxX = area.Right - carSize.Width - EdgePadding;
            var maxY = area.Bottom - carSize.Height - EdgePadding;
            if (maxX < minX) maxX = minX;
            if (maxY < minY) maxY = minY;
            return new FloatBounds(minX, minY, maxX, maxY);
        }

        internal static int FindMonitorIndex(IReadOnlyList<Rectangle> areas, PointF screenPoint)
        {
            if (areas == null || areas.Count == 0)
            {
                return -1;
            }

            for (var i = 0; i < areas.Count; i++)
            {
                var a = areas[i];
                if (screenPoint.X >= a.Left && screenPoint.X < a.Right &&
                    screenPoint.Y >= a.Top && screenPoint.Y < a.Bottom)
                {
                    return i;
                }
            }

            var bestIndex = 0;
            var bestDist = double.MaxValue;
            for (var i = 0; i < areas.Count; i++)
            {
                var a = areas[i];
                var cx = Math.Min(Math.Max(screenPoint.X, a.Left), a.Right);
                var cy = Math.Min(Math.Max(screenPoint.Y, a.Top), a.Bottom);
                var dx = screenPoint.X - cx;
                var dy = screenPoint.Y - cy;
                var dist = (dx * dx) + (dy * dy);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        internal static bool IsPointInsideAnyWorkArea(IReadOnlyList<Rectangle> areas, PointF screenPoint)
        {
            for (var i = 0; i < areas.Count; i++)
            {
                var a = areas[i];
                if (screenPoint.X >= a.Left && screenPoint.X < a.Right &&
                    screenPoint.Y >= a.Top && screenPoint.Y < a.Bottom)
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool TryCreateBridge(
            IReadOnlyList<Rectangle> areas,
            int fromIndex,
            int toIndex,
            Size carSize,
            out MonitorBridge bridge)
        {
            bridge = default;
            if (fromIndex == toIndex || fromIndex < 0 || toIndex < 0 || fromIndex >= areas.Count || toIndex >= areas.Count)
            {
                return false;
            }

            var a = areas[fromIndex];
            var b = areas[toIndex];
            var innerA = GetInnerBounds(a, carSize);
            var innerB = GetInnerBounds(b, carSize);

            // A is left of B
            if (b.Left >= a.Right - SeamOverlapTolerancePixels && b.Left - a.Right <= MaxSeamGapPixels)
            {
                if (TryComputeOverlapRange(innerA.MinY, innerA.MaxY, innerB.MinY, innerB.MaxY, a.Top, a.Bottom - carSize.Height, b.Top, b.Bottom - carSize.Height, out var ovMinY, out var ovMaxY) &&
                    !HasInterveningMonitorHorizontal(areas, fromIndex, toIndex, a.Right, b.Left, ovMinY, ovMaxY + carSize.Height))
                {
                    var left = Math.Min(innerA.MaxX, innerB.MinX);
                    var right = Math.Max(innerA.MaxX, innerB.MinX);
                    bridge = new MonitorBridge(fromIndex, toIndex, BridgeAxis.Horizontal, +1, new FloatBounds(left, ovMinY, right, ovMaxY));
                    return true;
                }
            }

            // B is left of A
            if (a.Left >= b.Right - SeamOverlapTolerancePixels && a.Left - b.Right <= MaxSeamGapPixels)
            {
                if (TryComputeOverlapRange(innerA.MinY, innerA.MaxY, innerB.MinY, innerB.MaxY, a.Top, a.Bottom - carSize.Height, b.Top, b.Bottom - carSize.Height, out var ovMinY, out var ovMaxY) &&
                    !HasInterveningMonitorHorizontal(areas, fromIndex, toIndex, b.Right, a.Left, ovMinY, ovMaxY + carSize.Height))
                {
                    var left = Math.Min(innerB.MaxX, innerA.MinX);
                    var right = Math.Max(innerB.MaxX, innerA.MinX);
                    bridge = new MonitorBridge(fromIndex, toIndex, BridgeAxis.Horizontal, -1, new FloatBounds(left, ovMinY, right, ovMaxY));
                    return true;
                }
            }

            // A is above B
            if (b.Top >= a.Bottom - SeamOverlapTolerancePixels && b.Top - a.Bottom <= MaxSeamGapPixels)
            {
                if (TryComputeOverlapRange(innerA.MinX, innerA.MaxX, innerB.MinX, innerB.MaxX, a.Left, a.Right - carSize.Width, b.Left, b.Right - carSize.Width, out var ovMinX, out var ovMaxX) &&
                    !HasInterveningMonitorVertical(areas, fromIndex, toIndex, a.Bottom, b.Top, ovMinX, ovMaxX + carSize.Width))
                {
                    var top = Math.Min(innerA.MaxY, innerB.MinY);
                    var bottom = Math.Max(innerA.MaxY, innerB.MinY);
                    bridge = new MonitorBridge(fromIndex, toIndex, BridgeAxis.Vertical, +1, new FloatBounds(ovMinX, top, ovMaxX, bottom));
                    return true;
                }
            }

            // B is above A
            if (a.Top >= b.Bottom - SeamOverlapTolerancePixels && a.Top - b.Bottom <= MaxSeamGapPixels)
            {
                if (TryComputeOverlapRange(innerA.MinX, innerA.MaxX, innerB.MinX, innerB.MaxX, a.Left, a.Right - carSize.Width, b.Left, b.Right - carSize.Width, out var ovMinX, out var ovMaxX) &&
                    !HasInterveningMonitorVertical(areas, fromIndex, toIndex, b.Bottom, a.Top, ovMinX, ovMaxX + carSize.Width))
                {
                    var top = Math.Min(innerB.MaxY, innerA.MinY);
                    var bottom = Math.Max(innerB.MaxY, innerA.MinY);
                    bridge = new MonitorBridge(fromIndex, toIndex, BridgeAxis.Vertical, -1, new FloatBounds(ovMinX, top, ovMaxX, bottom));
                    return true;
                }
            }

            return false;
        }

        private static bool TryComputeOverlapRange(
            float innerAMin, float innerAMax,
            float innerBMin, float innerBMax,
            float rawAMin, float rawAMax,
            float rawBMin, float rawBMax,
            out float overlapMin, out float overlapMax)
        {
            overlapMin = Math.Max(innerAMin, innerBMin);
            overlapMax = Math.Min(innerAMax, innerBMax);
            if (overlapMin <= overlapMax)
            {
                return true;
            }

            // Fallback when padded inner bounds barely miss, provided raw car footprint still fits cleanly inside both monitors.
            overlapMin = Math.Max(rawAMin, rawBMin);
            overlapMax = Math.Min(rawAMax, rawBMax);
            return overlapMin <= overlapMax;
        }

        private static bool HasInterveningMonitorHorizontal(
            IReadOnlyList<Rectangle> areas, int indexA, int indexB,
            int gapLeft, int gapRight, float minY, float maxY)
        {
            if (gapRight <= gapLeft) return false;
            for (var i = 0; i < areas.Count; i++)
            {
                if (i == indexA || i == indexB) continue;
                var c = areas[i];
                if (c.Right > gapLeft && c.Left < gapRight && c.Bottom > minY && c.Top < maxY)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasInterveningMonitorVertical(
            IReadOnlyList<Rectangle> areas, int indexA, int indexB,
            int gapTop, int gapBottom, float minX, float maxX)
        {
            if (gapBottom <= gapTop) return false;
            for (var i = 0; i < areas.Count; i++)
            {
                if (i == indexA || i == indexB) continue;
                var c = areas[i];
                if (c.Bottom > gapTop && c.Top < gapBottom && c.Right > minX && c.Left < maxX)
                {
                    return true;
                }
            }
            return false;
        }

        internal static bool TryFindFirstHop(
            IReadOnlyList<Rectangle> areas,
            int fromIndex,
            int toIndex,
            Size carSize,
            out int nextHopIndex,
            out MonitorBridge firstBridge)
        {
            nextHopIndex = fromIndex;
            firstBridge = default;
            if (fromIndex < 0 || toIndex < 0 || fromIndex >= areas.Count || toIndex >= areas.Count || fromIndex == toIndex)
            {
                return fromIndex == toIndex && fromIndex >= 0;
            }

            if (TryCreateBridge(areas, fromIndex, toIndex, carSize, out firstBridge))
            {
                nextHopIndex = toIndex;
                return true;
            }

            var count = areas.Count;
            var parent = new int[count];
            var visited = new bool[count];
            for (var i = 0; i < count; i++) parent[i] = -1;

            var queue = new Queue<int>();
            visited[fromIndex] = true;
            queue.Enqueue(fromIndex);

            var found = false;
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                for (var next = 0; next < count; next++)
                {
                    if (visited[next]) continue;
                    if (!TryCreateBridge(areas, current, next, carSize, out _)) continue;
                    visited[next] = true;
                    parent[next] = current;
                    if (next == toIndex)
                    {
                        found = true;
                        break;
                    }

                    queue.Enqueue(next);
                }

                if (found) break;
            }

            if (!found)
            {
                return false;
            }

            var step = toIndex;
            while (parent[step] != -1 && parent[step] != fromIndex)
            {
                step = parent[step];
            }

            nextHopIndex = step;
            return TryCreateBridge(areas, fromIndex, nextHopIndex, carSize, out firstBridge);
        }

        internal static PointF ClampTarget(
            PointF target,
            PointF carCenter,
            Size carSize,
            IReadOnlyList<Rectangle> areas,
            bool allowCrossMonitor)
        {
            if (areas == null || areas.Count == 0)
            {
                return target;
            }

            if (areas.Count == 1)
            {
                return GetInnerBounds(areas[0], carSize).Clamp(target);
            }

            var carMonitor = FindMonitorIndex(areas, carCenter);
            if (!allowCrossMonitor)
            {
                return GetInnerBounds(areas[carMonitor], carSize).Clamp(target);
            }

            var targetCenter = new PointF(target.X + (carSize.Width / 2f), target.Y + (carSize.Height / 2f));
            var targetMonitor = FindMonitorIndex(areas, targetCenter);

            if (targetMonitor == carMonitor ||
                TryFindFirstHop(areas, carMonitor, targetMonitor, carSize, out _, out _))
            {
                return GetInnerBounds(areas[targetMonitor], carSize).Clamp(target);
            }

            // Target lies on a disconnected/unreachable monitor island: clamp to the closest reachable monitor.
            var bestReachable = carMonitor;
            var bestDist = GetInnerBounds(areas[carMonitor], carSize).DistanceSquaredTo(target);
            for (var i = 0; i < areas.Count; i++)
            {
                if (i == carMonitor) continue;
                if (!TryFindFirstHop(areas, carMonitor, i, carSize, out _, out _)) continue;
                var d = GetInnerBounds(areas[i], carSize).DistanceSquaredTo(target);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestReachable = i;
                }
            }

            return GetInnerBounds(areas[bestReachable], carSize).Clamp(target);
        }

        internal static PointF GetSteeringWaypoint(
            PointF carPosition,
            PointF finalTarget,
            Size carSize,
            IReadOnlyList<Rectangle> areas,
            out bool isIntermediateWaypoint)
        {
            isIntermediateWaypoint = false;
            if (areas == null || areas.Count <= 1)
            {
                return finalTarget;
            }

            var carCenter = new PointF(carPosition.X + (carSize.Width / 2f), carPosition.Y + (carSize.Height / 2f));
            var targetCenter = new PointF(finalTarget.X + (carSize.Width / 2f), finalTarget.Y + (carSize.Height / 2f));
            var carMonitor = FindMonitorIndex(areas, carCenter);
            var targetMonitor = FindMonitorIndex(areas, targetCenter);

            if (carMonitor == targetMonitor)
            {
                return finalTarget;
            }

            if (!TryFindFirstHop(areas, carMonitor, targetMonitor, carSize, out var nextHop, out var bridge))
            {
                return GetInnerBounds(areas[carMonitor], carSize).Clamp(finalTarget);
            }

            // If direct line to finalTarget is a single hop and cleanly passes through the bridge corridor, drive straight.
            if (nextHop == targetMonitor && SegmentPassesThroughBridge(carPosition, finalTarget, bridge))
            {
                return finalTarget;
            }

            isIntermediateWaypoint = true;
            var b = bridge.Bounds;
            var nextInner = GetInnerBounds(areas[nextHop], carSize);

            if (bridge.Axis == BridgeAxis.Horizontal)
            {
                var desiredY = Math.Min(Math.Max(finalTarget.Y, b.MinY), b.MaxY);
                var aligned = carPosition.Y >= b.MinY && carPosition.Y <= b.MaxY;
                if (!aligned)
                {
                    // First line up vertically inside the current monitor before entering the bridge corridor.
                    var prepX = bridge.Direction > 0
                        ? Math.Max(GetInnerBounds(areas[carMonitor], carSize).MinX, b.MinX - 24f)
                        : Math.Min(GetInnerBounds(areas[carMonitor], carSize).MaxX, b.MaxX + 24f);
                    return new PointF(prepX, desiredY);
                }

                // Already aligned vertically: drive through the bridge into the next monitor.
                var exitX = bridge.Direction > 0
                    ? Math.Min(nextInner.MaxX, b.MaxX + 24f)
                    : Math.Max(nextInner.MinX, b.MinX - 24f);
                return new PointF(exitX, desiredY);
            }
            else
            {
                var desiredX = Math.Min(Math.Max(finalTarget.X, b.MinX), b.MaxX);
                var aligned = carPosition.X >= b.MinX && carPosition.X <= b.MaxX;
                if (!aligned)
                {
                    var prepY = bridge.Direction > 0
                        ? Math.Max(GetInnerBounds(areas[carMonitor], carSize).MinY, b.MinY - 24f)
                        : Math.Min(GetInnerBounds(areas[carMonitor], carSize).MaxY, b.MaxY + 24f);
                    return new PointF(desiredX, prepY);
                }

                var exitY = bridge.Direction > 0
                    ? Math.Min(nextInner.MaxY, b.MaxY + 24f)
                    : Math.Max(nextInner.MinY, b.MinY - 24f);
                return new PointF(desiredX, exitY);
            }
        }

        private static bool SegmentPassesThroughBridge(PointF start, PointF end, MonitorBridge bridge)
        {
            var b = bridge.Bounds;
            if (bridge.Axis == BridgeAxis.Horizontal)
            {
                var dx = end.X - start.X;
                if (Math.Abs(dx) < 0.001f) return false;

                // Check crossing both entry and exit planes of the bridge so the car never clips a dead-zone corner.
                var t1 = (b.MinX - start.X) / dx;
                var t2 = (b.MaxX - start.X) / dx;
                var y1 = start.Y + ((end.Y - start.Y) * Math.Min(Math.Max(t1, 0f), 1f));
                var y2 = start.Y + ((end.Y - start.Y) * Math.Min(Math.Max(t2, 0f), 1f));
                return y1 >= b.MinY && y1 <= b.MaxY && y2 >= b.MinY && y2 <= b.MaxY;
            }
            else
            {
                var dy = end.Y - start.Y;
                if (Math.Abs(dy) < 0.001f) return false;

                var t1 = (b.MinY - start.Y) / dy;
                var t2 = (b.MaxY - start.Y) / dy;
                var x1 = start.X + ((end.X - start.X) * Math.Min(Math.Max(t1, 0f), 1f));
                var x2 = start.X + ((end.X - start.X) * Math.Min(Math.Max(t2, 0f), 1f));
                return x1 >= b.MinX && x1 <= b.MaxX && x2 >= b.MinX && x2 <= b.MaxX;
            }
        }

        internal static EdgeSuppression GetEdgeSuppression(
            PointF carPosition,
            PointF activeTarget,
            Size carSize,
            IReadOnlyList<Rectangle> areas)
        {
            if (areas == null || areas.Count <= 1)
            {
                return default;
            }

            var carCenter = new PointF(carPosition.X + (carSize.Width / 2f), carPosition.Y + (carSize.Height / 2f));
            var targetCenter = new PointF(activeTarget.X + (carSize.Width / 2f), activeTarget.Y + (carSize.Height / 2f));
            var carMonitor = FindMonitorIndex(areas, carCenter);
            var targetMonitor = FindMonitorIndex(areas, targetCenter);

            var suppressLeft = false;
            var suppressRight = false;
            var suppressTop = false;
            var suppressBottom = false;

            if (carMonitor != targetMonitor &&
                TryFindFirstHop(areas, carMonitor, targetMonitor, carSize, out _, out var hopBridge))
            {
                ApplyBridgeSuppression(carPosition, hopBridge, ref suppressLeft, ref suppressRight, ref suppressTop, ref suppressBottom);
            }

            // Also suppress seam edge push if the car is currently mid-crossing in any valid bridge.
            for (var other = 0; other < areas.Count; other++)
            {
                if (other == carMonitor) continue;
                if (TryCreateBridge(areas, carMonitor, other, carSize, out var bridge) &&
                    bridge.Bounds.Contains(carPosition))
                {
                    ApplyBridgeSuppression(carPosition, bridge, ref suppressLeft, ref suppressRight, ref suppressTop, ref suppressBottom);
                }
            }

            return new EdgeSuppression(suppressLeft, suppressRight, suppressTop, suppressBottom);
        }

        private static void ApplyBridgeSuppression(
            PointF carPosition,
            MonitorBridge bridge,
            ref bool suppressLeft,
            ref bool suppressRight,
            ref bool suppressTop,
            ref bool suppressBottom)
        {
            if (bridge.Axis == BridgeAxis.Horizontal)
            {
                if (carPosition.Y >= bridge.Bounds.MinY && carPosition.Y <= bridge.Bounds.MaxY)
                {
                    if (bridge.Direction > 0) suppressRight = true;
                    else suppressLeft = true;
                }
            }
            else
            {
                if (carPosition.X >= bridge.Bounds.MinX && carPosition.X <= bridge.Bounds.MaxX)
                {
                    if (bridge.Direction > 0) suppressBottom = true;
                    else suppressTop = true;
                }
            }
        }

        internal static PointF ClampPosition(
            PointF position,
            PointF activeTarget,
            Size carSize,
            IReadOnlyList<Rectangle> areas,
            out int hitX,
            out int hitY)
        {
            hitX = 0;
            hitY = 0;

            if (areas == null || areas.Count == 0)
            {
                return position;
            }

            if (areas.Count == 1)
            {
                return ClampToSingleBounds(position, GetInnerBounds(areas[0], carSize), out hitX, out hitY);
            }

            var carCenter = new PointF(position.X + (carSize.Width / 2f), position.Y + (carSize.Height / 2f));
            var targetCenter = new PointF(activeTarget.X + (carSize.Width / 2f), activeTarget.Y + (carSize.Height / 2f));
            var carMonitor = FindMonitorIndex(areas, carCenter);
            var targetMonitor = FindMonitorIndex(areas, targetCenter);
            var carInner = GetInnerBounds(areas[carMonitor], carSize);

            // Fast path: car is on its target monitor and not crossing a bridge -> keep inside current monitor.
            if (carMonitor == targetMonitor && carInner.Contains(position))
            {
                return position;
            }

            var crossMonitorTransit = carMonitor != targetMonitor;
            var insideCurrentMonitorWorkArea = IsPointInsideAnyWorkArea(areas, carCenter);

            // If target is on the same monitor and the car is NOT in a bridge (normal single-monitor roaming/charging/bounce),
            // clamp strictly to the current monitor's inner bounds unless we are mid-bridge or recovering from a disconnect.
            var inAnyBridge = false;
            for (var i = 0; i < areas.Count && !inAnyBridge; i++)
            {
                for (var j = i + 1; j < areas.Count; j++)
                {
                    if (TryCreateBridge(areas, i, j, carSize, out var bridge) && bridge.Bounds.Contains(position))
                    {
                        inAnyBridge = true;
                        break;
                    }
                }
            }

            if (!crossMonitorTransit && !inAnyBridge && insideCurrentMonitorWorkArea)
            {
                return ClampToSingleBounds(position, carInner, out hitX, out hitY);
            }

            // During cross-monitor transit, mid-bridge recovery, or monitor disconnect recovery:
            // Any position inside any monitor's InnerBounds or any valid Bridge is physically valid on screen.
            for (var i = 0; i < areas.Count; i++)
            {
                if (GetInnerBounds(areas[i], carSize).Contains(position))
                {
                    return position;
                }
            }

            if (inAnyBridge)
            {
                return position;
            }

            // Outside all valid areas and bridges: clamp to the closest valid point across all InnerBounds & Bridges.
            var bestPoint = carInner.Clamp(position);
            var bestDist = DistanceSquared(position, bestPoint);

            for (var i = 0; i < areas.Count; i++)
            {
                var candidate = GetInnerBounds(areas[i], carSize).Clamp(position);
                var dist = DistanceSquared(position, candidate);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestPoint = candidate;
                }
            }

            if (crossMonitorTransit)
            {
                for (var i = 0; i < areas.Count; i++)
                {
                    for (var j = i + 1; j < areas.Count; j++)
                    {
                        if (!TryCreateBridge(areas, i, j, carSize, out var bridge)) continue;
                        var candidate = bridge.Bounds.Clamp(position);
                        var dist = DistanceSquared(position, candidate);
                        if (dist < bestDist)
                        {
                            bestDist = dist;
                            bestPoint = candidate;
                        }
                    }
                }
            }

            if (bestPoint.X > position.X + 0.0001f) hitX = 1;
            else if (bestPoint.X < position.X - 0.0001f) hitX = -1;

            if (bestPoint.Y > position.Y + 0.0001f) hitY = 1;
            else if (bestPoint.Y < position.Y - 0.0001f) hitY = -1;

            return bestPoint;
        }

        private static PointF ClampToSingleBounds(PointF position, FloatBounds bounds, out int hitX, out int hitY)
        {
            hitX = 0;
            hitY = 0;
            var x = position.X;
            var y = position.Y;

            if (x < bounds.MinX)
            {
                x = bounds.MinX;
                hitX = 1;
            }
            else if (x > bounds.MaxX)
            {
                x = bounds.MaxX;
                hitX = -1;
            }

            if (y < bounds.MinY)
            {
                y = bounds.MinY;
                hitY = 1;
            }
            else if (y > bounds.MaxY)
            {
                y = bounds.MaxY;
                hitY = -1;
            }

            return new PointF(x, y);
        }

        private static double DistanceSquared(PointF a, PointF b)
        {
            var dx = a.X - b.X;
            var dy = a.Y - b.Y;
            return (dx * dx) + (dy * dy);
        }
    }
}

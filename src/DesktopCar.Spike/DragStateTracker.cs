using System;
using System.Drawing;

namespace DesktopCar.Spike
{
    internal sealed class DragStateTracker
    {
        internal const int ClickDragThresholdPixels = 5;

        private Point _cursorStart;
        private Point _formStart;

        internal bool IsDragging { get; private set; }
        internal bool HasMoved { get; private set; }

        internal void BeginDrag(Point cursorPosition, Point formLocation)
        {
            IsDragging = true;
            HasMoved = false;
            _cursorStart = cursorPosition;
            _formStart = formLocation;
        }

        internal bool TryUpdateDrag(Point cursorPosition, bool isLeftButtonDown, out Point nextFormLocation)
        {
            nextFormLocation = _formStart;
            if (!IsDragging)
            {
                return false;
            }

            if (!isLeftButtonDown)
            {
                CancelDrag();
                return false;
            }

            if (GetManhattanDistance(cursorPosition, _cursorStart) >= ClickDragThresholdPixels)
            {
                HasMoved = true;
            }

            nextFormLocation = new Point(
                _formStart.X + cursorPosition.X - _cursorStart.X,
                _formStart.Y + cursorPosition.Y - _cursorStart.Y);
            return true;
        }

        internal bool CompleteDrag(Point cursorPosition)
        {
            if (!IsDragging)
            {
                return false;
            }

            var clickDistance = GetManhattanDistance(cursorPosition, _cursorStart);
            var wasMoved = HasMoved;
            Reset();
            return !wasMoved && clickDistance < ClickDragThresholdPixels;
        }

        internal bool CancelDrag()
        {
            if (!IsDragging)
            {
                return false;
            }

            Reset();
            return true;
        }

        internal bool SyncWithInputState(bool isLeftButtonDown, bool isMenuOpen)
        {
            if (IsDragging && (!isLeftButtonDown || isMenuOpen))
            {
                return CancelDrag();
            }

            return false;
        }

        private void Reset()
        {
            IsDragging = false;
            HasMoved = false;
        }

        private static int GetManhattanDistance(Point a, Point b)
            => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
    }
}

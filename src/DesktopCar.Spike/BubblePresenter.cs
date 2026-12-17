using System;
using System.Drawing;
using DesktopCar.Core;

namespace DesktopCar.Spike
{
    internal sealed class BubblePresenter : IDisposable
    {
        internal const int EmotionSize = 32;
        private const int ChargeSize = 34;
        private const int BubbleDrawPadding = 2;
        private const int BubbleCarOverlap = 12;

        private readonly AssetCatalog assets;
        private readonly Action ensureTopmost;
        internal BubbleOverlayForm Window { get; } = new BubbleOverlayForm();
        private SimulationSnapshot snapshot;
        private int CarVisualWidth => assets.SpritePack.Width;

        internal BubblePresenter(AssetCatalog assets, Action ensureTopmost)
        {
            this.assets = assets;
            this.ensureTopmost = ensureTopmost;
        }

        internal void Update(SimulationSnapshot snapshot)
        {
            this.snapshot = snapshot;
            UpdateBubbleOverlay();
        }

        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (!Window.IsDisposed)
            {
                Window.Close();
                Window.Dispose();
            }
        }

        private void UpdateBubbleOverlay()
        {
            if (Window == null || snapshot == null)
            {
                return;
            }

            var overlayBitmap = GetActiveOverlayBitmap();
            if (overlayBitmap == null)
            {
                HideBubbleOverlay();
                return;
            }

            ShowActiveBubbleOverlay(overlayBitmap);
        }

        private Bitmap GetActiveOverlayBitmap()
        {
            if (snapshot.State == PetState.Charging)
            {
                var chargeOverlay = GetActiveChargeOverlayBitmap();
                if (chargeOverlay != null)
                {
                    return chargeOverlay;
                }
            }

            if (ActiveBubble != null && snapshot.BubbleRemaining > TimeSpan.Zero)
            {
                return ActiveBubble;
            }

            return null;
        }

        private Bitmap GetActiveChargeOverlayBitmap()
        {
            if (assets.ChargeIcons == null || assets.ChargeIcons.Count == 0)
            {
                return null;
            }

            var chargeRange = Math.Max(SimulationConstants.ChargeResumeFuelThreshold - SimulationConstants.CriticalFuelThreshold, 1.0);
            var normalizedCharge = Math.Max(0.0, Math.Min((snapshot.Fuel - SimulationConstants.CriticalFuelThreshold) / chargeRange, 1.0));
            var iconIndex = (int)Math.Round(normalizedCharge * (assets.ChargeIcons.Count - 1));
            iconIndex = Math.Max(0, Math.Min(assets.ChargeIcons.Count - 1, iconIndex));
            return assets.ChargeIcons[iconIndex];
        }

        private Point GetBubbleOverlayLocation(int overlaySize)
        {
            var overlayX = (int)Math.Round(snapshot.Position.X + CarVisualWidth - overlaySize - BubbleDrawPadding - 8);
            var overlayY = (int)Math.Round(snapshot.Position.Y - overlaySize + BubbleCarOverlap);
            return new Point(overlayX, overlayY);
        }

        private void ShowActiveBubbleOverlay(Bitmap overlayBitmap)
        {
            var wasVisible = Window.Visible;
            var size = snapshot.State == PetState.Charging ? ChargeSize : EmotionSize;
            Window.ShowBubble(overlayBitmap, GetBubbleOverlayLocation(size), size);
            if (!wasVisible && Window.Visible)
            {
                ensureTopmost();
            }
        }

        private void HideBubbleOverlay()
        {
            if (Window == null)
            {
                return;
            }

            Window.HideBubble();
        }

        private Bitmap ActiveBubble => snapshot.ActiveBubbleIcon != null && assets.BubbleIcons.TryGetValue(snapshot.ActiveBubbleIcon, out var image) ? image : null;
    }
}

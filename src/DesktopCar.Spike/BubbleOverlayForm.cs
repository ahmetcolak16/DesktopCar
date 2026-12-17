using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DesktopCar.Spike
{
    internal sealed class BubbleOverlayForm : Form
    {
        private const int BubbleDrawSize = BubblePresenter.EmotionSize;
        private const int WsExTransparent = 0x00000020;
        private const int WsExToolWindow = 0x00000080;
        private const int WsExLayered = 0x00080000;
        private Bitmap _bubble;
        private int _bubbleSize;

        public BubbleOverlayForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(BubbleDrawSize, BubbleDrawSize);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WsExToolWindow;
                cp.ExStyle |= WsExLayered;
                cp.ExStyle |= WsExTransparent;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                return cp;
            }
        }

        public void ShowBubble(Bitmap bubble, Point location, int size)
        {
            if (Visible && ReferenceEquals(_bubble, bubble) && _bubbleSize == size && Location == location)
            {
                return;
            }

            var visualChanged = !ReferenceEquals(_bubble, bubble) || _bubbleSize != size || !Visible;
            _bubble = bubble;
            _bubbleSize = size;
            if (ClientSize.Width != size || ClientSize.Height != size)
            {
                ClientSize = new Size(size, size);
                visualChanged = true;
            }

            if (Location != location)
            {
                Location = location;
            }

            if (!Visible)
            {
                Show();
            }

            if (visualChanged)
            {
                Invalidate();
            }
        }

        public void HideBubble()
        {
            _bubble = null;
            if (Visible)
            {
                Hide();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.Clear(TransparencyKey);
            if (_bubble == null)
            {
                return;
            }

            if (_bubble.Width == _bubbleSize && _bubble.Height == _bubbleSize)
            {
                e.Graphics.DrawImageUnscaled(_bubble, 0, 0);
                return;
            }

            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.DrawImage(_bubble, new Rectangle(0, 0, _bubbleSize, _bubbleSize));
        }
    }

}

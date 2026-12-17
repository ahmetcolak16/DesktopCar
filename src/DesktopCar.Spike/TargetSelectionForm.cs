using System;
using System.Drawing;
using System.Windows.Forms;

namespace DesktopCar.Spike
{
    internal sealed class TargetSelectionForm : Form
    {
        public event Action<Point> TargetSelected;

        public event Action SelectionCanceled;

        public TargetSelectionForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            BackColor = Color.Black;
            Opacity = 0.02;
            Cursor = Cursors.Cross;
            Bounds = SystemInformation.VirtualScreen;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Bounds = SystemInformation.VirtualScreen;
        }

        protected override bool ShowWithoutActivation
        {
            get { return false; }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = SystemInformation.VirtualScreen;
            Activate();
            Focus();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.Button == MouseButtons.Left)
            {
                TargetSelected?.Invoke(PointToScreen(e.Location));
            }
            else
            {
                SelectionCanceled?.Invoke();
            }

            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (e.KeyCode == Keys.Escape)
            {
                SelectionCanceled?.Invoke();
                Close();
            }
        }
    }

}

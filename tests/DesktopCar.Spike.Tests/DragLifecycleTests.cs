using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using DesktopCar.Core;
using DesktopCar.Spike;
using Xunit;

namespace DesktopCar.Spike.Tests;

public sealed class DragLifecycleTests
{
    private static void RunOnSta(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (captured != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(captured).Throw();
        }
    }

    private static void InvokeProtected(object target, string methodName, params object[] args)
    {
        var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"Method {methodName} not found.");
        method.Invoke(target, args);
    }

    [Fact]
    public void TrackerNormalClickTriggersClickInteractionAndNormalDragDoesNot()
    {
        var tracker = new DragStateTracker();

        // Short click (< 5px Manhattan)
        tracker.BeginDrag(new Point(100, 100), new Point(200, 200));
        Assert.True(tracker.IsDragging);
        Assert.True(tracker.TryUpdateDrag(new Point(102, 101), isLeftButtonDown: true, out var movedLoc));
        Assert.Equal(new Point(202, 201), movedLoc);
        Assert.True(tracker.CompleteDrag(new Point(102, 101)));
        Assert.False(tracker.IsDragging);
        // Idempotent second completion never fires click again
        Assert.False(tracker.CompleteDrag(new Point(102, 101)));

        // Drag >= 5px, even if returning to origin (circular drag)
        tracker.BeginDrag(new Point(100, 100), new Point(200, 200));
        Assert.True(tracker.TryUpdateDrag(new Point(130, 100), isLeftButtonDown: true, out _));
        Assert.True(tracker.HasMoved);
        Assert.True(tracker.TryUpdateDrag(new Point(100, 100), isLeftButtonDown: true, out _));
        Assert.False(tracker.CompleteDrag(new Point(100, 100)));
        Assert.False(tracker.IsDragging);
    }

    [Fact]
    public void TrackerLostMouseUpOrMenuOrCancelClearsDragWithoutClick()
    {
        var tracker = new DragStateTracker();

        // Lost MouseUp detected during MouseMove
        tracker.BeginDrag(new Point(50, 50), new Point(100, 100));
        Assert.False(tracker.TryUpdateDrag(new Point(51, 51), isLeftButtonDown: false, out _));
        Assert.False(tracker.IsDragging);

        // Lost MouseUp detected during tick sync
        tracker.BeginDrag(new Point(50, 50), new Point(100, 100));
        Assert.True(tracker.SyncWithInputState(isLeftButtonDown: false, isMenuOpen: false));
        Assert.False(tracker.IsDragging);

        // Menu opened during drag
        tracker.BeginDrag(new Point(50, 50), new Point(100, 100));
        Assert.True(tracker.SyncWithInputState(isLeftButtonDown: true, isMenuOpen: true));
        Assert.False(tracker.IsDragging);

        // Explicit CancelDrag is idempotent and prevents subsequent CompleteDrag from clicking
        tracker.BeginDrag(new Point(50, 50), new Point(100, 100));
        Assert.True(tracker.CancelDrag());
        Assert.False(tracker.CancelDrag());
        Assert.False(tracker.CompleteDrag(new Point(50, 50)));
    }

    [Fact]
    public void PetFormDragLifecycleHandlesNormalDragClickCaptureLossDeactivateMouseUpLossMenuAndClose()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "DesktopCarDragForm_" + Guid.NewGuid().ToString("N"));
        try
        {
            RunOnSta(() =>
            {
                var leftButtonDown = true;
                var cursorPos = new Point(300, 300);
                var settingsPath = Path.Combine(tempDir, "settings.json");
                var logDir = Path.Combine(tempDir, "logs");

                var clock = new TestClock();
                using var form = new PetForm(
                    settingsPath: settingsPath,
                    logDirectory: logDir,
                    isLeftMouseButtonDown: () => leftButtonDown,
                    cursorPositionProvider: () => cursorPos,
                    enableTrayIcon: false,
                    clock: clock);

                var simField = typeof(PetForm).GetField("_simulation", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var sim = (CarSimulation)simField.GetValue(form)!;
                var menuField = typeof(PetForm).GetField("_menu", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var menu = (ContextMenuStrip)menuField.GetValue(form)!;

                // 1) Normal drag moves form and does NOT trigger ClickInteraction
                var startLoc = form.Location;
                InvokeProtected(form, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
                Assert.True(form.IsDraggingActive);
                cursorPos = new Point(340, 325);
                InvokeProtected(form, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, 50, 35, 0));
                Assert.Equal(new Point(startLoc.X + 40, startLoc.Y + 25), form.Location);
                InvokeProtected(form, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 50, 35, 0));
                Assert.False(form.IsDraggingActive);

                // 2) Capture loss (no MouseUp) clears drag and does NOT emit ClickInteraction
                cursorPos = new Point(400, 400);
                InvokeProtected(form, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
                Assert.True(form.IsDraggingActive);
                InvokeProtected(form, "OnMouseCaptureChanged", EventArgs.Empty);
                Assert.False(form.IsDraggingActive);

                // 3) Alt+Tab / OnDeactivate during drag clears drag cleanly
                InvokeProtected(form, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
                Assert.True(form.IsDraggingActive);
                InvokeProtected(form, "OnDeactivate", EventArgs.Empty);
                Assert.False(form.IsDraggingActive);

                // 4) MouseUp loss detected via physical left button state in ReadInput / tick
                leftButtonDown = true;
                InvokeProtected(form, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
                Assert.True(form.IsDraggingActive);
                leftButtonDown = false;
                var readInput = typeof(PetForm).GetMethod("ReadInput", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var input = (SimulationInput)readInput.Invoke(form, null)!;
                Assert.False(input.IsDragging);
                Assert.False(form.IsDraggingActive);

                // 5) Menu opening during drag cancels drag
                leftButtonDown = true;
                InvokeProtected(form, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
                Assert.True(form.IsDraggingActive);
                InvokeProtected(form, "HandleMenuOpening", menu, new System.ComponentModel.CancelEventArgs());
                Assert.False(form.IsDraggingActive);

                // 6) Normal left click triggers ClickInteraction
                sim.Start();
                InvokeProtected(form, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
                InvokeProtected(form, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
                Assert.False(form.IsDraggingActive);
                // Advance simulation deterministically by one 16 ms step to process ClickInteraction
                clock.Advance(CarSimulation.FixedStep);
                var snap = sim.Update(new SimulationInput(cursorPos, new Rectangle(0, 0, 1920, 1040)));
                Assert.Equal("ClickFlee", snap.CurrentAction);

                // 7) FormClosing during drag cleans up drag state
                InvokeProtected(form, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
                Assert.True(form.IsDraggingActive);
                InvokeProtected(form, "OnFormClosing", new FormClosingEventArgs(CloseReason.UserClosing, false));
                Assert.False(form.IsDraggingActive);
            });
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    private sealed class TestClock : ISimulationClock
    {
        public TimeSpan Elapsed { get; private set; }
        public DateTime LocalNow { get; private set; } = new(2026, 12, 17, 12, 0, 0);

        public void Advance(TimeSpan delta)
        {
            Elapsed += delta;
            LocalNow += delta;
        }
    }
}

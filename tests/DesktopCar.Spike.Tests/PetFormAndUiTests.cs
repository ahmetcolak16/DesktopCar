using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using DesktopCar.Core;
using DesktopCar.Spike;
using Xunit;

namespace DesktopCar.Spike.Tests;

public sealed class PetFormAndUiTests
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

    private static object? InvokePrivate(object target, string name, params object?[]? args)
    {
        var method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"Method {name} not found on {target.GetType().Name}.");
        return method.Invoke(target, args);
    }

    private static T GetField<T>(object target, string name)
    {
        var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"Field {name} not found on {target.GetType().Name}.");
        return (T)field.GetValue(target)!;
    }

    [Fact]
    public void CarMenuChangesSpriteAndRemembersSelectionAcrossRestarts()
    {
        var dir = Directory.CreateTempSubdirectory("CarModelTest");
        try
        {
            RunOnSta(() =>
            {
                var path = Path.Combine(dir.FullName, "settings.json");
                using (var form = new PetForm(path, dir.FullName, enableTrayIcon: false))
                {
                    var assets = GetField<AssetCatalog>(form, "_assets");
                    Assert.Equal("Misket", assets.CarModel);
                    var first = assets.SpritePack;
                    var menu = (ToolStripMenuItem)GetField<ContextMenuStrip>(form, "_menu").Items["carMenu"]!;
                    menu.DropDownItems[1].PerformClick();
                    Assert.Equal("Kivilcim", assets.CarModel);
                    Assert.NotSame(first, assets.SpritePack);
                    Assert.NotNull(form.Region);
                    for(int i = 0; i < 48; i++)
                        Assert.Equal(new Size(100,100), assets.SpritePack.GetBitmapForHeading(i * 7.5f).Size);
                }
                using var next = new PetForm(path, dir.FullName, enableTrayIcon: false);
                var catalog = GetField<AssetCatalog>(next, "_assets");
                Assert.Equal("Kivilcim", catalog.CarModel);
                var choice = (ToolStripMenuItem)GetField<ContextMenuStrip>(next, "_menu").Items["carMenu"]!;
                choice.DropDownItems[0].PerformClick();
                Assert.Equal("Misket", new SettingsStore(path).Load().CarModel);
            });
        }
        finally { dir.Delete(true); }
    }

    private static readonly string[] CarModels = ["Misket", "Kivilcim"];
    private static readonly bool[] TiltModes = [false, true];

    [Fact]
    public void BothCarsPaintWithoutColorKeyFringesAtEveryHeading()
    {
        var dir = Directory.CreateTempSubdirectory("CarEdgeTest");
        try
        {
            RunOnSta(() =>
            {
                using var form = new PetForm(Path.Combine(dir.FullName, "settings.json"), dir.FullName, enableTrayIcon: false);
                var assets = GetField<AssetCatalog>(form, "_assets");
                var field = typeof(PetForm).GetField("_currentSprite", BindingFlags.NonPublic | BindingFlags.Instance)!;
                using var canvas = new Bitmap(100,100);
                using var g = Graphics.FromImage(canvas);
                using var args = new PaintEventArgs(g, new Rectangle(0,0,100,100));
                foreach (var model in CarModels)
                {
                    assets.SelectCar(model);
                    Assert.Equal(model, assets.CarModel);
                    for (int i=0; i<48; i++)
                    {
                        var sprite = assets.SpritePack.GetBitmapForHeading(i*7.5f);
                        field.SetValue(form, sprite);
                        foreach (var tilt in TiltModes)
                        {
                            g.ResetTransform();
                            if (tilt) { g.TranslateTransform(2.4f,1.3f); g.RotateTransform(5); g.ScaleTransform(.92f,.92f); }
                            InvokePrivate(form, "OnPaint", args);
                            int visible = 0;
                            for (int y=0;y<100;y++)
                            for (int x=0;x<100;x++)
                            {
                                var pixel = canvas.GetPixel(x,y);
                                if (pixel.ToArgb()==Color.Magenta.ToArgb()) continue;
                                visible++;
                                if (pixel.R>150 && pixel.B>150 && pixel.G<90)
                                    Assert.Fail($"Fringe at {model} {i} {x},{y}: {pixel}");
                            }
                            Assert.True(visible>600);
                        }
                    }
                }
            });
        }
        finally { dir.Delete(true); }
    }

    private sealed class ManualClock : ISimulationClock
    {
        public TimeSpan Elapsed { get; private set; }
        public DateTime LocalNow { get; private set; } = new(2026, 12, 17, 15, 0, 0);

        public void Advance(TimeSpan delta)
        {
            Elapsed += delta;
            LocalNow += delta;
        }
    }

    [Fact]
    public void PetFormMenuActionsTickPaintEscapeAndSettingsPersistenceWorkEndToEnd()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "DesktopCarUiTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            RunOnSta(() =>
            {
                var settingsPath = Path.Combine(tempDir, "settings.json");
                var logDir = Path.Combine(tempDir, "logs");
                var clock = new ManualClock();
                var cursor = new Point(500, 500);

                using var form = new PetForm(
                    settingsPath: settingsPath,
                    logDirectory: logDir,
                    isLeftMouseButtonDown: () => false,
                    cursorPositionProvider: () => cursor,
                    enableTrayIcon: false,
                    clock: clock);

                var sim = GetField<CarSimulation>(form, "_simulation");
                var pauseItem = GetField<ToolStripMenuItem>(form, "_pauseMenuItem");
                var muteItem = GetField<ToolStripMenuItem>(form, "_muteMenuItem");
                var fuelItem = GetField<ToolStripMenuItem>(form, "_fuelMenuItem");
                var actionsItem = GetField<ToolStripMenuItem>(form, "_actionsMenuItem");
                var relocateItem = GetField<ToolStripMenuItem>(form, "_relocateMenuItem");
                var calmItem = GetField<ToolStripMenuItem>(form, "_calmModeMenuItem");
                var shyItem = GetField<ToolStripMenuItem>(form, "_shyModeMenuItem");
                var curiousItem = GetField<ToolStripMenuItem>(form, "_curiousProfileMenuItem");
                var menu = GetField<ContextMenuStrip>(form, "_menu");

                sim.Start();

                // Tick loop advances simulation and updates UI without errors
                for (var i = 0; i < 10; i++)
                {
                    clock.Advance(CarSimulation.FixedStep);
                    InvokePrivate(form, "HandleTick", form, EventArgs.Empty);
                }

                // Paint onto an offscreen bitmap
                using (var bmp = new Bitmap(96, 96))
                using (var g = Graphics.FromImage(bmp))
                {
                    InvokePrivate(form, "OnPaint", new PaintEventArgs(g, new Rectangle(0, 0, 96, 96)));
                }

                // Pause / Resume toggle
                Assert.Equal("Pause", pauseItem.Text);
                InvokePrivate(form, "HandlePauseToggleClick", pauseItem, EventArgs.Empty);
                Assert.Equal("Resume", pauseItem.Text);
                clock.Advance(CarSimulation.FixedStep);
                InvokePrivate(form, "HandleTick", form, EventArgs.Empty);
                InvokePrivate(form, "HandlePauseToggleClick", pauseItem, EventArgs.Empty);
                Assert.Equal("Pause", pauseItem.Text);

                // Mute toggle persists settings via ApplyEffects
                InvokePrivate(form, "HandleMuteToggleClick", muteItem, EventArgs.Empty);
                clock.Advance(CarSimulation.FixedStep);
                InvokePrivate(form, "HandleTick", form, EventArgs.Empty);
                Assert.Equal("Unmute", muteItem.Text);
                Assert.True(File.Exists(settingsPath));

                // Behavior modes & personality profiles
                InvokePrivate(form, "HandleCalmModeClick", calmItem, EventArgs.Empty);
                InvokePrivate(form, "HandleShyModeClick", shyItem, EventArgs.Empty);
                InvokePrivate(form, "HandlePlayfulModeClick", form, EventArgs.Empty);
                InvokePrivate(form, "HandleAloofProfileClick", form, EventArgs.Empty);
                InvokePrivate(form, "HandleBalancedProfileClick", form, EventArgs.Empty);
                InvokePrivate(form, "HandlePlayfulProfileClick", form, EventArgs.Empty);
                InvokePrivate(form, "HandleClingyProfileClick", form, EventArgs.Empty);
                InvokePrivate(form, "HandleCuriousProfileClick", curiousItem, EventArgs.Empty);
                clock.Advance(CarSimulation.FixedStep);
                InvokePrivate(form, "HandleTick", form, EventArgs.Empty);
                Assert.True(curiousItem.Checked);

                // Movement commands
                InvokePrivate(form, "HandleSpeedUpActionClick", form, EventArgs.Empty);
                InvokePrivate(form, "HandleHalfCircleActionClick", form, EventArgs.Empty);
                InvokePrivate(form, "HandleFullCircleActionClick", form, EventArgs.Empty);
                InvokePrivate(form, "HandleFollowCursorActionClick", form, EventArgs.Empty);
                InvokePrivate(form, "HandleFleeCursorActionClick", form, EventArgs.Empty);
                InvokePrivate(form, "HandleResumeRoamingActionClick", form, EventArgs.Empty);
                InvokePrivate(form, "HandleRelocateClick", relocateItem, EventArgs.Empty);
                clock.Advance(CarSimulation.FixedStep);
                InvokePrivate(form, "HandleTick", form, EventArgs.Empty);

                // Fuel menu badge states: Low, Critical, SeekingCharge, Charging, Normal
                var baseSnap = sim.Snapshot;
                InvokePrivate(form, "UpdateFuelMenuText", baseSnap with { Fuel = 25.0, State = PetState.Roaming });
                Assert.Contains("(Low)", fuelItem.Text);
                InvokePrivate(form, "UpdateFuelMenuText", baseSnap with { Fuel = 8.0, State = PetState.Roaming });
                Assert.Contains("(Critical)", fuelItem.Text);
                InvokePrivate(form, "UpdateFuelMenuText", baseSnap with { Fuel = 8.0, State = PetState.SeekingCharge });
                Assert.Contains("(Seeking charger)", fuelItem.Text);
                InvokePrivate(form, "UpdateFuelMenuText", baseSnap with { Fuel = 50.0, State = PetState.Charging });
                Assert.Contains("(Charging)", fuelItem.Text);
                InvokePrivate(form, "UpdateFuelMenuText", baseSnap with { Fuel = 95.0, State = PetState.Roaming });
                Assert.Equal("Fuel: 95%", fuelItem.Text);

                // Movement menu disabling when CanAcceptMovementCommands is false
                InvokePrivate(form, "UpdateMovementMenuState", baseSnap with { CanAcceptMovementCommands = false });
                Assert.False(actionsItem.Enabled);
                Assert.False(relocateItem.Enabled);
                InvokePrivate(form, "UpdateMovementMenuState", baseSnap with { CanAcceptMovementCommands = true });
                Assert.True(actionsItem.Enabled);
                Assert.True(relocateItem.Enabled);

                // Menu closing by keyboard records debounce timestamp
                InvokePrivate(form, "HandleMenuClosing", menu,
                    new ToolStripDropDownClosingEventArgs(ToolStripDropDownCloseReason.Keyboard));

                // Manual target selection callback queues GoToPoint
                InvokePrivate(form, "HandleManualTargetSelected", new Point(600, 400));
                clock.Advance(CarSimulation.FixedStep);
                InvokePrivate(form, "HandleTick", form, EventArgs.Empty);
                Assert.Equal("GoToPoint", sim.Snapshot.CurrentAction);

                // EnsureTopmostWindows forced refresh
                InvokePrivate(form, "EnsureTopmostWindows", true);
            });
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void TargetSelectionFormSelectsPointCancelsOnRightClickAndEscapeAndCoversVirtualScreen()
    {
        RunOnSta(() =>
        {
            // Left click emits TargetSelected
            using (var form = new TargetSelectionForm())
            {
                Assert.Equal(SystemInformation.VirtualScreen, form.Bounds);
                Point? selected = null;
                var canceled = false;
                form.TargetSelected += p => selected = p;
                form.SelectionCanceled += () => canceled = true;

                InvokePrivate(form, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 100, 120, 0));
                Assert.NotNull(selected);
                Assert.False(canceled);
            }

            // Right click emits SelectionCanceled
            using (var form = new TargetSelectionForm())
            {
                var canceled = false;
                form.SelectionCanceled += () => canceled = true;
                InvokePrivate(form, "OnMouseDown", new MouseEventArgs(MouseButtons.Right, 1, 50, 50, 0));
                Assert.True(canceled);
            }

            // Escape key emits SelectionCanceled
            using (var form = new TargetSelectionForm())
            {
                var canceled = false;
                form.SelectionCanceled += () => canceled = true;
                InvokePrivate(form, "OnKeyDown", new KeyEventArgs(Keys.Escape));
                Assert.True(canceled);
            }
        });
    }

    [Fact]
    public void WindowsEnvironmentCachesWorkAreasHandlesNearestMonitorAndDisposesIdempotently()
    {
        var calls = 0;
        var currentAreas = new[]
        {
            new Rectangle(0, 0, 1920, 1040),
            new Rectangle(1920, 0, 1280, 680)
        };

        using var env = new WindowsEnvironment(
            () => IntPtr.Zero,
            () => IntPtr.Zero,
            () => IntPtr.Zero,
            screenWorkAreasProvider: () =>
            {
                calls++;
                return currentAreas;
            });

        // First call queries provider; second call within TTL hits cache
        var all1 = env.GetAllWorkAreas();
        var all2 = env.GetAllWorkAreas();
        Assert.Equal(2, all1.Count);
        Assert.Same(all1, all2);
        Assert.Equal(1, calls);

        // GetWorkArea inside Monitor 1, inside Monitor 2, and in dead zone (nearest Monitor 2)
        Assert.Equal(currentAreas[0], env.GetWorkArea(new Point(500, 500)));
        Assert.Equal(currentAreas[1], env.GetWorkArea(new Point(2200, 300)));
        Assert.Equal(currentAreas[1], env.GetWorkArea(new Point(2500, 900)));

        // Display change invalidation refreshes work areas immediately
        currentAreas = new[] { new Rectangle(0, 0, 1920, 1040) };
        env.InvalidateDisplayCache();
        var all3 = env.GetAllWorkAreas();
        Assert.Single(all3);
        Assert.Equal(2, calls);

        // Smoke-test real obstacle enumeration without crashing
        var obstacles = env.GetObstacles();
        Assert.NotNull(obstacles);

        // Idempotent dispose
        env.Dispose();
        env.Dispose();
    }

    [Fact]
    public void ProgramReportUnhandledExceptionWritesErrorLogToIsolatedDirectory()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "DesktopCarProgramLog_" + Guid.NewGuid().ToString("N"));
        try
        {
            Program.ReportUnhandledException("TestSource", new InvalidOperationException("simulated crash"), tempDir);
            var errorLog = Path.Combine(tempDir, "error_log.txt");
            Assert.True(File.Exists(errorLog));
            var content = File.ReadAllText(errorLog);
            Assert.Contains("TestSource", content);
            Assert.Contains("simulated crash", content);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void Audit05AssetCatalogSpritePackAndBubblePresenterDisposeIdempotently()
    {
        RunOnSta(() =>
        {
            var assets = new AssetCatalog();
            var presenter = new BubblePresenter(assets, () => { });

            presenter.Dispose();
            presenter.Dispose();

            assets.SpritePack.Dispose();
            assets.Dispose();
            assets.Dispose();
        });
    }
}

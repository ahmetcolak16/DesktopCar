using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using DesktopCar.Core;

namespace DesktopCar.Spike
{
    public sealed class PetForm : Form
    {
        private const int WmNchitTest = 0x0084;
        private const int HtTransparent = -1;
        private const int EscMenuToggleDebounceMs = 180;
        private const int SwpNoSize = 0x0001;
        private const int SwpNoMove = 0x0002;
        private const int SwpNoActivate = 0x0010;
        private const int SwpShowWindow = 0x0040;
        private const int SwpNoOwnerZOrder = 0x0200;
        private static readonly IntPtr HwndTopmost = new IntPtr(-1);
        private const double TopmostRefreshSeconds = 0.75;

        private readonly Timer _timer;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _actionsMenuItem;
        private readonly ToolStripMenuItem _relocateMenuItem;
        private readonly ToolStripMenuItem _pauseMenuItem;
        private readonly ToolStripMenuItem _muteMenuItem;
        private readonly ToolStripMenuItem _fuelMenuItem;
        private readonly ToolStripMenuItem _calmModeMenuItem;
        private readonly ToolStripMenuItem _playfulModeMenuItem;
        private readonly ToolStripMenuItem _shyModeMenuItem;
        private readonly ToolStripMenuItem _aloofProfileMenuItem;
        private readonly ToolStripMenuItem _balancedProfileMenuItem;
        private readonly ToolStripMenuItem _playfulProfileMenuItem;
        private readonly ToolStripMenuItem _clingyProfileMenuItem;
        private readonly ToolStripMenuItem _curiousProfileMenuItem;
        private TargetSelectionForm _targetSelectionForm;

        private readonly DragStateTracker _drag = new DragStateTracker();
        private readonly Func<bool> _isLeftMouseButtonDown;
        private readonly Func<Point> _cursorPositionProvider;
        private Bitmap _currentSprite;
        private Bitmap _lastPaintedSprite;
        private float _lastPaintedScale = -1f;
        private float _lastPaintedTilt = float.NaN;
        private PointF _lastPaintedOffset = new PointF(float.NaN, float.NaN);
        private PointF _lastPaintedJitter = new PointF(float.NaN, float.NaN);
        private TimeSpan? _lastEscToggleAt;
        private TimeSpan? _nextTopmostRefreshAt;
        private readonly Stopwatch _uiClock = Stopwatch.StartNew();
        private Region _carHitRegion;
        private readonly AssetCatalog _assets;
        private readonly SettingsStore _settings;
        private readonly SoundService _sound;
        private readonly LogService _logs;
        private readonly WindowsEnvironment _environment;
        private readonly CarSimulation _simulation;
        private readonly BubblePresenter _overlays;
        private readonly NotifyIcon _trayIcon;
        private readonly Icon _trayIconObject;
        private IntPtr _trayIconHandle;
        private bool _isPaused;
        private SimulationSnapshot _latestSnapshot;
        private int _lastFuelMenuPercent = -1;
        private int _lastFuelMenuBadge = -1;
        private SimulationSnapshot Snapshot => _latestSnapshot ?? _simulation.Snapshot;
        private bool _resourcesDisposed;
        private int CarVisualWidth => _assets.SpritePack.Width;
        private int CarVisualHeight => _assets.SpritePack.Height;

        public PetForm()
            : this(settingsPath: null, logDirectory: null, isLeftMouseButtonDown: null, cursorPositionProvider: null)
        {
        }

        internal PetForm(
            string settingsPath,
            string logDirectory,
            Func<bool> isLeftMouseButtonDown = null,
            Func<Point> cursorPositionProvider = null,
            bool enableTrayIcon = true,
            ISimulationClock clock = null)
        {
            _isLeftMouseButtonDown = isLeftMouseButtonDown ?? (() => (Control.MouseButtons & MouseButtons.Left) != 0);
            _cursorPositionProvider = cursorPositionProvider ?? (() => Cursor.Position);
            _timer = new Timer { Interval = 16 };
            _timer.Tick += HandleTick;
            _logs = new LogService(logDirectory);
            _settings = new SettingsStore(settingsPath: settingsPath, onError: msg => _logs.WriteError(msg));
            _assets = new AssetCatalog();
            foreach (var warning in _assets.LoadWarnings)
            {
                _logs.WriteError(warning);
            }

            _sound = new SoundService(_assets.SoundPaths, msg => _logs.WriteError(msg));
            _overlays = new BubblePresenter(_assets, () => EnsureTopmostWindows(true));

            var saved = _settings.Load();
            _assets.SelectCar(saved.CarModel);
            var mode = SettingsValidator.ParseBehaviorMode(saved.BehaviorMode);
            var profile = SettingsValidator.ParsePersonalityProfile(saved.PersonalityProfile);

            _environment = new WindowsEnvironment(
                () => SafeHandle(this),
                () => SafeHandle(_targetSelectionForm),
                () => SafeHandle(_overlays?.Window));

            _simulation = new CarSimulation(new SimulationOptions
            {
                CarSize = new Size(CarVisualWidth, CarVisualHeight),
                EmotionIcons = _assets.EmotionIcons,
                AvailableBubbleIcons = new HashSet<string>(_assets.BubbleIcons.Keys, StringComparer.OrdinalIgnoreCase),
                BehaviorMode = mode,
                PersonalityProfile = profile,
                IsMuted = saved.IsMuted
            }, ReadInput(), clock: clock, obstacles: _environment, screens: _environment);

            _menu = new ContextMenuStrip();
            _menu.Opening += HandleMenuOpening;
            _menu.Closing += HandleMenuClosing;
            _pauseMenuItem = new ToolStripMenuItem();
            _pauseMenuItem.Click += HandlePauseToggleClick;
            _muteMenuItem = new ToolStripMenuItem();
            _muteMenuItem.Click += HandleMuteToggleClick;
            _fuelMenuItem = new ToolStripMenuItem("Fuel: 100%");
            _fuelMenuItem.Enabled = false;
            _calmModeMenuItem = new ToolStripMenuItem("Calm", null, HandleCalmModeClick);
            _playfulModeMenuItem = new ToolStripMenuItem("Playful", null, HandlePlayfulModeClick);
            _shyModeMenuItem = new ToolStripMenuItem("Shy", null, HandleShyModeClick);
            _aloofProfileMenuItem = new ToolStripMenuItem("Aloof", null, HandleAloofProfileClick);
            _balancedProfileMenuItem = new ToolStripMenuItem("Balanced", null, HandleBalancedProfileClick);
            _playfulProfileMenuItem = new ToolStripMenuItem("Playful", null, HandlePlayfulProfileClick);
            _clingyProfileMenuItem = new ToolStripMenuItem("Clingy", null, HandleClingyProfileClick);
            _curiousProfileMenuItem = new ToolStripMenuItem("Curious", null, HandleCuriousProfileClick);

            _actionsMenuItem = new ToolStripMenuItem("Actions");
            _actionsMenuItem.DropDownItems.Add("Speed Up", null, HandleSpeedUpActionClick);
            _actionsMenuItem.DropDownItems.Add("Go There", null, HandleGoThereActionClick);
            _actionsMenuItem.DropDownItems.Add("Follow Cursor", null, HandleFollowCursorActionClick);
            _actionsMenuItem.DropDownItems.Add("Flee Cursor", null, HandleFleeCursorActionClick);
            _actionsMenuItem.DropDownItems.Add("Resume Roaming", null, HandleResumeRoamingActionClick);
            _actionsMenuItem.DropDownItems.Add("Half Circle", null, HandleHalfCircleActionClick);
            _actionsMenuItem.DropDownItems.Add("Full Circle", null, HandleFullCircleActionClick);

            var behaviorModeMenuItem = new ToolStripMenuItem("Behavior Mode");
            behaviorModeMenuItem.DropDownItems.Add(_calmModeMenuItem);
            behaviorModeMenuItem.DropDownItems.Add(_playfulModeMenuItem);
            behaviorModeMenuItem.DropDownItems.Add(_shyModeMenuItem);

            var personalityMenuItem = new ToolStripMenuItem("Personality Profile");
            personalityMenuItem.DropDownItems.Add(_aloofProfileMenuItem);
            personalityMenuItem.DropDownItems.Add(_balancedProfileMenuItem);
            personalityMenuItem.DropDownItems.Add(_playfulProfileMenuItem);
            personalityMenuItem.DropDownItems.Add(_clingyProfileMenuItem);
            personalityMenuItem.DropDownItems.Add(_curiousProfileMenuItem);

            _menu.Items.Add(_pauseMenuItem);
            _menu.Items.Add(_muteMenuItem);
            _menu.Items.Add(_fuelMenuItem);
            _relocateMenuItem = new ToolStripMenuItem("Relocate", null, HandleRelocateClick);
            _menu.Items.Add(_relocateMenuItem);
            _menu.Items.Add(_actionsMenuItem);
            var carMenu = new ToolStripMenuItem("Car") { Name = "carMenu" };
            var normal = new ToolStripMenuItem("Misket") { Checked = _assets.CarModel == "Misket" };
            var super = new ToolStripMenuItem("Kıvılcım") { Checked = !normal.Checked, Enabled = _assets.HasSupercar };
            void SelectModel(string model)
            {
                if (_resourcesDisposed || model == _assets.CarModel) return;
                _assets.SelectCar(model);
                normal.Checked = _assets.CarModel == "Misket";
                super.Checked = !normal.Checked;
                UpdateSpriteFacing(Snapshot);
                Invalidate();
                _settings.Save(Snapshot, _assets.CarModel);
            }
            normal.Click += (_, _) => SelectModel("Misket");
            super.Click += (_, _) => SelectModel("Kivilcim");
            carMenu.DropDownItems.Add(normal);
            carMenu.DropDownItems.Add(super);
            _menu.Items.Add(carMenu);
            _menu.Items.Add(behaviorModeMenuItem);
            _menu.Items.Add(personalityMenuItem);
            _menu.Items.Add("Quit", null, HandleQuitClick);
            _latestSnapshot = _simulation.Snapshot;
            UpdateMenuState(_latestSnapshot);

            if (enableTrayIcon)
            {
                try
                {
                    using var trayBitmap = new Bitmap(_assets.SpritePack.GetBitmapForHeading(0f), new Size(16, 16));
                    _trayIconHandle = trayBitmap.GetHicon();
                    _trayIconObject = Icon.FromHandle(_trayIconHandle);
                    _trayIcon = new NotifyIcon
                    {
                        Icon = _trayIconObject,
                        Text = "DesktopCar",
                        ContextMenuStrip = _menu,
                        Visible = true
                    };
                }
                catch (Exception ex)
                {
                    _logs.WriteError("Tray icon initialization skipped", ex);
                }
            }

            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(_assets.SpritePack.Width, _assets.SpritePack.Height);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);

            ApplyWindowLocationFromCarPosition(_latestSnapshot);
            UpdateSpriteFacing(_latestSnapshot);
        }

        internal static bool ShouldHandleEscapeKey(bool isFormFocused, bool isMenuVisible, bool isTargetSelectionActive)
            => (isFormFocused || isMenuVisible) && !isTargetSelectionActive;

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);

            if (m.Msg != WmNchitTest || _carHitRegion == null || _resourcesDisposed)
            {
                return;
            }

            var screenPoint = new Point(
                unchecked((short)((long)m.LParam & 0xffff)),
                unchecked((short)(((long)m.LParam >> 16) & 0xffff)));
            var clientPoint = PointToClient(screenPoint);
            if (!_carHitRegion.IsVisible(clientPoint))
            {
                m.Result = new IntPtr(HtTransparent);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            EnsureTopmostWindows(true);
            _simulation.Start();
            _latestSnapshot = _simulation.Snapshot;
            _timer.Start();
        }

        internal bool IsDraggingActive => _drag.IsDragging;

        internal void CancelActiveDrag()
        {
            _drag.CancelDrag();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.Button == MouseButtons.Left)
            {
                _drag.BeginDrag(_cursorPositionProvider(), Location);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (!_drag.TryUpdateDrag(_cursorPositionProvider(), _isLeftMouseButtonDown(), out var nextLocation))
            {
                return;
            }

            Location = nextLocation;
            _simulation.SetPosition(new PointF(Left, Top));
            _latestSnapshot = _simulation.Snapshot;
            _overlays.Update(_latestSnapshot);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            // Complete drag before base.OnMouseUp so a capture release during WinForms cleanup
            // cannot prematurely cancel a legitimate click or drag completion.
            if (e.Button == MouseButtons.Left && _drag.CompleteDrag(_cursorPositionProvider()))
            {
                SendCommand(SimulationCommandKind.ClickInteraction);
            }

            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);

            if (!Capture && _drag.IsDragging)
            {
                CancelActiveDrag();
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            CancelActiveDrag();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            CancelActiveDrag();
            base.OnFormClosing(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);

            if (e.Button == MouseButtons.Right)
            {
                CancelActiveDrag();
                _menu.Show(this, e.Location);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.Clear(TransparencyKey);
            if (_currentSprite == null || _resourcesDisposed)
            {
                return;
            }
            

            var snapshot = Snapshot;
            _lastPaintedSprite = _currentSprite;
            _lastPaintedScale = snapshot.VisualScale;
            _lastPaintedTilt = snapshot.VisualTiltDegrees;
            _lastPaintedOffset = snapshot.VisualDrawOffset;
            _lastPaintedJitter = snapshot.VisualJitter;

            var state = e.Graphics.Save();
            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.SmoothingMode = SmoothingMode.None;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            var centerX = CarVisualWidth / 2f;
            var centerY = CarVisualHeight / 2f;
            e.Graphics.TranslateTransform(
                centerX + snapshot.VisualDrawOffset.X + snapshot.VisualJitter.X,
                centerY + snapshot.VisualDrawOffset.Y + snapshot.VisualJitter.Y);
            e.Graphics.RotateTransform(snapshot.VisualTiltDegrees);
            e.Graphics.ScaleTransform(snapshot.VisualScale, snapshot.VisualScale);
            e.Graphics.TranslateTransform(-CarVisualWidth / 2f, -CarVisualHeight / 2f);
            e.Graphics.DrawImage(_currentSprite, new Rectangle(0, 0, CarVisualWidth, CarVisualHeight),
                0, 0, _currentSprite.Width, _currentSprite.Height, GraphicsUnit.Pixel);
            e.Graphics.Restore(state);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && ShouldHandleEscapeKey(ContainsFocus || Focused, _menu.Visible, _targetSelectionForm != null))
            {
                if (_lastEscToggleAt.HasValue && (_uiClock.Elapsed - _lastEscToggleAt.Value).TotalMilliseconds < EscMenuToggleDebounceMs)
                {
                    TraceEscMenu("esc ignored reason=debounced");
                    return true;
                }

                ToggleMenuVisibility();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static IntPtr SafeHandle(Form form)
            => form != null && !form.IsDisposed && form.IsHandleCreated ? form.Handle : IntPtr.Zero;

        private PointF GetCurrentCarCenter()
        {
            if (_simulation == null)
            {
                var area = Screen.PrimaryScreen?.WorkingArea ?? SystemInformation.VirtualScreen;
                return new PointF(area.Left + (area.Width / 2f), area.Top + (area.Height / 2f));
            }

            var pos = Snapshot.Position;
            return new PointF(pos.X + (CarVisualWidth / 2f), pos.Y + (CarVisualHeight / 2f));
        }

        private void ApplyWindowLocationFromCarPosition(SimulationSnapshot snapshot)
        {
            var nextX = (int)Math.Round(snapshot.Position.X);
            var nextY = (int)Math.Round(snapshot.Position.Y);
            if (Left != nextX || Top != nextY)
            {
                Location = new Point(nextX, nextY);
            }
        }

        private void EnsureTopmostWindows(bool force)
        {
            var now = _uiClock.Elapsed;
            if (!force && _nextTopmostRefreshAt.HasValue && now < _nextTopmostRefreshAt.Value)
            {
                return;
            }

            _nextTopmostRefreshAt = now + TimeSpan.FromSeconds(TopmostRefreshSeconds);
            if (IsHandleCreated)
            {
                WindowsEnvironment.SetWindowPos(Handle, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);
            }

            if (_overlays.Window != null && _overlays.Window.Visible && _overlays.Window.IsHandleCreated)
            {
                WindowsEnvironment.SetWindowPos(_overlays.Window.Handle, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow | SwpNoOwnerZOrder);
            }
        }

        private SimulationInput ReadInput()
        {
            var isMenuOpen = _menu != null && _menu.Visible;
            _drag.SyncWithInputState(_isLeftMouseButtonDown(), isMenuOpen);
            var center = Point.Round(GetCurrentCarCenter());
            var area = _environment != null
                ? _environment.GetWorkArea(center)
                : Screen.FromPoint(center).WorkingArea;
            return new SimulationInput(_cursorPositionProvider(), area, _isPaused, isMenuOpen, _drag.IsDragging);
        }

        private void HandleTick(object sender, EventArgs e)
        {
            var input = ReadInput();
            var snapshot = _simulation.Update(input);
            _latestSnapshot = snapshot;
            UpdateFuelMenuText(snapshot);
            UpdateMovementMenuState(snapshot);
            ApplyEffects(snapshot);
            _overlays.Update(snapshot);

            if (input.IsDragging || input.IsMenuOpen || input.IsPaused)
            {
                return;
            }

            ApplyWindowLocationFromCarPosition(snapshot);
            UpdateSpriteFacing(snapshot);
            EnsureTopmostWindows(false);

            if (!ReferenceEquals(_lastPaintedSprite, _currentSprite) ||
                _lastPaintedScale != snapshot.VisualScale ||
                _lastPaintedTilt != snapshot.VisualTiltDegrees ||
                _lastPaintedOffset != snapshot.VisualDrawOffset ||
                _lastPaintedJitter != snapshot.VisualJitter)
            {
                Invalidate();
            }
        }

        private void ApplyEffects(SimulationSnapshot snapshot)
        {
            var settingsChanged = false;
            foreach (var effect in _simulation.DrainEffects())
            {
                if (effect.Kind == SimulationEffectKind.Sound && SettingsValidator.TryParseSoundCue(effect.Value, out var cue)) _sound.PlaySoundCue(cue);
                else if (effect.Kind == SimulationEffectKind.Log) _logs.Write(effect);
                else if (effect.Kind == SimulationEffectKind.StopSound) _sound.Stop();
                else if (effect.Kind == SimulationEffectKind.SettingsChanged) settingsChanged = true;
            }

            if (settingsChanged)
            {
                UpdateMenuState(snapshot);
                _settings.Save(snapshot, _assets.CarModel);
            }
        }

        private void SendCommand(SimulationCommandKind kind, PointF target = default)
            => _simulation.Execute(new SimulationCommand(kind, target));

        private void HandleMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            CancelActiveDrag();
        }

        private void HandleMenuClosing(object sender, ToolStripDropDownClosingEventArgs e)
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.Keyboard)
            {
                _lastEscToggleAt = _uiClock.Elapsed;
                TraceEscMenu("menu closed by esc");
            }
        }

        private void HandlePauseToggleClick(object sender, EventArgs e)
        {
            _isPaused = !_isPaused;
            _simulation.SetPaused(_isPaused);
            _latestSnapshot = _simulation.Snapshot;
            UpdateMenuState(_latestSnapshot);
        }

        private void HandleMuteToggleClick(object sender, EventArgs e)
            => _simulation.ToggleMuted();

        private void HandleRelocateClick(object sender, EventArgs e) => SendCommand(SimulationCommandKind.Relocate);
        private void HandleSpeedUpActionClick(object sender, EventArgs e) => SendCommand(SimulationCommandKind.SpeedUp);
        private void HandleFollowCursorActionClick(object sender, EventArgs e) => SendCommand(SimulationCommandKind.FollowCursor);
        private void HandleFleeCursorActionClick(object sender, EventArgs e) => SendCommand(SimulationCommandKind.FleeCursor);
        private void HandleResumeRoamingActionClick(object sender, EventArgs e) => SendCommand(SimulationCommandKind.ResumeRoaming);
        private void HandleHalfCircleActionClick(object sender, EventArgs e) => SendCommand(SimulationCommandKind.HalfCircle);
        private void HandleFullCircleActionClick(object sender, EventArgs e) => SendCommand(SimulationCommandKind.FullCircle);

        private void HandleGoThereActionClick(object sender, EventArgs e)
        {
            SendCommand(SimulationCommandKind.BeginTargetSelection);
            BeginManualTargetSelection();
        }

        private void HandleCalmModeClick(object sender, EventArgs e) => ApplyBehaviorMode(BehaviorMode.Calm);
        private void HandlePlayfulModeClick(object sender, EventArgs e) => ApplyBehaviorMode(BehaviorMode.Playful);
        private void HandleShyModeClick(object sender, EventArgs e) => ApplyBehaviorMode(BehaviorMode.Shy);
        private void HandleAloofProfileClick(object sender, EventArgs e) => ApplyPersonalityProfile(PersonalityProfile.Aloof);
        private void HandleBalancedProfileClick(object sender, EventArgs e) => ApplyPersonalityProfile(PersonalityProfile.Balanced);
        private void HandlePlayfulProfileClick(object sender, EventArgs e) => ApplyPersonalityProfile(PersonalityProfile.Playful);
        private void HandleClingyProfileClick(object sender, EventArgs e) => ApplyPersonalityProfile(PersonalityProfile.Clingy);
        private void HandleCuriousProfileClick(object sender, EventArgs e) => ApplyPersonalityProfile(PersonalityProfile.Curious);
        private void HandleQuitClick(object sender, EventArgs e) => Close();

        private void ApplyBehaviorMode(BehaviorMode mode) => _simulation.SetBehaviorMode(mode);
        private void ApplyPersonalityProfile(PersonalityProfile profile) => _simulation.SetPersonalityProfile(profile);

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_resourcesDisposed)
            {
                _resourcesDisposed = true;
                CancelActiveDrag();
                _timer?.Stop();
                if (_timer != null)
                {
                    _timer.Tick -= HandleTick;
                    _timer.Dispose();
                }

                CloseAndDisposeTargetSelection();
                _environment?.Dispose();
                _sound?.Dispose();
                _overlays?.Dispose();
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                }

                _trayIconObject?.Dispose();
                if (_trayIconHandle != IntPtr.Zero)
                {
                    WindowsEnvironment.DestroyIcon(_trayIconHandle);
                    _trayIconHandle = IntPtr.Zero;
                }

                if (_menu != null)
                {
                    _menu.Opening -= HandleMenuOpening;
                    _menu.Closing -= HandleMenuClosing;
                    _menu.Dispose();
                }

                var oldHitRegion = _carHitRegion;
                _carHitRegion = null;
                var oldRegion = Region;
                Region = null;
                oldRegion?.Dispose();
                oldHitRegion?.Dispose();
                _assets?.Dispose();
                _logs?.Dispose();
            }

            base.Dispose(disposing);
        }

        private void UpdateMovementMenuState(SimulationSnapshot snapshot)
        {
            var enabled = snapshot.CanAcceptMovementCommands;
            if (_actionsMenuItem.Enabled != enabled)
            {
                _actionsMenuItem.Enabled = enabled;
            }

            if (_relocateMenuItem.Enabled != enabled)
            {
                _relocateMenuItem.Enabled = enabled;
            }

            if (!enabled)
            {
                CloseAndDisposeTargetSelection();
            }
        }

        private void UpdateMenuState(SimulationSnapshot snapshot)
        {
            UpdateMovementMenuState(snapshot);
            _pauseMenuItem.Text = _isPaused ? "Resume" : "Pause";
            _muteMenuItem.Text = snapshot.IsMuted ? "Unmute" : "Mute";
            UpdateFuelMenuText(snapshot);
            _calmModeMenuItem.Checked = snapshot.BehaviorMode == BehaviorMode.Calm;
            _playfulModeMenuItem.Checked = snapshot.BehaviorMode == BehaviorMode.Playful;
            _shyModeMenuItem.Checked = snapshot.BehaviorMode == BehaviorMode.Shy;
            _aloofProfileMenuItem.Checked = snapshot.PersonalityProfile == PersonalityProfile.Aloof;
            _balancedProfileMenuItem.Checked = snapshot.PersonalityProfile == PersonalityProfile.Balanced;
            _playfulProfileMenuItem.Checked = snapshot.PersonalityProfile == PersonalityProfile.Playful;
            _clingyProfileMenuItem.Checked = snapshot.PersonalityProfile == PersonalityProfile.Clingy;
            _curiousProfileMenuItem.Checked = snapshot.PersonalityProfile == PersonalityProfile.Curious;
        }

        private void UpdateFuelMenuText(SimulationSnapshot snapshot)
        {
            var fuelPercent = (int)Math.Round((snapshot.Fuel / SimulationConstants.MaxFuel) * 100.0);
            int badge;
            if (snapshot.State == PetState.Charging)
            {
                badge = 1;
            }
            else if (snapshot.State == PetState.SeekingCharge)
            {
                badge = 2;
            }
            else if (snapshot.Fuel <= SimulationConstants.CriticalFuelThreshold)
            {
                badge = 3;
            }
            else if (snapshot.Fuel <= SimulationConstants.LowFuelThreshold)
            {
                badge = 4;
            }
            else
            {
                badge = 0;
            }

            if (_lastFuelMenuPercent == fuelPercent && _lastFuelMenuBadge == badge)
            {
                return;
            }

            _lastFuelMenuPercent = fuelPercent;
            _lastFuelMenuBadge = badge;
            var suffix = badge switch
            {
                1 => " (Charging)",
                2 => " (Seeking charger)",
                3 => " (Critical)",
                4 => " (Low)",
                _ => string.Empty
            };

            var text = string.Format(CultureInfo.InvariantCulture, "Fuel: {0}%{1}", fuelPercent, suffix);
            if (!string.Equals(_fuelMenuItem.Text, text, StringComparison.Ordinal))
            {
                _fuelMenuItem.Text = text;
            }
        }

        private void UpdateSpriteFacing(SimulationSnapshot snapshot)
        {
            var sprite = _assets.SpritePack.GetBitmapForHeading(snapshot.VisualHeading);
            if (!ReferenceEquals(_currentSprite, sprite))
            {
                _currentSprite = sprite;
                UpdateWindowRegion(snapshot.VisualHeading);
            }
        }

        private void UpdateWindowRegion(float visualHeading)
        {
            if (_currentSprite == null)
            {
                return;
            }

            // Allocate and assign the new region before disposing the previous handle
            // so WinForms never accesses a freed HRGN during paint or hit-testing.
            var newHitRegion = _assets.SpritePack.GetRegionForHeading(visualHeading);
            var newWindowRegion = newHitRegion.Clone();
            var oldRegion = Region;
            var oldHitRegion = _carHitRegion;

            _carHitRegion = newHitRegion;
            Region = newWindowRegion;

            oldRegion?.Dispose();
            oldHitRegion?.Dispose();
        }

        private void ToggleMenuVisibility()
        {
            if (_targetSelectionForm != null)
            {
                TraceEscMenu("esc ignored reason=target-selection-active");
                return;
            }

            if (_menu.Visible)
            {
                _lastEscToggleAt = _uiClock.Elapsed;
                _menu.Close();
                TraceEscMenu("menu closed by esc");
                return;
            }

            var anchor = new Point(
                Math.Max(6, Math.Min(Width - 6, Width / 2)),
                Math.Max(6, Math.Min(Height - 6, Height / 2)));
            _lastEscToggleAt = _uiClock.Elapsed;
            _menu.Show(this, anchor);
            TraceEscMenu("menu opened by esc");
        }

        private void BeginManualTargetSelection()
        {
            if (!Snapshot.CanAcceptMovementCommands) return;
            if (_targetSelectionForm != null)
            {
                _targetSelectionForm.Activate();
                return;
            }

            var selectionForm = new TargetSelectionForm();
            _targetSelectionForm = selectionForm;
            selectionForm.TargetSelected += HandleManualTargetSelected;
            selectionForm.FormClosed += HandleTargetSelectionFormClosed;
            selectionForm.Show();
            selectionForm.Activate();
        }

        private void HandleManualTargetSelected(Point screenPoint) => SendCommand(SimulationCommandKind.GoToPoint, screenPoint);

        private void HandleTargetSelectionFormClosed(object sender, FormClosedEventArgs e)
        {
            CloseAndDisposeTargetSelection(closeForm: false);
        }

        private void CloseAndDisposeTargetSelection(bool closeForm = true)
        {
            var form = _targetSelectionForm;
            if (form == null)
            {
                return;
            }

            _targetSelectionForm = null;
            form.TargetSelected -= HandleManualTargetSelected;
            form.FormClosed -= HandleTargetSelectionFormClosed;
            if (closeForm && !form.IsDisposed)
            {
                form.Close();
            }

            if (!form.IsDisposed)
            {
                form.Dispose();
            }
        }

        private void TraceEscMenu(string message) => _logs.Write(new SimulationEffect(SimulationEffectKind.Log, message, "EscMenu", DateTime.Now));
    }
}

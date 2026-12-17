# DesktopCar Architecture

## Overview

DesktopCar separates deterministic simulation logic from Windows desktop hosting across four projects:

| Project | Target Framework | Responsibility |
|---|---|---|
| `DesktopCar.Core` | `net10.0` | Fixed-step (`16 ms`) simulation engine, centralized behavior ownership, movement physics, multi-monitor navigation, obstacle steering, fuel/charging rules, action scheduling, and effect emission. Zero dependencies on WinForms, Win32, GDI+, audio, or file I/O. |
| `DesktopCar.Spike` | `net10.0-windows` (`x64`) | Windows Forms host window (`PetForm`), drag lifecycle tracker, click-through bubble overlay, virtual-screen target picker, Win32 obstacle & cached display provider, sprite/bubble/charge asset catalog with color-key edge preparation, cached WAV audio playback, atomic JSON settings persistence, and bounded async file logging. |
| `DesktopCar.Core.Tests` | `net10.0` | 165 unit, integration, regression, multi-monitor, and golden-trace determinism tests. |
| `DesktopCar.Spike.Tests` | `net10.0-windows` (`x64`) | 88 drag-lifecycle, settings migration, strict enum validation, concurrent log-shutdown, display/obstacle filter, asset/color-key, audio PCM, and STA WinForms tests. |

## Component Diagram

```mermaid
flowchart TB
    subgraph UI["DesktopCar.Spike (Windows Forms / Win32 Host)"]
        PF["PetForm (16ms Timer, Rendering, Context Menu, Tray)"]
        DT["DragStateTracker"]
        TSF["TargetSelectionForm (VirtualScreen Picker)"]
        BP["BubblePresenter"]
        BOF["BubbleOverlayForm (WS_EX_TRANSPARENT)"]
        AC["AssetCatalog"]
        SCP["SpriteCarPack (48 Angles + Binary Alpha Prep)"]
        SND["SoundService (Preloaded MemoryStream WAVs)"]
        SS["SettingsStore & SettingsValidator"]
        LS["LogService (2048 Queue, 2MB Rotation)"]
        WE["WindowsEnvironment (EnumWindows + 500ms Screen Cache)"]
    end

    subgraph CORE["DesktopCar.Core (Platform-Independent Engine)"]
        SIM["CarSimulation (Fixed-Step Loop + Cached Snapshot)"]
        BC["BehaviorCoordinator (Single State Writer)"]
        AS["ActionScheduler (MaxQueuedActions = 16)"]
        BCTL["BehaviorController (Modes, Personalities, Moods)"]
        MCTL["MotionController (Steering & Avoidance)"]
        WAN["WorkAreaNavigator (BFS Multi-Monitor Bridges)"]
        FCTL["FuelController (Drain, SeekingCharge, Charging)"]
        PCTL["PresentationController (Bubbles, Sounds, Logs)"]
    end

    PF --> DT
    PF --> TSF
    PF -->|"SimulationInput + Commands"| SIM
    WE -->|"IObstacleProvider / IWorkAreaProvider"| SIM
    SIM --> BC
    SIM --> AS
    SIM --> BCTL
    SIM --> MCTL
    MCTL --> WAN
    SIM --> FCTL
    SIM --> PCTL
    SIM -->|"Cached SimulationSnapshot"| PF
    SIM -->|"DrainEffects()"| PF
    PF --> BP --> BOF
    PF --> AC --> SCP
    PF --> SND
    PF --> SS
    PF --> LS
```

## Centralized State Ownership (`BehaviorCoordinator`)

`BehaviorCoordinator` is the **single writer** for `PetState`, `ReactionKind`, `InteractionState`, targeted-action flags, and the charging lock. Controllers read state and request transitions through policy-enforced entry points.

| Priority | `BehaviorOwner` | Policy |
|---:|---|---|
| 1 | `Charging` | Preempts all behaviors at critical fuel (`<= 10%`); movement commands are rejected until fuel reaches `>= 95%`. |
| 2 | `UserCommand` | Preempts `AutomaticPanic` and `Autonomous`; rejected during `Charging`. |
| 3 | `AutomaticPanic` | Preempts `Autonomous` only; cannot interrupt `UserCommand` or `Charging`. |
| 4 | `Autonomous` | Roaming, idling, cursor observation, boredom sequences, and cursor interaction cycles. |

## Fixed-Step Simulation Loop

```mermaid
sequenceDiagram
    participant Timer as WinForms Timer (16ms)
    participant PF as PetForm
    participant SIM as CarSimulation
    participant CORE as Controllers (Fuel/Action/Behavior/Motion/Presentation)

    Timer->>PF: HandleTick()
    PF->>SIM: Update(SimulationInput)
    loop While accumulator >= 16ms (max 16 steps; gap > 250ms discarded)
        SIM->>CORE: BeginStep + DrainPendingRequests (max 64)
        SIM->>CORE: FuelController.Update (always active)
        alt Not Dragging, MenuOpen, or Paused
            SIM->>CORE: ActionScheduler -> BehaviorController -> MotionController -> PresentationController
        end
    end
    SIM-->>PF: Cached immutable SimulationSnapshot
    PF->>SIM: DrainEffects()
    PF->>PF: Update fuel/movement menus, BubblePresenter, Window location, Sprite facing, dirty Invalidate
```

## Multi-Monitor Routing (`WorkAreaNavigator`)

- `IWorkAreaProvider.GetAllWorkAreas()` returns a cached `Rectangle[]` from `WindowsEnvironment` (`500 ms` TTL, immediately invalidated by `SystemEvents.DisplaySettingsChanged` and `SystemEvents.PowerModeChanged` on `Resume`).
- `WorkAreaNavigator` calculates each monitor's valid car top-left `InnerBounds` (applying `EdgePadding`) and constructs `MonitorBridge` corridors across horizontally or vertically adjacent monitor seams (supporting taskbar gaps up to `120 px`, negative screen coordinates, and mixed resolutions).
- Cross-monitor `GoToPoint` and `FollowCursor` commands resolve their target against the destination monitor's working area. When direct travel would cross an L-shaped dead zone or multiple monitors, BFS finds the shortest monitor hop chain and computes an alignment waypoint through the bridge corridor while suppressing edge repulsion along the active seam.
- Unreachable island monitors clamp to the nearest reachable monitor; disconnected monitors pull targets and positions immediately onto the nearest surviving display.

## Asset Loading, Transparency & Edge-Fix Pipeline

- `AssetCatalog` loads `Misket` (`assets/cars/sport/00.png`..`47.png`), `Kıvılcım` (`assets/cars/supercar/00.png`..`47.png`), 32 custom `32×32` emotion bubbles (`assets/bubbles/`), 7 `16×16` charge icons (`assets/charge/`), and 4 Retro WAV sound paths (`assets/sounds/`). Missing or corrupt bubble/charge files degrade safely with programmatic fallbacks and warnings.
- `SpriteCarPack.Load` preserves the original antialiased Blender PNGs on disk while applying `PrepareColorKeyPixels` in memory (`alpha < 128 ? 0 : 0xFF`). Paired with `InterpolationMode.NearestNeighbor` and `SmoothingMode.None` in `PetForm.OnPaint`, this eliminates magenta (`#FF00FF`) color-key fringes on WinForms `TransparencyKey` layered windows.
- `BubbleOverlayForm` uses `WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` for click-through overlays, draws `32×32` bubbles unscaled (`DrawImageUnscaled`) at native size, and only calls `Invalidate()` when bitmap, size, or visibility changes.

## Audio, Settings, and Logging Subsystems

- **Audio (`SoundService`):** Preloads all 4 WAV cues (`Click`, `Curious`, `Idle`, `Panic`) into `MemoryStream`-backed `SoundPlayer` instances; playback errors log safely without crashing and `IsMuted` suppresses cues cleanly.
- **Settings (`SettingsStore` + `SettingsValidator`):** Persists `CarModel`, `IsMuted`, `BehaviorMode`, and `PersonalityProfile` atomically via temp-file + `File.Move(..., overwrite: true)` to `%LOCALAPPDATA%\DesktopCar\settings.json`, migrating an existing legacy `car-settings.json` once without deleting it. All enum strings require both `Enum.TryParse` and `Enum.IsDefined`; unknown `CarModel` values fall back to `"Misket"`.
- **Logging (`LogService`):** Asynchronous background writer backed by a bounded `BlockingCollection` (`2048` entries) with `2 MB` file rotation (`.1` archive). Disposal uses shared reference-counted ownership (`_queueOwners = 2`) plus `CancellationTokenSource` on join timeout (`2 s`), preventing `ObjectDisposedException` on slow disks while tracking `DroppedCount`.

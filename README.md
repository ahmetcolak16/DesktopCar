# DesktopCar

[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![Turkish README](https://img.shields.io/badge/README-T%C3%BCrk%C3%A7e-blue)](README.tr.md)

[![.NET CI](https://github.com/ahmetcolak16/DesktopCar/actions/workflows/dotnet-ci.yml/badge.svg)](https://github.com/ahmetcolak16/DesktopCar/actions/workflows/dotnet-ci.yml)
[![Release](https://img.shields.io/github/v/release/ahmetcolak16/DesktopCar)](https://github.com/ahmetcolak16/DesktopCar/releases/latest)

![DesktopCar Portfolio Preview](docs/images/preview-banner.png)

> **Visual Note:** The desktop scene above is an **asset composition mockup** built from the real shipped sprites, emotion bubbles, and charging icons on a synthetic background — not a live OS screenshot.

---

## 1. Project Overview

**DesktopCar** is a deterministic Windows desktop pet simulation written in **C#** on **.NET 10** and **Windows Forms** with **zero third-party runtime dependencies**. An animated 3D-rendered vehicle (**Misket** or **Kıvılcım**) roams autonomously across single- and multi-monitor desktops, reacts to cursor movement, navigates around open application windows, manages a fuel and charging cycle, expresses internal moods through a click-through 32×32 pixel-art emotion bubble overlay, and responds to interactive user commands and synthesized retro audio cues.

The project is engineered around a strict separation between a platform-independent simulation core (`DesktopCar.Core`, `net10.0`) and a thin Windows Forms / Win32 host (`DesktopCar.Spike`, `net10.0-windows` x64), verified by **253 automated unit, integration, regression, and STA UI tests** and deterministic golden-trace fixtures.

---

## 2. Installation

**[Download the latest DesktopCar release](https://github.com/ahmetcolak16/DesktopCar/releases/latest)**

### Option A — Prebuilt Windows x64 Packages

| Package | Requirements |
|---|---|
| `DesktopCar-Final-Windows-x64.zip` | [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) |
| `DesktopCar-Final-Windows-x64-Standalone.zip` | No separate runtime installation required |

Both packages target Windows 10/11 x64. Choose the standalone package if you do not have the required runtime installed.

1. Download your preferred ZIP package from the release Assets section.
2. Extract the entire archive into a folder.
3. Launch `DesktopCar.Spike.exe`.
4. Right-click the car to access its controls and settings.

### Windows SmartScreen Notice

> [!NOTE]
> DesktopCar is currently distributed without a digital code-signing certificate. Windows SmartScreen may display a warning when launching the application for the first time.

Download only from the official GitHub Releases page. Compare the SHA-256 checksum of the downloaded ZIP with the checksum shown for that asset on GitHub.

For example, run PowerShell in the folder containing the standalone ZIP:

```powershell
Get-FileHash -LiteralPath '.\DesktopCar-Final-Windows-x64-Standalone.zip' -Algorithm SHA256
```

For the framework-dependent package, substitute its filename. A matching checksum confirms file integrity, not application safety. If the checksum differs, do not run the file. If you trust the verified download, you may select **More info → Run anyway** when that option is available. Disabling Windows Defender or other security features is not required.

### Option B — From Source

Prerequisites: Windows 10 or 11 (x64) and the [.NET 10 SDK](https://dotnet.microsoft.com/). Follow the build instructions below.

---

## 3. Screenshots and Demo

### Custom 3D Vehicles — Misket & Kıvılcım

![Misket and Kivilcim 48-Angle Comparison](docs/images/cars-comparison.png)

### 32 Custom Pixel-Art Emotion Bubbles (32×32 Binary Alpha)

![32 Custom Pixel-Art Emotion Bubbles](docs/images/emotion-bubbles.png)

### Simulated Desktop Composition (Asset Preview Mockup)

![Simulated Desktop Composition Mockup](docs/images/desktop-mockup.png)

*No live desktop video/GIF is bundled in this repository; remaining live interactive desktop validation requirements are documented under [Known Limitations](docs/known-limitations.md).*

---

## 4. Key Features

- **Two Switchable Custom Vehicles:** Switch at runtime between **Misket** (compact turquoise hatchback, default) and **Kıvılcım** (low-slung red sports coupe) via the context menu (`Car -> Misket / Kıvılcım`), with the selection persisted locally across restarts.
- **Deterministic Behavioral State Machine:** Rule-based, fixed-step (`16 ms`) simulation engine — no machine learning or opaque models — with 3 behavior modes (`Calm`, `Playful`, `Shy`), 5 personality profiles (`Aloof`, `Balanced`, `Playful`, `Clingy`, `Curious`), 3 dynamic moods (`Calm`, `Curious`, `Skittish`), and multi-stage cursor interaction states (`Passive`, `SeekAttention`, `SoftDisengage`, `Sulking`, `ReEngage`, `Rewarded`).
- **Centralized State Ownership:** `BehaviorCoordinator` enforces a 4-tier priority hierarchy (`Charging > UserCommand > AutomaticPanic > Autonomous`).
- **Fuel & Charging Mechanics:** Continuous fuel burn during movement and idling; critical fuel (`<= 10%`) locks out movement commands, steers to a safe charge position (`SeekingCharge -> Charging`), and displays 7-stage charging indicators until fuel recovers (`>= 95%`).
- **Multi-Monitor Navigation:** `WorkAreaNavigator` models per-monitor working areas, builds valid bridge corridors across monitor seams (handling taskbar gaps up to `120 px`, negative coordinates, mixed resolutions, and L-shaped dead zones), and routes cross-monitor `GoToPoint` and `FollowCursor` paths via BFS.
- **Window Obstacle Avoidance:** Enumerates visible, non-cloaked top-level desktop windows via Win32 (`EnumWindows`, `GetWindowRect`, `DwmGetWindowAttribute`) and steers around them during targeted movement.
- **Interactive Controls:** Left-click drag-and-drop (with capture-loss / `Alt+Tab` / menu-open recovery), short left-click startled flee dash, right-click / tray / `Esc` menu, virtual-screen `Go There` target picker, `Speed Up`, `Follow Cursor`, `Flee Cursor`, `Half Circle`, `Full Circle`, `Resume Roaming`, `Relocate`, `Pause/Resume`, and `Mute/Unmute`.
- **Edge-Clean Transparency:** Runtime binary alpha thresholding (`SpriteCarPack.PrepareColorKeyPixels`) plus nearest-neighbor blitting prevents WinForms `TransparencyKey` magenta halos across all 48 angles of both cars and all 32 emotion bubbles.
- **Resilient Local Persistence & Logging:** Atomic JSON settings storage in `%LOCALAPPDATA%\DesktopCar\settings.json` (with non-destructive migration from legacy `car-settings.json`, strict `Enum.TryParse` + `Enum.IsDefined` validation) and bounded-queue (`2048` entries, `2 MB` rotation) asynchronous file logging with race-free shutdown.

---

## 5. Architecture

`DesktopCar.Core` contains zero references to Windows Forms, Win32 APIs, file I/O, GDI+, or audio playback, enabling fast headless testing and deterministic replay. `DesktopCar.Spike` supplies platform adapters (`WindowsEnvironment`, `AssetCatalog`, `SoundService`, `SettingsStore`, `LogService`) and renders immutable `SimulationSnapshot` outputs produced once per `16 ms` tick.

```mermaid
flowchart LR
    subgraph Spike["DesktopCar.Spike (net10.0-windows x64)"]
        PF["PetForm (WinForms Host & 16ms Timer)"]
        DT["DragStateTracker"]
        TSF["TargetSelectionForm"]
        BP["BubblePresenter & BubbleOverlayForm"]
        WE["WindowsEnvironment (Win32 / Display Cache)"]
        SS["SettingsStore & SettingsValidator"]
        LS["LogService (Bounded Async Writer)"]
        SND["SoundService (Cached PCM WAV)"]
        AC["AssetCatalog & SpriteCarPack"]
    end

    subgraph Core["DesktopCar.Core (net10.0)"]
        SIM["CarSimulation (16ms Fixed-Step + Snapshot Cache)"]
        BC["BehaviorCoordinator (Single State Writer)"]
        BCTL["BehaviorController"]
        MCTL["MotionController & WorkAreaNavigator"]
        FCTL["FuelController"]
        AS["ActionScheduler (Bounded Queue)"]
        PCTL["PresentationController"]
    end

    PF --> DT
    PF --> TSF
    PF -->|"SimulationInput & Commands"| SIM
    WE -->|"IObstacleProvider / IWorkAreaProvider"| SIM
    SIM --> BC
    SIM --> AS
    SIM --> BCTL
    SIM --> MCTL
    SIM --> FCTL
    SIM --> PCTL
    SIM -->|"Immutable SimulationSnapshot"| PF
    SIM -->|"DrainEffects()"| PF
    PF --> BP
    PF --> SS
    PF --> LS
    PF --> SND
    PF --> AC
```

Full architectural breakdown: [docs/architecture.md](docs/architecture.md).

---

## 6. Technology Stack

| Layer | Technology | Notes |
|---|---|---|
| Language & Runtime | C# / .NET 10 (`net10.0`, `net10.0-windows`) | Verified on .NET SDK `10.0.202` / Runtime `10.0.6` |
| Desktop UI & OS Interop | Windows Forms, GDI+, Win32 P/Invoke (`user32.dll`, `dwmapi.dll`) | Windows x64 only |
| Runtime Dependencies | **0 third-party NuGet packages** | Pure .NET BCL in both `Core` and `Spike` |
| Testing & Coverage | xUnit `2.9.2`, `Microsoft.NET.Test.Sdk` `17.12.0`, `coverlet.collector` `10.1.1` | Test projects only |
| Asset Tooling (Offline) | Python 3, NumPy, SciPy, Pillow, Blender 4.5.18 (Cycles) | Reproducible scripts in `tools/asset-generation/` |

---

## 7. Behavior and Simulation System

DesktopCar's autonomous life is driven entirely by a **deterministic, rule-based state machine and priority coordinator** (no ML/AI inference at runtime):

1. **Fixed-Step Clock:** `CarSimulation` advances exclusively in `16 ms` steps (`MaximumAcceptedGap = 250 ms` to absorb OS sleep/resume cleanly; `MaximumStepsPerUpdate = 16`).
2. **Step Execution Order:**
   - Invalidate per-step work-area cache and call `BehaviorCoordinator.BeginStep`.
   - Drain bounded pending user requests (`MaxPendingRequests = 64`).
   - Step `FuelController` (active even while paused, dragging, or menu open).
   - Skip motion if `IsDragging || IsMenuOpen || IsPaused`.
   - Advance `ActionScheduler` (`MaxQueuedActions = 16`).
   - Evaluate dynamic mood and cursor interaction states (`BehaviorController`).
   - Run autonomous state transitions and steering (`MotionController` + `WorkAreaNavigator`).
   - Expire emotion bubbles, update visual polish, and queue audio/log effects (`PresentationController`).
3. **Priority Lockout:** When fuel drops to `<= 10%`, `BehaviorOwner.Charging` preempts every other behavior until fuel reaches `>= 95%`. User commands preempt `AutomaticPanic` and `Autonomous`, while `AutomaticPanic` preempts `Autonomous` only.

---

## 8. Custom Cars and Assets

The repository ships **135 PNG** images and **4 WAV** audio files — all legacy unverified cars, bubbles, and sounds have been replaced:

- **Misket & Kıvılcım (96 PNGs):** Procedurally constructed glTF 2.0 meshes (`Misket.glb`, `Kivilcim.glb`) generated by `tools/asset-generation/cars/generate_cars_glb.py` and rendered across 48 yaw angles (`7.5°` increments) in Blender Cycles (`100×100` RGBA).
- **32 Emotion Bubbles (32 PNGs):** Drawn pixel-by-pixel at `32×32` RGBA with strict binary alpha (`0`/`255`) and zero `#FF00FF` via `tools/asset-generation/bubbles/generate_bubbles.py`.
- **4 Sound Effects (4 WAVs):** Mathematically synthesized from scratch (`click.wav`, `curious.wav`, `idle.wav`, `panic.wav`, 44.1 kHz, 16-bit Mono PCM, peak `<= -5.0 dBFS`, 0 clipped samples) from the custom **Retro** collection via `tools/asset-generation/sounds/generate_sounds.py` (seed `20261217`).
- **7 Charging Stage Icons (7 PNGs):** Original `16×16` RGBA pixel-art battery bars (`charge_0.png`..`charge_6.png`) hand-drawn directly by the project author with no external images (no generation script by design).

All deterministic pipelines (`.glb` meshes, 32 bubbles, 4 Retro WAVs) were re-executed and verified by exact SHA256 hash match. See [ASSET_PROVENANCE.md](ASSET_PROVENANCE.md) and [docs/asset-generation.md](docs/asset-generation.md).

---

## 9. Build from Source

From the repository root:

```powershell
dotnet restore DesktopCar.slnx
dotnet build DesktopCar.slnx -c Debug
dotnet build DesktopCar.slnx -c Release
```

Run with .NET code analyzers enabled (verified **0 warnings, 0 errors**):

```powershell
dotnet build DesktopCar.slnx -c Release -p:EnableNETAnalyzers=true -p:AnalysisLevel=latest-recommended --no-incremental
```

Launch the desktop application:

```powershell
dotnet run --project src/DesktopCar.Spike/DesktopCar.Spike.csproj -c Release
```

### Quick Usage Reference

- **Move manually:** Left-click and drag the car anywhere across monitors.
- **Startle interaction:** Short left-click on the car to trigger a quick flee dash.
- **Open menu:** Right-click the car, click the system tray icon, or press `Esc` while the car window is focused.
- **Switch car:** Right-click -> `Car` -> `Misket` (default) or `Kıvılcım`.
- **Send to point:** Right-click -> `Actions` -> `Go There`, then left-click on any monitor (right-click or `Esc` to cancel).

---

## 10. Running Tests

```powershell
# Run full suite in Release
dotnet test DesktopCar.slnx -c Release

# Run full suite in Debug with XPlat Cobertura code coverage
dotnet test DesktopCar.slnx -c Debug --collect:"XPlat Code Coverage" --results-directory TestResults
```

### Verified Test & Coverage Summary

- **GitHub Actions CI:** The initial release commit completed the [.NET CI workflow successfully](https://github.com/ahmetcolak16/DesktopCar/actions/runs/50144687296).

- **Automated Tests:** **253 / 253 passed** across 3 consecutive Release runs (`165` in `DesktopCar.Core.Tests`, `88` in `DesktopCar.Spike.Tests`, `0` failed, `0` skipped).
- **Golden Trace Determinism:** `legacy-seed42.json` (`SHA256: 5D3034E12E7A6758A2CFEA803EC1DAE921BF01759FF26E986E7A45BE4FE10700`) and `normalized-angle-seed42.json` preserved unmodified and passing.
- **Deduplicated Debug Code Coverage:**

| Assembly | Line Coverage | Branch Coverage |
|---|---:|---:|
| `DesktopCar.Core` | **94.03%** (`3,669 / 3,902`) | **86.78%** (`1,425 / 1,642`) |
| `DesktopCar.Spike` | **81.72%** (`1,533 / 1,876`) | **69.65%** (`475 / 682`) |
| **Combined (deduplicated)** | **90.03%** (`5,202 / 5,778`) | **81.76%** (`1,900 / 2,324`) |

See [docs/testing.md](docs/testing.md) for per-class coverage and testing methodology.

---

## 11. Performance

Measured in `Release` on Windows x64 (`.NET 10.0.6`), `100,000` fixed `16 ms` steps per run (`50,000` warmup, `5` runs, seed `42`):

| Workload | Baseline (Before PERF-01) | Final Build (Verified) | Improvement |
|---|---:|---:|---:|
| Simulated `PetForm` tick pattern — Mean time (100k ticks) | `279.99 ms` (`2.800 µs/tick`) | **`140.39 ms`** (`1.404 µs/tick`) | **-49.86%** |
| Simulated `PetForm` tick pattern — P95 latency | `4.900 µs/tick` | **`2.600 µs/tick`** | **-46.94%** |
| Simulated `PetForm` tick pattern — Allocations | `187.61 MB` (`1,876.08 B/tick`) | **`14.77 MB`** (`147.67 B/tick`) | **-92.13%** |
| Simulated `PetForm` tick pattern — Gen0 / Gen1 / Gen2 GCs | `29.0 / 0.0 / 0.0` | **`2.0 / 0.0 / 0.0`** | **-93.10% Gen0** |
| Headless `CarSimulation.Update` — Steady-state (Runs 3–5) | `150.56 ms` (Run 5) | `138.39–148.52 ms` (`150.11 B/step`) | Preserved (checksum `122531318.05`) |
| Asset + Sound Init (`AssetCatalog` + `SoundService`, x64) | — | Cold `1,716.08 ms` / Warm **`142.21 ms`** | Working set `45.22 MB` |

Live desktop DWM/GDI+ frame profiling was not performed in this headless environment; see [docs/performance.md](docs/performance.md) for complete per-run data and measurement boundaries.

---

## 12. Privacy

DesktopCar is **100% offline and local-only**:

- **Zero Network Traffic:** The application contains no HTTP clients, sockets, analytics, telemetry, or update checks.
- **Cursor Position:** `Cursor.Position` is sampled in memory to drive local pet reactions (`FollowCursor`, `FleeCursor`, hover, drag) and is never transmitted off the device.
- **Window Enumeration:** Win32 `EnumWindows`, `GetWindowRect`, `DwmGetWindowAttribute`, and `GetClassNameW` are used exclusively to compute bounding-box obstacles for visible top-level windows and exclude system shells (`Progman`, `Shell_TrayWnd`, etc.). DesktopCar **never** reads window titles (`GetWindowText`), window contents, screenshots, clipboard data, or keystrokes.
- **Local Storage Only:**
  - User preferences are written atomically to `%LOCALAPPDATA%\DesktopCar\settings.json` (`CarModel`, `IsMuted`, `BehaviorMode`, `PersonalityProfile`).
  - Diagnostic simulation logs (including local coordinates and Win32 window class names during avoidance/cursor behavior) are written locally to `%LOCALAPPDATA%\DesktopCar\logs\` with `2 MB` file rotation (`.1` archive) and a bounded `2048`-entry queue. The log directory can be redirected via the `DESKTOPCAR_LOG_DIR` environment variable.

---

## 13. Project Structure

```text
DesktopCar.slnx
.editorconfig
.gitattributes
.gitignore
.github/
  workflows/
    dotnet-ci.yml                  # Windows .NET 10 CI workflow
README.md
README.tr.md
CHANGELOG.md
CONTRIBUTING.md
LICENSE
ASSET_PROVENANCE.md
THIRD_PARTY_NOTICES.md
docs/
  architecture.md
  asset-generation.md
  known-limitations.md
  performance.md
  testing.md
  images/
    cars-comparison.png
    desktop-mockup.png
    emotion-bubbles.png
    preview-banner.png
src/
  bubbles/                         # 32 custom 32x32 RGBA pixel-art emotion bubbles
  DesktopCar.Core/                 # Platform-independent .NET 10 simulation engine
  DesktopCar.Spike/                # Windows Forms host, Win32 interop, assets (cars/charge/sounds)
tests/
  DesktopCar.Core.Tests/           # 165 core simulation, routing, priority, and golden-trace tests
  DesktopCar.Spike.Tests/          # 88 drag, settings, validator, log, asset, audio, and STA UI tests
tools/
  asset-generation/
    cars/                          # generate_cars_glb.py, render_turntable_blender.py, Misket.glb, Kivilcim.glb
    bubbles/                       # generate_bubbles.py, validate_bubbles.py, palette.json, manifest.json
    sounds/                        # generate_sounds.py, validate_sounds.py, sound_parameters.json, manifest.json
```

---

## 14. Known Limitations

- **Windows x64 Only:** The host layer relies on Windows Forms, GDI+, and Win32 P/Invoke (`user32.dll`, `dwmapi.dll`).
- **Manual Live-Desktop Verification Needed:** Automated STA tests cover logic, paint color-key checks, menu actions, and disposal, but live desktop UX (multi-monitor mixed-DPI visuals, physical audio hardware playback, real `Alt+Tab` drags, and tray interactions) requires further manual validation on physical Windows desktops. A basic smoke test of the downloaded standalone release confirmed movement, sound playback, and mouse reactions.
- **Fuel Persistence:** Fuel level resets on application restart; persistence is planned for a future release.
- **Long-Running Stability:** Extended live CPU and memory stability testing remains pending.
- **Mixed-DPI Validation:** Physical multi-monitor configurations with different DPI scaling still require dedicated validation.

Planned improvements are tracked in [GitHub Issues](https://github.com/ahmetcolak16/DesktopCar/issues).

Full list: [docs/known-limitations.md](docs/known-limitations.md).

---

## 15. License

DesktopCar's source code is licensed under the **MIT License** — see [LICENSE](LICENSE) (`Copyright (c) 2026 Ahmet Çolak`).

- **Project Media Assets:** The author's hand-drawn charging stage icons (`src/DesktopCar.Spike/assets/charge/*.png`) and the project's AI-assisted procedurally generated media assets (3D vehicle models/renders, 32×32 emotion bubbles, and synthesized Retro WAV effects) are made available under the MIT License **solely to the extent of the rights held and licensable by the copyright holder**. No unverified copyright ownership claim is asserted over AI-assisted outputs, whose copyright status varies by jurisdiction.
- **Third-Party & Runtime Components:** Test-only NuGet dependencies (`xUnit`, `Microsoft.NET.Test.Sdk`, `Coverlet`) and any bundled `.NET 10` runtime components in self-contained Windows distributions remain governed by their respective upstream licenses. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and [ASSET_PROVENANCE.md](ASSET_PROVENANCE.md).

---

## 16. Asset Credits

All 135 PNG images and 4 WAV audio files shipped in DesktopCar were produced specifically for this project without external stock art, emoji fonts, or third-party audio recordings:

- **Misket & Kıvılcım (96 PNGs + 2 GLBs):** Procedurally modeled in Python (`NumPy`/`SciPy`) and rendered in Blender Cycles with AI assistance.
- **Emotion Bubbles (32 PNGs):** Pixel-level Python/Pillow procedural pixel art created with AI assistance.
- **Retro Sound Effects (4 WAVs):** Mathematically synthesized from scratch in Python (`NumPy`/`SciPy`/`wave`) with AI assistance.
- **Charging Icons (7 PNGs):** Original 16×16 pixel-art battery bars hand-drawn directly by the project author without external images or AI generation (no script by design).

For full reproduction steps, SHA256 verification hashes, and licensing caveats, see [ASSET_PROVENANCE.md](ASSET_PROVENANCE.md) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

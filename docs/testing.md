# Testing & Code Coverage Guide

## Test Suite Overview

DesktopCar uses **xUnit 2.9.2** across two test projects with hermetic isolation (temporary directories, deterministic clocks, fake screen/obstacle providers — zero writes to `%LOCALAPPDATA%\DesktopCar`):

| Project | Target Framework | Tests | Status (3× Release Runs) | Primary Coverage |
|---|---|---:|---|---|
| `DesktopCar.Core.Tests` | `net10.0` | 165 | 165 / 165 passed | Fixed-step clock & sleep-gap clamping, 4-tier ownership priority matrix, fuel/charging lock, multi-monitor navigation & dead zones, obstacle avoidance, queue bounds, snapshot caching, mood/interaction state machine, golden-trace determinism |
| `DesktopCar.Spike.Tests` | `net10.0-windows` (`x64`) | 88 | 88 / 88 passed | Misket/Kıvılcım switching & persistence, 48-angle magenta color-key fringe tests, 32×32 bubble binary-alpha verification, 4 Retro WAV PCM header & preload verification, drag capture-loss recovery, settings migration & locking, strict enum validation, slow-disk concurrent log shutdown, Win32 obstacle filtering & display cache, STA WinForms workflows |
| **Total** | | **253** | **253 / 253 passed (0 failed, 0 skipped)** | |

## Verification Commands

```powershell
# Clean restore, Debug build, and Release build
dotnet restore DesktopCar.slnx
dotnet build DesktopCar.slnx -c Debug
dotnet build DesktopCar.slnx -c Release

# Full .NET analyzer pass (verified 0 warnings, 0 errors)
dotnet build DesktopCar.slnx -c Release -p:EnableNETAnalyzers=true -p:AnalysisLevel=latest-recommended --no-incremental

# Full Release test suite
dotnet test DesktopCar.slnx -c Release

# Debug test run with XPlat Cobertura coverage
dotnet test DesktopCar.slnx -c Debug --collect:"XPlat Code Coverage" --results-directory TestResults

# Transitive NuGet vulnerability scan (verified 0 vulnerabilities)
dotnet list DesktopCar.slnx package --vulnerable --include-transitive
```

## Golden Trace Fixtures

`tests/DesktopCar.Core.Tests/Fixtures/` contains two immutable determinism fixtures:
- `legacy-seed42.json` (`SHA256: 5D3034E12E7A6758A2CFEA803EC1DAE921BF01759FF26E986E7A45BE4FE10700`): Unmodified original reference verifying exact fixed-step trajectory checkpoints across steps 0–1899.
- `normalized-angle-seed42.json`: Verifies normalized angular interpolation across `0° / 360°` wrap boundaries.

Fixtures are never regenerated to mask regressions.

## Deduplicated Code Coverage (Debug)

Because `DesktopCar.Spike.Tests` references `DesktopCar.Core`, raw Cobertura XML outputs from the two test assemblies both record `DesktopCar.Core` lines. Coverage below is deduplicated per `(assembly, source_file, line_number)` using the maximum hit count and branch coverage across both XML files:

| Assembly | Covered / Valid Lines | Line Coverage | Covered / Valid Branches | Branch Coverage |
|---|---:|---:|---:|---:|
| `DesktopCar.Core` | 3,669 / 3,902 | **94.03%** | 1,425 / 1,642 | **86.78%** |
| `DesktopCar.Spike` | 1,533 / 1,876 | **81.72%** | 475 / 682 | **69.65%** |
| **Combined (deduplicated)** | **5,202 / 5,778** | **90.03%** | **1,900 / 2,324** | **81.76%** |

### Per-Class Line Coverage Highlights (Debug)

| Assembly | File | Covered / Total Lines | Line % |
|---|---|---:|---:|
| `DesktopCar.Core` | `CarSimulation.cs` | 180 / 182 | 98.90% |
| `DesktopCar.Core` | `BehaviorCoordinator.Policy.cs` | 106 / 109 | 97.25% |
| `DesktopCar.Core` | `MotionController.cs` | 1,016 / 1,049 | 96.85% |
| `DesktopCar.Core` | `FuelController.cs` | 52 / 54 | 96.30% |
| `DesktopCar.Core` | `BehaviorCoordinator.cs` | 337 / 351 | 96.01% |
| `DesktopCar.Core` | `ActionScheduler.cs` | 77 / 81 | 95.06% |
| `DesktopCar.Core` | `BehaviorController.cs` | 918 / 1,006 | 91.25% |
| `DesktopCar.Core` | `WorkAreaNavigator.cs` | 410 / 453 | 90.51% |
| `DesktopCar.Spike` | `SettingsValidator.cs` | 16 / 16 | 100.00% |
| `DesktopCar.Spike` | `DragStateTracker.cs` | 51 / 53 | 96.23% |
| `DesktopCar.Spike` | `SpriteCarPack.cs` | 137 / 150 | 91.33% |
| `DesktopCar.Spike` | `WindowsEnvironment.cs` | 175 / 194 | 90.21% |
| `DesktopCar.Spike` | `BubblePresenter.cs` | 66 / 75 | 88.00% |
| `DesktopCar.Spike` | `SettingsStore.cs` | 91 / 105 | 86.67% |
| `DesktopCar.Spike` | `LogService.cs` | 231 / 273 | 84.62% |
| `DesktopCar.Spike` | `BubbleOverlayForm.cs` | 53 / 67 | 79.10% |
| `DesktopCar.Spike` | `AssetCatalog.cs` | 169 / 217 | 77.88% |
| `DesktopCar.Spike` | `PetForm.cs` | 441 / 579 | 76.17% |
| `DesktopCar.Spike` | `SoundService.cs` | 61 / 81 | 75.31% |
| `DesktopCar.Spike` | `TargetSelectionForm.cs` | 32 / 43 | 74.42% |
| `DesktopCar.Spike` | `Program.cs` | 6 / 19 | 31.58% |

*No `[ExcludeFromCodeCoverage]` attributes were added to inflate coverage.*

## Verification Boundaries

Automated STA tests verify offscreen painting, color-key pixels, menu state, drag recovery, settings persistence, audio preloading, and resource disposal, but do **not** replace physical interactive desktop testing (real mixed-DPI multi-monitor compositing, physical audio output, real `Alt+Tab` drags, and taskbar tray UX).

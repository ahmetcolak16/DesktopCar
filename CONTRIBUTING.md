# Contributing to DesktopCar

Thank you for your interest in DesktopCar. This guide outlines the engineering standards, build/test requirements, and asset policies used in this repository.

## Prerequisites

- Windows 10 or Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- Optional (only for regenerating offline media assets): Python 3 with `numpy`, `scipy`, `pillow`, and Blender 4.5+

## Local Verification Checklist

Before submitting any pull request, run and verify all of the following from the repository root:

```powershell
dotnet restore DesktopCar.slnx
dotnet build DesktopCar.slnx -c Debug
dotnet build DesktopCar.slnx -c Release
dotnet build DesktopCar.slnx -c Release -p:EnableNETAnalyzers=true -p:AnalysisLevel=latest-recommended --no-incremental
dotnet test DesktopCar.slnx -c Release
```

All builds must complete with **0 warnings and 0 errors**, and all tests must pass without skipping or weakening existing assertions.

## Architectural Guidelines

- **Keep `DesktopCar.Core` Pure:** Do not add Windows Forms, Win32 P/Invoke, file I/O, GDI+, or third-party NuGet dependencies to `DesktopCar.Core`.
- **Preserve Centralized Ownership:** Behavioral state transitions must go through `BehaviorCoordinator` while respecting `Charging > UserCommand > AutomaticPanic > Autonomous`.
- **Preserve Fixed-Step Determinism:** Do not alter the `16 ms` fixed-step model or regenerate golden-trace fixtures (`tests/DesktopCar.Core.Tests/Fixtures/`) to mask behavior regressions.
- **No Unverified Third-Party Assets:** Any added visual or audio asset must either be generated reproducibly under `tools/asset-generation/` or carry explicit, verified provenance and licensing documentation in `ASSET_PROVENANCE.md` and `THIRD_PARTY_NOTICES.md`.
- **Keep Tests Hermetic:** Tests must never read from or write to `%LOCALAPPDATA%\DesktopCar`; use isolated temporary directories and injected providers/clocks.
- **Keep Privacy Guarantees:** Do not add network requests, telemetry, or window-title scraping (`GetWindowText`).

## Coding Style

Follow the formatting and naming conventions defined in `.editorconfig`.

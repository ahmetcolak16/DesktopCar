# Known Limitations & Verification Boundaries

## Platform & Runtime Scope
- **Windows x64 Only:** `DesktopCar.Spike` relies on Windows Forms, GDI+, and Win32 P/Invoke (`user32.dll`, `dwmapi.dll`) and targets `net10.0-windows` (`x64`). Only `DesktopCar.Core` (`net10.0`) is cross-platform.
- **No Machine Learning:** Autonomous behavior is a deterministic rule-based state machine with personality parameters and fixed-step physics — it does not train or adapt via ML.

## Automated vs. Live Desktop Verification
- **Live Visual & Audio UX Not Executed Headlessly:** While 253 automated tests (including STA WinForms tests and full 48-angle magenta color-key paint checks) verify correctness in isolation, the following require manual validation on a physical Windows desktop:
  - Mixed-DPI multi-monitor transitions (e.g., 100% + 150% scaling).
  - Real audio hardware playback and perceived loudness of the 4 Retro WAVs.
  - Real `Alt+Tab` / UAC / Win+D interruptions during live mouse dragging.
  - System tray icon context menu and tooltip behavior across Windows 10/11 themes.
  - Long-running live desktop CPU/RAM/GDI-handle soak profiling under DWM compositing.
- **Promo Desktop Image:** `docs/images/desktop-mockup.png` and the desktop panel in `docs/images/preview-banner.png` are explicitly labeled **asset composition mockups** on a synthetic desktop, not live OS screenshots.

## Repository & Governance Items
- **GitHub Actions Not Yet Executed on GitHub:** `.github/workflows/dotnet-ci.yml` mirrors verified local commands (`dotnet restore`, `dotnet build -c Release`, `dotnet test -c Release`), but has not been triggered on a hosted GitHub runner yet.
- **AI-Assisted Asset Copyright Scope:** Procedural car models/renders, 32×32 bubbles, and Retro WAV cues are included under the repository's MIT License strictly to the extent of rights held and licensable by the copyright holder, without asserting unverified copyright ownership over AI-assisted outputs.
- **Nullable Reference Types:** `<Nullable>disable</Nullable>` is currently set in `DesktopCar.Core` and `DesktopCar.Spike`; enabling nullable annotations across the production codebase remains a planned improvement.
- **`InteractionState.Rewarded`:** Defined in the core state machine and tested, but not yet bound to a dedicated user-facing reward gesture in the UI.

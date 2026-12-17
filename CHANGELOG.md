# Changelog

All notable engineering and asset changes to DesktopCar are documented in this file.

## [Unreleased]

### Added — Custom Vehicles, Pixel-Art Bubbles & Synthesized Audio
- **Custom 3D Vehicles (Misket & Kıvılcım):** Replaced all legacy car sprites with two original low-poly vehicles procedurally generated as glTF 2.0 meshes (`Misket.glb`, `Kivilcim.glb`) and rendered across 48 turntable angles (`100×100` RGBA PNG, 96 sprites total) in Blender Cycles. Removed legacy `default/` sprite folder.
- **Runtime Vehicle Switching & Persistence:** Added `Car -> Misket / Kıvılcım` menu switching in `PetForm`, persisted `CarModel` in `%LOCALAPPDATA%\DesktopCar\settings.json`, and enforced safe fallback to `"Misket"` on unknown values.
- **32 Custom 32×32 Pixel-Art Emotion Bubbles:** Replaced legacy 26 emotion icons with 32 original `32×32` RGBA pixel-art bubbles (strict `0`/`255` binary alpha, zero `#FF00FF`) mapped across all 6 emotion categories in `AssetCatalog` and rendered unscaled at native 32×32 size in `BubbleOverlayForm`.
- **Synthesized Retro Sound Effects:** Replaced all 4 unverified legacy WAV assets with mathematically synthesized, deterministic (seed `20261217`) 44.1 kHz 16-bit Mono PCM WAV cues (`click.wav`, `curious.wav`, `idle.wav`, `panic.wav`) from the custom Retro collection.
- **Reproducible Asset Tooling, Licensing & Provenance:** Added standard MIT `LICENSE` (`Copyright (c) 2026 Ahmet Çolak`), `tools/asset-generation/{cars,bubbles,sounds}/`, `ASSET_PROVENANCE.md`, `docs/asset-generation.md`, `docs/known-limitations.md`, `CONTRIBUTING.md`, `.gitattributes`, `README.tr.md`, and portfolio preview images under `docs/images/`.

### Fixed
- **WinForms `TransparencyKey` Edge Fringes:** Added `SpriteCarPack.PrepareColorKeyPixels` (binary alpha thresholding `< 128 ? 0 : 255` in memory while keeping source PNGs intact) and nearest-neighbor rendering in `PetForm.OnPaint`, eliminating magenta halos across all 48 angles of both cars.
- **BUG-01 (Critical) — Multi-Monitor Targeting & Cross-Monitor Navigation:** Added `WorkAreaNavigator` and `IWorkAreaProvider.GetAllWorkAreas()` so `GoToPoint` and `FollowCursor` resolve targets against the destination monitor, route around L-shaped dead zones via BFS bridges (handling taskbar gaps up to 120 px and negative coordinates), recover cleanly on monitor disconnect, and harden `TargetSelectionForm` DPI scaling.
- **BUG-02 (High) — Drag State Lockup Recovery:** Extracted `DragStateTracker` and wired `PetForm` to clear active drag state cleanly and idempotently on `OnMouseCaptureChanged`, `OnDeactivate`, `ContextMenuStrip.Opening`, `OnFormClosing`, `Dispose`, and physical left-button release without emitting spurious `ClickInteraction` commands.
- **BUG-03 (High) — Portable User Settings Storage & Migration:** Moved default settings persistence to `%LOCALAPPDATA%\DesktopCar\settings.json` with automatic directory creation, non-destructive one-time migration from legacy `car-settings.json`, atomic temp-file writes, and graceful fallback on corrupt/empty/locked files.
- **BUG-04 (Medium) — Strict Enum Validation:** Added centralized `SettingsValidator` using both `Enum.TryParse` and `Enum.IsDefined` for `BehaviorMode`, `PersonalityProfile`, and `SoundCue`, plus defense-in-depth validation in `CarSimulation`.
- **BUG-05 (Medium) — `LogService` Shutdown Race Condition:** Replaced unconditional `_queue.Dispose()` after `_workerThread.Join(...)` with shared ownership reference counting and cancellation signaling (`_shutdownCts`) so a timed-out slow disk writer never encounters `ObjectDisposedException` or blocks UI shutdown indefinitely.
- **AUDIT-01..05 — Stability & Lifecycle Hardening:** Bounded command/action queues (`MaxPendingRequests = 64`, `MaxQueuedActions = 16`), 500 ms display work-area caching with `SystemEvents` invalidation and cleanup, `TargetSelectionForm` teardown cleanup, `BubbleOverlayForm` dirty-check painting, and idempotent `Dispose()` across host resources.
- **Analyzer Cleanliness:** Resolved `CA1861` constant array warnings in `PetFormAndUiTests.cs` for 0 warnings under `EnableNETAnalyzers=true` / `AnalysisLevel=latest-recommended`.

### Performance
- **PERF-01 — Snapshot Caching & Single-Snapshot UI Tick Flow:** Cached immutable `SimulationSnapshot` instances inside `CarSimulation` between mutations and passed a single captured snapshot per `16 ms` tick in `PetForm.HandleTick` (reducing simulated tick allocations by **92.13%**, Gen0 GCs by **93.10%**, and mean tick time by **49.86%**).

### Tests & Documentation
- Expanded automated test suite to **253 / 253 passing tests** (`165` Core + `88` Spike, 0 failed, 0 skipped), including car-switching persistence, 48-angle color-key fringe checks, 32×32 bubble binary-alpha checks, and 4 Retro WAV PCM verification tests.
- Achieved deduplicated Debug coverage of **94.03% line / 86.78% branch** on `DesktopCar.Core`, **81.72% line / 69.65% branch** on `DesktopCar.Spike`, and **90.03% line / 81.76% branch** combined.

# Performance Analysis & Benchmarks

## Benchmark Environment & Methodology

All benchmarks were executed on the same Windows x64 workstation (`.NET SDK 10.0.202`, `.NET Runtime 10.0.6`) in `Release` configuration:

- **Simulation Workload:** `100,000` fixed `16 ms` steps per run (`50,000` warmup steps, `5` measured runs with full GC collection between runs, deterministic seed `42`).
- **Metrics Measured:** Wall-clock total time (`Stopwatch`), mean & P95 latency per step/tick, exact thread managed allocations (`GC.GetAllocatedBytesForCurrentThread`), Gen0/Gen1/Gen2 GC counts, and deterministic state checksum to confirm zero behavioral drift.
- **Startup Workload:** `AssetCatalog` + `SoundService` initialization in `Release` x64 loading all 96 Misket/Kıvılcım sprites, 32 custom `32×32` bubbles, 7 charge icons, and 4 Retro WAV files (cold first-run + 5 warm runs).

## Optimizations Verified

1. **Immutable Snapshot Caching (`CarSimulation.Snapshot`):** Caches the current `SimulationSnapshot` record and invalidates only on state mutations (`Step`, `Start`, `SetPosition`, `SetPaused`).
2. **Single-Snapshot UI Tick Flow (`PetForm.HandleTick`):** Captures the `SimulationSnapshot` returned by `CarSimulation.Update(input)` once per `16 ms` tick and passes it to all UI helpers instead of re-reading `Snapshot` up to 13 times per frame.
3. **Fuel Menu Dirty-Checking:** Avoids per-tick `string.Format` allocations when fuel percentage and status badge are unchanged.
4. **Display Work-Area Caching (`WindowsEnvironment`):** Caches `Screen.AllScreens` for `500 ms` with immediate `DisplaySettingsChanged` / `PowerModeChanged` (`Resume`) invalidation.
5. **Overlay Repaint Avoidance (`BubbleOverlayForm`):** Calls `Invalidate()` only when bubble bitmap, size, or visibility changes.

## 1. Simulated `PetForm` Tick Pattern (100,000 Ticks × 5 Runs)

Models `PetForm.HandleTick`'s snapshot reads per `16 ms` frame (`13` snapshot accesses before PERF-01 vs. `1` captured `Update` snapshot in the final build):

| Metric | Pre-Optimization Baseline (Mean of 5) | Final Build (Mean of 5) | Change |
|---|---:|---:|---:|
| Total Time (100k ticks) | 279.99 ms | **140.39 ms** | **-49.86%** |
| Avg Latency / Tick | 2.800 µs | **1.404 µs** | **-49.86%** |
| P95 Latency / Tick | 4.900 µs | **2.600 µs** | **-46.94%** |
| Total Managed Allocations | 187,608,088 B (187.61 MB) | **14,766,800 B (14.77 MB)** | **-92.13%** |
| Allocation / Tick | 1,876.08 B | **147.67 B** | **-92.13%** |
| GC Counts (Gen0 / Gen1 / Gen2) | 29.0 / 0.0 / 0.0 | **2.0 / 0.0 / 0.0** | **-93.10% Gen0** |

*Final build per-run totals: Run 1 `139.69 ms`, Run 2 `150.84 ms`, Run 3 `133.30 ms`, Run 4 `136.70 ms`, Run 5 `141.45 ms` (P95 `2.600 µs` on all 5 runs).*

## 2. Headless `CarSimulation.Update` (100,000 Steps × 5 Runs)

Isolates pure `CarSimulation.Update` + `DrainEffects`:

| Metric | Pre-Optimization Baseline (Mean of 5) | Final Build (Mean of 5) | Final Build Steady-State (Runs 3–5) |
|---|---:|---:|---:|
| Total Time (100k steps) | 196.78 ms *(Run 5: 150.56 ms)* | 228.04 ms *(Runs 1–2 include tiered JIT/PGO)* | **138.39–148.52 ms** |
| Avg Latency / Step | 1.968 µs | 2.280 µs | **1.384–1.485 µs** |
| P95 Latency / Step | 3.380 µs | 3.740 µs | **2.600 µs** |
| Total Managed Allocations | 14,991,774 B (14.99 MB) | 15,011,249 B (15.01 MB) | 14.92–15.03 MB (`149.2–150.3 B/step`) |
| GC Counts (Gen0 / Gen1 / Gen2) | 2.0 / 0.0 / 0.0 | 2.0 / 0.0 / 0.0 | 2 / 0 / 0 |
| State Checksum | `122531318.05` | **`122531318.05`** | Exact match (`0.00` drift) |

## 3. Asset & Sound Startup Initialization (Release x64)

Measures `AssetCatalog` (96 `100×100` sprites with color-key pixel prep + 32 `32×32` bubbles + 7 `16×16` charge icons) and `SoundService` (4 preloaded 44.1 kHz PCM WAVs):

| Measurement | `AssetCatalog` | `SoundService` | Total | Memory |
|---|---:|---:|---:|---|
| Cold Startup (includes first-time GDI+ / assembly load) | 1,657.74 ms | 58.16 ms | 1,716.08 ms | Managed delta `4.67 MB`, Working Set `45.22 MB` |
| Warm Startup (Mean of 5 runs) | **140.77 ms** | **1.39 ms** | **142.21 ms** | — |

## Measurement Boundaries

The simulation and startup benchmarks above run in isolated Release console harnesses and do **not** measure live interactive Windows desktop CPU/GPU overhead under DWM compositing, real `EnumWindows` frequency on heavily populated desktops, or multi-hour soak RAM profiles. Those live metrics should be profiled directly on a physical desktop session.

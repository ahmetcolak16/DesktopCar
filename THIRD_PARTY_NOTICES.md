# Third-Party Notices and Asset Attribution

## Project Licensing

DesktopCar's source code is licensed under the **MIT License** (`Copyright (c) 2026 Ahmet Çolak`). See [LICENSE](LICENSE) for the full license text.

### Scope of MIT License for Project Media Assets

- The **7 hand-drawn charging stage icons** (`src/DesktopCar.Spike/assets/charge/charge_0.png`..`charge_6.png`) and the **AI-assisted procedurally generated media assets** (Misket & Kıvılcım 3D models/renders, 32×32 pixel-art emotion bubbles, and synthesized Retro WAV sound effects) are included under the [MIT License](LICENSE) **solely to the extent of the rights held and licensable by the copyright holder**.
- Because copyright eligibility for AI-assisted outputs varies by jurisdiction, no unverified copyright ownership claim or warranty is asserted over AI-assisted visual or audio outputs.
- All third-party dependencies and bundled runtime components remain governed by their own respective licenses listed below.

## Runtime & Bundled .NET Components

- `DesktopCar.Core`: Zero third-party NuGet dependencies (targets `.NET 10`).
- `DesktopCar.Spike`: Zero third-party NuGet dependencies (targets `.NET 10 Windows` with Windows Forms and Win32 P/Invoke against `user32.dll` and `dwmapi.dll`).
- **Bundled .NET Runtime (Self-Contained Windows Package Only):** The self-contained distribution (`DesktopCar-Final-Windows-x64-Standalone.zip`) redistributes Microsoft's `.NET 10` Runtime and Windows Desktop Runtime (`Microsoft.NETCore.App.Runtime.win-x64` and `Microsoft.WindowsDesktop.App.Runtime.win-x64`), which are licensed by Microsoft Corporation under the **MIT License** (see the `.NET` runtime repository and third-party notices at https://github.com/dotnet/runtime and https://github.com/dotnet/winforms).

## Test-Only NuGet Packages

The following packages are referenced only by the test projects (`DesktopCar.Core.Tests` and `DesktopCar.Spike.Tests`) and are not bundled into the runtime Windows application:

| Package | Version | License | Purpose |
|---|---|---|---|
| `xunit` | 2.9.2 | Apache-2.0 | Unit testing framework |
| `xunit.runner.visualstudio` | 2.8.2 | Apache-2.0 | Visual Studio and `dotnet test` adapter |
| `Microsoft.NET.Test.Sdk` | 17.12.0 | MIT | .NET test host SDK |
| `coverlet.collector` | 10.1.1 | MIT | Cobertura XPlat code coverage collector |

## Media Asset Attribution and Status

All legacy unverified car sprites, legacy bubble icons, and legacy FFmpeg-tagged sound effects have been removed and replaced with project-created assets. The active repository contains **135 PNG** image files and **4 WAV** audio files:

| Asset Group | Location | Count | Format / Size | Provenance & License Scope |
|---|---|---:|---|---|
| Misket car sprites | `src/DesktopCar.Spike/assets/cars/sport/00.png` .. `47.png` | 48 | 100×100 RGBA PNG | Procedurally modeled (`tools/asset-generation/cars/generate_cars_glb.py`, AI-assisted) and rendered in Blender Cycles — MIT to the extent of licensable rights |
| Kıvılcım car sprites | `src/DesktopCar.Spike/assets/cars/supercar/00.png` .. `47.png` | 48 | 100×100 RGBA PNG | Procedurally modeled (`tools/asset-generation/cars/generate_cars_glb.py`, AI-assisted) and rendered in Blender Cycles — MIT to the extent of licensable rights |
| Emotion bubble icons | `src/bubbles/*.png` | 32 | 32×32 RGBA PNG | Procedurally drawn pixel art (`tools/asset-generation/bubbles/generate_bubbles.py`, Python + Pillow, AI-assisted) — MIT to the extent of licensable rights |
| Sound effects (Retro) | `src/DesktopCar.Spike/assets/sounds/{click,curious,idle,panic}.wav` | 4 | 44.1 kHz 16-bit Mono PCM WAV | Mathematically synthesized from scratch (`tools/asset-generation/sounds/generate_sounds.py`, Python + NumPy/SciPy, AI-assisted) — MIT to the extent of licensable rights |
| Charging stage icons | `src/DesktopCar.Spike/assets/charge/charge_0.png` .. `charge_6.png` | 7 | 16×16 RGBA PNG | Original hand-drawn pixel art by the project author (no external images; no generation script by design) — MIT |

See [ASSET_PROVENANCE.md](ASSET_PROVENANCE.md) for reproduction scripts, Blender render settings, and SHA256 verification hashes.

# Asset Provenance and Verification

This document records the origin, generation method, tooling, AI-assistance disclosure, external source usage, source locations, verification status, and licensing notes for every media asset shipped with **DesktopCar**.

Active media inventory in the repository: **135 PNG** images and **4 WAV** audio files (139 media files total). No third-party stock graphics, external 3D models, emoji fonts, or third-party audio recordings are included in the final asset set.

---

## Summary Table

| Asset Group | Runtime Location | Count | Format | Source Retained | Reproducibility |
|---|---|---:|---|---|---|
| Misket car sprites | `src/DesktopCar.Spike/assets/cars/sport/00.png` .. `47.png` | 48 | 100×100 RGBA PNG | Yes (`generate_cars_glb.py`, `Misket.glb`, `render_turntable_blender.py`) | GLB: SHA256 exact match; PNG renders depend on Blender 4.5.18 Cycles |
| Kıvılcım car sprites | `src/DesktopCar.Spike/assets/cars/supercar/00.png` .. `47.png` | 48 | 100×100 RGBA PNG | Yes (`generate_cars_glb.py`, `Kivilcim.glb`, `render_turntable_blender.py`) | GLB: SHA256 exact match; PNG renders depend on Blender 4.5.18 Cycles |
| Emotion bubbles | `src/bubbles/*.png` | 32 | 32×32 RGBA PNG (binary alpha) | Yes (`generate_bubbles.py`, `validate_bubbles.py`, `palette.json`, `manifest.json`) | 32 / 32 SHA256 exact match |
| Sound effects (Retro) | `src/DesktopCar.Spike/assets/sounds/{click,curious,idle,panic}.wav` | 4 | 44.1 kHz, 16-bit Mono PCM WAV | Yes (`generate_sounds.py`, `validate_sounds.py`, `sound_parameters.json`, `manifest.json`) | 4 / 4 SHA256 exact match (seed `20261217`) |
| Charging indicators | `src/DesktopCar.Spike/assets/charge/charge_0.png` .. `charge_6.png` | 7 | 16×16 RGBA PNG (binary alpha) | Original hand-drawn pixel art by the project author (no script by design) | Pixel/format audited; SHA256 recorded |

---

## 1. Car Models and 48-Angle Sprites — Misket & Kıvılcım

- **File locations:**
  - Misket sprites: `src/DesktopCar.Spike/assets/cars/sport/00.png` through `47.png` (48 files, 100×100 RGBA PNG)
  - Kıvılcım sprites: `src/DesktopCar.Spike/assets/cars/supercar/00.png` through `47.png` (48 files, 100×100 RGBA PNG)
  - 3D meshes: `tools/asset-generation/cars/Misket.glb` (239,688 B) and `tools/asset-generation/cars/Kivilcim.glb` (244,756 B)
- **Production method:**
  1. Both low-poly 3D vehicles are procedurally constructed from parametric geometry (`shell`, `box`, `rod`, and `scipy.spatial.ConvexHull` primitives) and serialized directly to glTF 2.0 binary (`.glb`) with flat-shaded normals and matte PBR materials (`roughnessFactor = 0.85`, `metallicFactor = 0`).
  2. Each `.glb` is imported into an empty Blender scene (`read_factory_settings(use_empty=True)`) and rendered across 48 yaw angles (`90° - i × 7.5°`, `i = 0..47`) using Blender Cycles CPU rendering:
     - Resolution: `100×100` RGBA PNG, transparent film (`film_transparent = True`), `filter_size = 0.65`, `Standard` view transform
     - Sampling: `64` samples, adaptive sampling off, denoising off, `max_bounces = 1`
     - Camera: Orthographic (`ORTHO`), `ortho_scale = 5.05`, location `(0, -8, 9.8)` tracking `(0, 0, 0.70)`
     - Lighting: `Softbox` background `(0.59, 0.65, 0.76, 1.0)` + single `SUN` light at `(-4, -5, 9)`, `energy = 2.15`, `angle = 0.14`
  3. Original antialiased Blender renders are preserved on disk; at runtime, `SpriteCarPack.PrepareColorKeyPixels` applies binary alpha thresholding (`alpha < 128 ? 0 : 255`) so Windows Forms `TransparencyKey = Color.Magenta` renders without magenta fringe artifacts.
- **Tools used:** Python 3, NumPy, SciPy (`ConvexHull`), Blender 4.5.18 (Cycles). No standalone `.blend` scene file was created because the render script constructs the scene programmatically from factory defaults.
- **AI assistance:** Created with AI-assisted procedural Python modeling and Blender scripting.
- **External sources:** None. All geometry, materials, and turntable frames were generated from scratch.
- **Generation source location:**
  - `tools/asset-generation/cars/generate_cars_glb.py`
  - `tools/asset-generation/cars/render_turntable_blender.py`
  - `tools/asset-generation/cars/Misket.glb`
  - `tools/asset-generation/cars/Kivilcim.glb`
- **Verification:**
  - Re-running `generate_cars_glb.py` reproduced both `.glb` files byte-for-byte:
    - `Misket.glb` SHA256: `555B4E1B72343CCBCB2A0D478C1AD77DDB7A38C3297421C4D88CFB7A9AA423FA`
    - `Kivilcim.glb` SHA256: `66BB1B099E2ADD287BF05EC063B71FFDFF1FEA960FBFA06F7143D1D3D85E36FA`
  - All 96 sprite PNGs verified as 100×100 RGBA, 48 unique hashes per car, complete `00.png`..`47.png` sequence, zero opaque `#FF00FF` pixels, and validated against magenta color-key fringes across all 48 headings by `PetFormAndUiTests.BothCarsPaintWithoutColorKeyFringesAtEveryHeading`.
- **Licensing considerations:** Included under the repository's [MIT License](LICENSE) (`Copyright (c) 2026 Ahmet Çolak`) **solely to the extent of the rights held and licensable by the copyright holder**. Because AI assistance was used in authoring the procedural scripts and models and copyrightability of AI-assisted outputs varies by jurisdiction, no unverified copyright ownership claim is asserted over the AI-assisted visual outputs.

---

## 2. Emotion Bubble Icons (32×32 Pixel Art)

- **File locations:** `src/bubbles/*.png` (32 files, copied to `assets/bubbles/` during build via `DesktopCar.Spike.csproj`)
- **Production method:** Programmatically drawn pixel-by-pixel using Python and Pillow against a unified retro game palette (`palette.json`). Every icon uses strict binary alpha (`0` or `255`), zero anti-aliasing, zero gradients, and zero `#FF00FF` pixels to ensure clean rendering under Windows Forms `TransparencyKey`.
- **Tools used:** Python 3, Pillow (`PIL`).
- **AI assistance:** Designed and scripted with AI assistance.
- **External sources:** None. No emoji fonts, stock icon sets, or traced graphics were used.
- **Generation source location:**
  - `tools/asset-generation/bubbles/generate_bubbles.py`
  - `tools/asset-generation/bubbles/validate_bubbles.py`
  - `tools/asset-generation/bubbles/palette.json`
  - `tools/asset-generation/bubbles/manifest.json`
- **Verification:**
  - Re-running `generate_bubbles.py` reproduced **32 / 32** active `src/bubbles/*.png` files with identical SHA256 hashes.
  - Audited for exact 32×32 RGBA size, 32 unique SHA256 hashes, 0 semi-transparent pixels, 0 magenta pixels, and validated at runtime by `AssetCatalogTests.EmotionIconsMatchNativeSizeAndTransparencyKey`.
- **Licensing considerations:** Included under the repository's [MIT License](LICENSE) **solely to the extent of the rights held and licensable by the copyright holder**, without asserting unverified copyright ownership claims over AI-assisted visual outputs (see Section 1).

---

## 3. Sound Effects (Retro Collection)

- **File locations:**
  - `src/DesktopCar.Spike/assets/sounds/click.wav` (200 ms, 17,684 B)
  - `src/DesktopCar.Spike/assets/sounds/curious.wav` (450 ms, 39,734 B)
  - `src/DesktopCar.Spike/assets/sounds/idle.wav` (700 ms, 61,784 B)
  - `src/DesktopCar.Spike/assets/sounds/panic.wav` (500 ms, 44,144 B)
- **Production method:** Mathematically synthesized from scratch in Python using band-limited square/triangle additive oscillators, frequency sweeps, ADSR envelopes, low-pass filtering, soft saturation, and fixed deterministic seed (`20261217`). Three candidate collections (`retro`, `cute_robot`, `soft_digital`) were synthesized; the repository owner listened to the candidates locally, requested a slower and softer revision of the **Retro** collection, and selected the final **Retro** set for integration. These 4 files fully replaced earlier unverified WAV assets.
- **Tools used:** Python 3, NumPy, SciPy, Python standard-library `wave`.
- **AI assistance:** Synthesis scripts and parameter tuning were created with AI assistance.
- **External sources:** None. Zero external audio samples, recordings, or sample libraries were used.
- **Generation source location:**
  - `tools/asset-generation/sounds/generate_sounds.py`
  - `tools/asset-generation/sounds/validate_sounds.py`
  - `tools/asset-generation/sounds/sound_parameters.json`
  - `tools/asset-generation/sounds/manifest.json`
- **Verification:**
  - Re-running `generate_sounds.py` reproduced **4 / 4** active Retro WAV files with identical SHA256 hashes:
    - `click.wav`: `A5D9A68C108F954F0ADCDD544D0B3402E8C3EEBF5F4C3FF1D8A7AA79BCBE8D46` (peak `-5.50 dBFS`, RMS `-16.10 dBFS`, 0 clipped samples)
    - `curious.wav`: `A967A885E23F5C01484D0C770900343179BF51DB2464E791E2F3EA288FC4BE51` (peak `-5.50 dBFS`, RMS `-13.79 dBFS`, 0 clipped samples)
    - `idle.wav`: `BAA16FFB041CF0FC9D64057DD8909DB07C45900B0CF13A2CC1262A8C9C466C81` (peak `-10.50 dBFS`, RMS `-19.06 dBFS`, 0 clipped samples)
    - `panic.wav`: `796B9555BD7A39E4DBD74681F16EB942A7283FBFFF9B22AC2F660D95AEDD261A` (peak `-5.00 dBFS`, RMS `-13.19 dBFS`, 0 clipped samples)
  - All 4 files verified as 44,100 Hz, 16-bit, Mono, uncompressed PCM WAV with negligible DC offset (`<= 0.000076`) and smooth fade-in/fade-out edges.
- **Licensing considerations:** Included under the repository's [MIT License](LICENSE) **solely to the extent of the rights held and licensable by the copyright holder**, without asserting unverified copyright ownership claims over AI-assisted audio outputs (see Section 1). No third-party sound recordings remain in the project.

---

## 4. Charging Stage Icons

- **File locations:** `src/DesktopCar.Spike/assets/charge/charge_0.png` through `charge_6.png` (7 files, 16×16 RGBA PNG)
- **Production method:** Hand-drawn pixel-by-pixel directly by the project author as 16×16 battery/charge-stage indicators using 3–4 flat RGB colors per frame (`#071821` outline, `#E0F8CF` background, and stage fill progression from `#D9383A` red to `#2DA64A` green).
- **Tools used:** Manual pixel-art drawing (no procedural script used).
- **AI assistance:** None (hand-drawn by the project author).
- **External sources:** None. No external images, icon sets, or third-party assets were used.
- **Generation source location:** Not applicable — no generation script exists because these 7 PNGs are original hand-drawn artwork authored directly as pixel-art images.
- **Verification:** Audited as 7 unique 16×16 RGBA PNGs, strict binary alpha (`0` or `255`), 0 semi-transparent pixels, 0 magenta (`#FF00FF`) pixels, loaded cleanly without warnings by `AssetCatalog`:
  - `charge_0.png`: `E490B90A707EF5791B3A0DC83671107BA566484BFD1F8D5F6923BE56583F62C1`
  - `charge_1.png`: `2F0B4759206B226E342D548ACDDED46375B61DA1C44B2F87AE12AB1EDA90D68F`
  - `charge_2.png`: `12F4334790BED8AD75D14625AE677712081CCFDEEC8D2D831200C367EFE7E53E`
  - `charge_3.png`: `96FCADB30DF90942CF2F7A425D95F028E39415DF2CF3F0CDEE6F6CC19ABA1EAA`
  - `charge_4.png`: `821D7767BAA4522C22BC07DBDEBDEE4B8F335458BE765876218E07A54870788D`
  - `charge_5.png`: `950033BEE9A0FCAD8BDD3D27695E5AA4468D36BA4B6D05ADB6F3D1B6111D5510`
  - `charge_6.png`: `F0DDCD2198301BF5543DED51C404766C4DC05DEAE91B45D1F0D0390CA8F7B5BE`
- **Licensing considerations:** Original hand-drawn pixel art created directly by the project author without external imagery or AI assistance. Licensed under the repository's [MIT License](LICENSE) (`Copyright (c) 2026 Ahmet Çolak`) to the full extent of the author's rights.

---

## 5. System Tray Icon

- **File location:** None on disk (no `.ico` asset file).
- **Production method:** Generated dynamically at runtime from the active car sprite in `PetForm.cs` and disposed on shutdown.

# Asset Generation Pipelines

All primary media assets in DesktopCar (vehicles, emotion bubbles, and sound effects) are generated programmatically using reproducible scripts located under `tools/asset-generation/`.

## 1. 3D Vehicle Models & 48-Angle Sprites (`tools/asset-generation/cars/`)

### Files
- `generate_cars_glb.py` — Deterministic Python (`numpy`, `scipy.spatial.ConvexHull`) generator producing both `Misket.glb` and `Kivilcim.glb` as glTF 2.0 binary meshes with flat-shaded normals and matte PBR materials (`roughnessFactor = 0.85`, `metallicFactor = 0`).
- `Misket.glb` (`239,688 B`) & `Kivilcim.glb` (`244,756 B`) — Exported 3D vehicle models.
- `render_turntable_blender.py` — Blender Cycles headless turntable render script (used with Blender `4.5.18`).

### Camera, Lighting, and Render Configuration
- **Engine:** Blender Cycles (CPU), `64` samples, adaptive sampling disabled, denoising disabled, `max_bounces = 1`, `Standard` view transform.
- **Output:** `100×100` RGBA PNG (`film_transparent = True`, `filter_size = 0.65`), 48 frames (`00.png`..`47.png`) at yaw `90° - i × 7.5°`.
- **Camera:** Orthographic (`ORTHO`), `ortho_scale = 5.05`, location `(0, -8, 9.8)` tracking `(0, 0, 0.70)`.
- **Lighting:** `Softbox` world background `(0.59, 0.65, 0.76, 1.0)` + `SUN` light at `(-4, -5, 9)`, `energy = 2.15`, `angle = 0.14`.

### Reproducing `.glb` Models
```powershell
mkdir outputs
python tools/asset-generation/cars/generate_cars_glb.py
```
Re-running reproduces byte-identical `.glb` files verified against:
- `Misket.glb`: `555B4E1B72343CCBCB2A0D478C1AD77DDB7A38C3297421C4D88CFB7A9AA423FA`
- `Kivilcim.glb`: `66BB1B099E2ADD287BF05EC063B71FFDFF1FEA960FBFA06F7143D1D3D85E36FA`

*Note:* `render_turntable_blender.py` expects `outputs/{Misket,Kivilcim}.glb` relative to its parent project root and writes rendered frames to `work/frames/{Misket,Kivilcim}/00.png..47.png`.

---

## 2. Custom Pixel-Art Emotion Bubbles (`tools/asset-generation/bubbles/`)

### Files
- `generate_bubbles.py` — Pixel-level Pillow generator producing 32 original emotion icons across 8 categories (`Happy`, `Love`, `Angry`, `Sleepy`, `Curious`, `Scared`, `Sad`, `Playful`) in both `16×16` and `32×32` formats. DesktopCar ships the `32×32` set in `src/bubbles/`.
- `validate_bubbles.py` — Automated validator verifying count, resolution, RGBA mode, binary alpha (`0` or `255`), zero `#FF00FF` magenta pixels, non-empty bounds, and unique SHA256 hashes.
- `palette.json` & `manifest.json` — Unified retro palette and SHA256 asset manifest.

### Reproducing & Validating Bubbles
```powershell
python tools/asset-generation/bubbles/generate_bubbles.py
python tools/asset-generation/bubbles/validate_bubbles.py
```
Re-running produces **32 / 32** exact SHA256 matches with `src/bubbles/*.png`.

---

## 3. Synthesized Sound Effects (`tools/asset-generation/sounds/`)

### Files
- `generate_sounds.py` — Deterministic Python (`numpy`, `scipy`, `wave`, seed `20261217`) synthesizer generating 3 candidate collections (`retro`, `cute_robot`, `soft_digital`) × 4 cues (`click`, `curious`, `idle`, `panic`). DesktopCar ships the **Retro** collection in `src/DesktopCar.Spike/assets/sounds/`.
- `validate_sounds.py` — Automated DSP validator checking 44.1 kHz, 16-bit Mono PCM, peak ceiling (`<= -3 dBFS`), zero clipping, negligible DC offset, fade edges, and unique hashes.
- `sound_parameters.json` & `manifest.json` — Synthesis parameters and SHA256 manifest.

### Reproducing & Validating Sounds
```powershell
python tools/asset-generation/sounds/generate_sounds.py
python tools/asset-generation/sounds/validate_sounds.py
```
Re-running produces **4 / 4** exact SHA256 matches with `src/DesktopCar.Spike/assets/sounds/{click,curious,idle,panic}.wav`.

---

## 4. Charging Stage Icons (`src/DesktopCar.Spike/assets/charge/`)

The 7 `16×16` RGBA battery-stage PNGs (`charge_0.png`..`charge_6.png`) are original pixel art **hand-drawn directly by the project author** without external images or AI tools. Because they were drawn manually, no procedural generation script exists for this asset group by design. See [ASSET_PROVENANCE.md](../ASSET_PROVENANCE.md).

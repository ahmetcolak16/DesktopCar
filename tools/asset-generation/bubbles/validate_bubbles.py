#!/usr/bin/env python3
"""
Automated Quality & Technical Validator for DesktopCar Custom Emotion Bubbles.

Checks:
- Total 64 standalone PNG files (32 in 16x16/, 32 in 32x32/)
- Exact expected filenames
- Exact resolutions (16x16 and 32x32)
- Strict RGBA mode
- Strict binary alpha (ONLY 0 or 255; zero semi-transparent pixels)
- Zero forbidden Magenta (#FF00FF / RGB 255,0,255) pixels
- Non-empty images (sufficient opaque pixel coverage)
- Zero duplicate images (SHA256 pixel digest uniqueness across all 64 files)
- Content stays cleanly inside frame (bubble corners remain transparent; no clipping)
"""

from __future__ import annotations

import hashlib
import json
import sys
from pathlib import Path
from typing import List, Set, Tuple

from PIL import Image

SCRIPT_DIR = Path(__file__).resolve().parent
ROOT_DIR = SCRIPT_DIR.parent

EXPECTED_FILES: List[str] = [
    "happy_smile.png",
    "happy_laugh.png",
    "happy_star.png",
    "happy_sparkle.png",
    "love_heart.png",
    "love_double_heart.png",
    "love_kiss.png",
    "love_blush.png",
    "angry_face.png",
    "angry_exclamation.png",
    "angry_fire.png",
    "angry_symbol.png",
    "sleepy_zzz.png",
    "sleepy_moon.png",
    "sleepy_yawn.png",
    "sleepy_dream.png",
    "curious_question.png",
    "curious_search.png",
    "curious_bulb.png",
    "curious_thinking.png",
    "scared_sweat.png",
    "scared_surprise.png",
    "scared_shiver.png",
    "scared_panic.png",
    "sad_tear.png",
    "sad_broken_heart.png",
    "sad_rain.png",
    "sad_lonely.png",
    "playful_music.png",
    "playful_confetti.png",
    "playful_trophy.png",
    "playful_race.png",
]


def validate_folder(folder: Path, expected_size: Tuple[int, int], seen_hashes: dict) -> List[str]:
    errors: List[str] = []
    if not folder.exists():
        return [f"Missing folder: {folder}"]

    actual_files = sorted(p.name for p in folder.glob("*.png"))
    expected_sorted = sorted(EXPECTED_FILES)
    if len(actual_files) != 32:
        errors.append(f"{folder.name}: expected 32 PNG files, found {len(actual_files)}")
    if actual_files != expected_sorted:
        missing = set(expected_sorted) - set(actual_files)
        extra = set(actual_files) - set(expected_sorted)
        if missing:
            errors.append(f"{folder.name}: missing files: {sorted(missing)}")
        if extra:
            errors.append(f"{folder.name}: unexpected files: {sorted(extra)}")

    w_exp, h_exp = expected_size
    for fname in expected_sorted:
        fpath = folder / fname
        if not fpath.exists():
            continue
        with Image.open(fpath) as img:
            if img.mode != "RGBA":
                errors.append(f"{folder.name}/{fname}: expected RGBA mode, got {img.mode}")
                continue
            if img.size != (w_exp, h_exp):
                errors.append(f"{folder.name}/{fname}: expected size {w_exp}x{h_exp}, got {img.size}")
                continue

            pixels = img.load()
            opaque_count = 0
            semi_alpha = 0
            magenta_count = 0
            for y in range(h_exp):
                for x in range(w_exp):
                    r, g, b, a = pixels[x, y]
                    if a not in (0, 255):
                        semi_alpha += 1
                    if a == 255:
                        opaque_count += 1
                        if r == 255 and g == 0 and b == 255:
                            magenta_count += 1

            if semi_alpha > 0:
                errors.append(f"{folder.name}/{fname}: found {semi_alpha} semi-transparent pixels (alpha not in {{0,255}})")
            if magenta_count > 0:
                errors.append(f"{folder.name}/{fname}: found {magenta_count} forbidden magenta (#FF00FF) pixels")
            if opaque_count < (w_exp * h_exp) // 4:
                errors.append(f"{folder.name}/{fname}: image looks empty/underfilled (opaque={opaque_count})")

            # Rounded corners of speech bubble must remain transparent (verifies no frame overflow)
            for cx, cy in ((0, 0), (w_exp - 1, 0), (w_exp - 1, h_exp - 1), (0, h_exp - 1)):
                if pixels[cx, cy][3] != 0:
                    errors.append(f"{folder.name}/{fname}: corner ({cx},{cy}) is not transparent (possible overflow)")

            # Duplicate raw pixel check across all 64 files
            digest = hashlib.sha256(img.tobytes()).hexdigest()
            key = f"{folder.name}/{fname}"
            if digest in seen_hashes:
                errors.append(f"{key}: duplicate pixel content identical to {seen_hashes[digest]}")
            else:
                seen_hashes[digest] = key

    return errors


def main() -> int:
    seen_hashes: dict = {}
    errors: List[str] = []
    errors.extend(validate_folder(ROOT_DIR / "16x16", (16, 16), seen_hashes))
    errors.extend(validate_folder(ROOT_DIR / "32x32", (32, 32), seen_hashes))

    required_previews = [
        "preview_16x16.png",
        "preview_32x32.png",
        "preview_actual_size.png",
        "preview_on_cars.png",
        "preview_comparison.png",
    ]
    for pname in required_previews:
        if not (ROOT_DIR / "previews" / pname).exists():
            errors.append(f"Missing preview: previews/{pname}")

    if not (ROOT_DIR / "manifest.json").exists():
        errors.append("Missing manifest.json")
    else:
        manifest = json.loads((ROOT_DIR / "manifest.json").read_text(encoding="utf-8"))
        if len(manifest.get("icons", [])) != 32:
            errors.append(f"manifest.json: expected 32 icon entries, found {len(manifest.get('icons', []))}")

    total_pngs = len(list((ROOT_DIR / "16x16").glob("*.png"))) + len(list((ROOT_DIR / "32x32").glob("*.png")))
    if total_pngs != 64:
        errors.append(f"Expected 64 total icon PNGs, found {total_pngs}")

    if errors:
        print("VALIDATION FAILED:")
        for e in errors:
            print(f"  - {e}")
        return 1

    print("VALIDATION PASSED:")
    print(f"  - Total icon PNGs: {total_pngs} (32 in 16x16/, 32 in 32x32/)")
    print(f"  - Unique pixel digests: {len(seen_hashes)}/64")
    print("  - Format: PNG RGBA | Binary alpha only (0/255) | Zero #FF00FF | Zero corner overflow")
    print(f"  - Previews verified: {len(required_previews)}/5")
    return 0


if __name__ == "__main__":
    sys.exit(main())

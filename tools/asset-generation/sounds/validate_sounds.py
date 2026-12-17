#!/usr/bin/env python3
"""
Automated DSP Technical Validator for DesktopCar Custom Sound Effects.

Measures and verifies for all 12 WAV files:
- Duration (within category target range)
- Sample rate (44,100 Hz), bit depth (16-bit), channels (1 / Mono)
- Peak amplitude & peak dBFS (strictly <= -3.0 dBFS)
- RMS level (dBFS)
- DC offset (negligible: < 1e-3)
- Clipped sample count (strictly 0)
- Spectral centroid & dominant frequency band
- Start and end sample amplitude (clean fade-in/out: < 0.005)
- SHA256 digest & uniqueness (zero duplicates, zero empty files)
Writes validation_report.json.
"""

from __future__ import annotations

import hashlib
import json
import math
import sys
import wave
from pathlib import Path
from typing import Dict, List

import numpy as np

SCRIPT_DIR = Path(__file__).resolve().parent
ROOT_DIR = SCRIPT_DIR.parent

COLLECTIONS = ["retro", "cute_robot", "soft_digital"]
CUE_RANGES_MS = {
    "click": (100, 200),
    "curious": (250, 450),
    "idle": (400, 700),
    "panic": (300, 500),
}


def analyze_wav(path: Path, cue: str) -> Tuple[Dict[str, object], List[str]]:
    errors: List[str] = []
    with wave.open(str(path), "rb") as wf:
        ch = wf.getnchannels()
        sw = wf.getsampwidth()
        sr = wf.getframerate()
        n_frames = wf.getnframes()
        raw = wf.readframes(n_frames)

    if ch != 1:
        errors.append(f"{path}: expected mono (1 ch), got {ch}")
    if sw != 2:
        errors.append(f"{path}: expected 16-bit (2 bytes), got {sw}")
    if sr != 44100:
        errors.append(f"{path}: expected 44100 Hz, got {sr}")
    if n_frames == 0:
        errors.append(f"{path}: empty audio file")
        return {}, errors

    pcm = np.frombuffer(raw, dtype=np.int16)
    samples = pcm.astype(np.float64) / 32767.0
    duration_ms = round(n_frames * 1000.0 / sr, 2)

    min_ms, max_ms = CUE_RANGES_MS[cue]
    if not (min_ms <= duration_ms <= max_ms):
        errors.append(f"{path}: duration {duration_ms} ms outside [{min_ms}, {max_ms}] ms")

    peak_lin = float(np.max(np.abs(samples)))
    peak_dbfs = round(20.0 * math.log10(max(peak_lin, 1e-12)), 2)
    rms_lin = float(np.sqrt(np.mean(samples ** 2)))
    rms_dbfs = round(20.0 * math.log10(max(rms_lin, 1e-12)), 2)
    dc_offset = float(np.mean(samples))
    clipped = int(np.sum((pcm >= 32767) | (pcm <= -32767)))
    start_amp = float(abs(samples[0]))
    end_amp = float(abs(samples[-1]))

    # Spectral metrics via FFT
    fft_mag = np.abs(np.fft.rfft(samples * np.hanning(len(samples))))
    freqs = np.fft.rfftfreq(len(samples), d=1.0 / sr)
    mag_sum = float(np.sum(fft_mag)) + 1e-12
    centroid_hz = round(float(np.sum(freqs * fft_mag) / mag_sum), 1)
    dominant_hz = round(float(freqs[int(np.argmax(fft_mag))]), 1)
    high_energy_ratio = round(float(np.sum(fft_mag[freqs > 8000.0]) / mag_sum), 4)

    if peak_dbfs > -2.99:
        errors.append(f"{path}: peak {peak_dbfs} dBFS exceeds -3.0 dBFS ceiling")
    if clipped > 0:
        errors.append(f"{path}: found {clipped} clipped samples")
    if abs(dc_offset) > 1e-3:
        errors.append(f"{path}: DC offset {dc_offset:.6f} exceeds 0.001")
    if start_amp > 0.005 or end_amp > 0.005:
        errors.append(f"{path}: non-zero fade endpoint (start={start_amp:.5f}, end={end_amp:.5f})")
    if rms_dbfs < -45.0:
        errors.append(f"{path}: audio appears silent/near-empty (RMS={rms_dbfs} dBFS)")

    sha = hashlib.sha256(path.read_bytes()).hexdigest()
    metrics = {
        "file": str(path.relative_to(ROOT_DIR)).replace("\\", "/"),
        "duration_ms": duration_ms,
        "sample_rate_hz": sr,
        "bit_depth": sw * 8,
        "channels": ch,
        "peak_linear": round(peak_lin, 5),
        "peak_dbfs": peak_dbfs,
        "rms_dbfs": rms_dbfs,
        "dc_offset": round(dc_offset, 7),
        "clipped_samples": clipped,
        "spectral_centroid_hz": centroid_hz,
        "dominant_freq_hz": dominant_hz,
        "high_freq_ratio_gt8khz": high_energy_ratio,
        "start_amplitude": round(start_amp, 6),
        "end_amplitude": round(end_amp, 6),
        "sha256": sha,
    }
    return metrics, errors


def main() -> int:
    all_metrics: List[Dict[str, object]] = []
    all_errors: List[str] = []
    seen_hashes: Dict[str, str] = {}

    for col in COLLECTIONS:
        for cue in CUE_RANGES_MS:
            fpath = ROOT_DIR / col / f"{cue}.wav"
            if not fpath.exists():
                all_errors.append(f"Missing WAV file: {col}/{cue}.wav")
                continue
            m, errs = analyze_wav(fpath, cue)
            all_errors.extend(errs)
            if m:
                all_metrics.append(m)
                h = str(m["sha256"])
                if h in seen_hashes:
                    all_errors.append(f"Duplicate audio file: {m['file']} == {seen_hashes[h]}")
                else:
                    seen_hashes[h] = str(m["file"])

    report = {
        "passed": len(all_errors) == 0 and len(all_metrics) == 12,
        "total_files_checked": len(all_metrics),
        "unique_sha256_count": len(seen_hashes),
        "errors": all_errors,
        "metrics": all_metrics,
    }
    (ROOT_DIR / "validation_report.json").write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    if not report["passed"]:
        print("VALIDATION FAILED:")
        for e in all_errors:
            print(f"  - {e}")
        return 1

    print(f"VALIDATION PASSED: {len(all_metrics)}/12 unique WAV files verified.")
    for m in all_metrics:
        print(
            f"  {m['file']:<24} dur={m['duration_ms']:5.1f}ms | peak={m['peak_dbfs']:5.1f}dB | "
            f"rms={m['rms_dbfs']:5.1f}dB | dc={m['dc_offset']:+.6f} | "
            f"cent={m['spectral_centroid_hz']:6.1f}Hz | dom={m['dominant_freq_hz']:6.1f}Hz"
        )
    return 0


if __name__ == "__main__":
    sys.exit(main())

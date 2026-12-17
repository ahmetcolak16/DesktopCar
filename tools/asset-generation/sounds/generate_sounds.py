#!/usr/bin/env python3
"""
DesktopCar Original Sound Effects Synthesizer
=============================================
Mathematically synthesizes 12 original WAV PCM sound effects (3 collections x 4 cues)
from scratch using NumPy, SciPy, and Python's standard wave module.

Zero external audio samples, zero third-party recordings, 100% deterministic (fixed seed).
Also generates waveform and spectrogram preview sheets and manifest.json.
"""

from __future__ import annotations

import hashlib
import json
import math
import wave
from pathlib import Path
from typing import Dict, List, Tuple

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
from scipy import signal

SCRIPT_DIR = Path(__file__).resolve().parent
ROOT_DIR = SCRIPT_DIR.parent
PARAMS_PATH = SCRIPT_DIR / "sound_parameters.json"
PREVIEWS_DIR = ROOT_DIR / "previews"


# ---------------------------------------------------------------------------
# Core DSP Primitives (band-limited, click-free, deterministic)
# ---------------------------------------------------------------------------
def phase_from_freq(freq: np.ndarray, sr: int) -> np.ndarray:
    return np.cumsum(2.0 * np.pi * freq / sr, dtype=np.float64)


def bandlimited_pulse(freq: np.ndarray, sr: int, duty: float = 0.25, max_hz: float = 12000.0) -> np.ndarray:
    """Additive Fourier band-limited pulse wave (zero aliasing)."""
    phase = phase_from_freq(freq, sr)
    f_max = float(np.max(freq)) if len(freq) else 440.0
    max_harm = max(1, min(24, int(min(max_hz, sr * 0.42) / max(f_max, 20.0))))
    out = np.zeros_like(phase)
    for k in range(1, max_harm + 1):
        coeff = (2.0 / (k * np.pi)) * np.sin(k * np.pi * duty)
        # Gentle Gibbs smoothing on upper harmonics
        rolloff = math.cos((k - 1) / (max_harm + 1) * (math.pi * 0.45))
        out += coeff * rolloff * np.cos(k * phase)
    return out


def bandlimited_triangle(freq: np.ndarray, sr: int, max_hz: float = 10000.0) -> np.ndarray:
    """Additive Fourier band-limited triangle wave (warm, zero aliasing)."""
    phase = phase_from_freq(freq, sr)
    f_max = float(np.max(freq)) if len(freq) else 440.0
    max_harm = max(1, min(15, int(min(max_hz, sr * 0.42) / max(f_max, 20.0))))
    out = np.zeros_like(phase)
    for k in range(1, max_harm + 1, 2):
        sign = -1.0 if ((k - 1) // 2) % 2 == 1 else 1.0
        out += sign * (8.0 / (np.pi * np.pi * k * k)) * np.sin(k * phase)
    return out


def adsr_envelope(n: int, sr: int, a_ms: float, d_ms: float, s_level: float, r_ms: float) -> np.ndarray:
    a = max(1, int(sr * a_ms / 1000.0))
    d = max(1, int(sr * d_ms / 1000.0))
    r = max(1, int(sr * r_ms / 1000.0))
    if a + d + r > n:
        scale = n / float(a + d + r)
        a = max(1, int(a * scale))
        d = max(1, int(d * scale))
        r = max(1, n - a - d)
    s = max(0, n - a - d - r)
    env = np.zeros(n, dtype=np.float64)
    # Smooth raised-cosine attack & release to prevent clicks
    env[:a] = 0.5 * (1.0 - np.cos(np.pi * np.linspace(0.0, 1.0, a, endpoint=False)))
    env[a:a + d] = 1.0 - (1.0 - s_level) * (1.0 - np.exp(-3.5 * np.linspace(0.0, 1.0, d)))
    if s > 0:
        env[a + d:a + d + s] = s_level
    if r > 0:
        env[n - r:] = s_level * 0.5 * (1.0 + np.cos(np.pi * np.linspace(0.0, 1.0, r)))
    return env


def apply_fades(x: np.ndarray, sr: int, fade_in_ms: float = 5.0, fade_out_ms: float = 18.0) -> np.ndarray:
    y = x.copy()
    fi = min(len(y) // 3, max(1, int(sr * fade_in_ms / 1000.0)))
    fo = min(len(y) // 2, max(1, int(sr * fade_out_ms / 1000.0)))
    y[:fi] *= 0.5 * (1.0 - np.cos(np.pi * np.linspace(0.0, 1.0, fi)))
    y[-fo:] *= 0.5 * (1.0 + np.cos(np.pi * np.linspace(0.0, 1.0, fo)))
    y[0] = 0.0
    y[-1] = 0.0
    return y


def butter_lowpass(x: np.ndarray, sr: int, cutoff_hz: float, order: int = 4) -> np.ndarray:
    sos = signal.butter(order, cutoff_hz, btype="low", fs=sr, output="sos")
    return signal.sosfiltfilt(sos, x)


def butter_highpass(x: np.ndarray, sr: int, cutoff_hz: float = 35.0, order: int = 2) -> np.ndarray:
    sos = signal.butter(order, cutoff_hz, btype="high", fs=sr, output="sos")
    return signal.sosfiltfilt(sos, x)


def soft_saturate(x: np.ndarray, drive: float = 1.25) -> np.ndarray:
    return np.tanh(x * drive) / math.tanh(drive)


def finalize_audio(
    x: np.ndarray,
    sr: int,
    lowpass_hz: float,
    target_peak_dbfs: float,
    max_peak_dbfs: float = -3.0,
    fade_in_ms: float = 5.0,
    fade_out_ms: float = 20.0,
) -> np.ndarray:
    y = np.asarray(x, dtype=np.float64)
    y = y - np.mean(y)
    y = butter_highpass(y, sr, cutoff_hz=35.0, order=2)
    y = butter_lowpass(y, sr, cutoff_hz=lowpass_hz, order=4)
    y = soft_saturate(y, drive=1.18)
    y = apply_fades(y, sr, fade_in_ms=fade_in_ms, fade_out_ms=fade_out_ms)
    # Remove any residual DC offset after fading while keeping endpoints cleanly zero
    y = y - np.mean(y)
    y = apply_fades(y, sr, fade_in_ms=3.0, fade_out_ms=10.0)

    peak = float(np.max(np.abs(y)))
    if peak > 1e-12:
        capped_db = min(target_peak_dbfs, max_peak_dbfs - 0.1)
        target_lin = 10.0 ** (capped_db / 20.0)
        y = y * (target_lin / peak)

    # Strict safety clamp below -3 dBFS
    hard_cap = 10.0 ** (max_peak_dbfs / 20.0)
    y = np.clip(y, -hard_cap, hard_cap)
    y[0] = 0.0
    y[-1] = 0.0
    return y


def write_wav_pcm16(path: Path, samples: np.ndarray, sr: int) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    pcm = np.round(samples * 32767.0).astype(np.int16)
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(pcm.tobytes())


# ---------------------------------------------------------------------------
# COLLECTION A — RETRO (Soft, Slow & Cozy 8-bit Chiptune)
# ---------------------------------------------------------------------------
def synth_retro_click(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    t = np.linspace(0.0, duration_ms / 1000.0, n, endpoint=False)
    # Soft, unhurried warm two-step pop (G5 -> D6)
    freq = np.where(t < 0.085, 783.99, 1174.66)
    freq = butter_lowpass(freq, sr, 95.0, order=2)
    pulse = bandlimited_pulse(freq, sr, duty=0.35, max_hz=6000.0)
    tri = bandlimited_triangle(freq * 0.5, sr, max_hz=5000.0)
    env = adsr_envelope(n, sr, a_ms=10.0, d_ms=70.0, s_level=0.45, r_ms=100.0)
    return (0.38 * pulse + 0.62 * tri) * env


def synth_retro_curious(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    t = np.linspace(0.0, duration_ms / 1000.0, n, endpoint=False)
    # Slow, gentle 3-note rising chiptune question: G4 -> B4 -> E5
    notes = [(0.0, 392.00), (0.140, 493.88), (0.280, 659.25)]
    freq = np.full(n, notes[0][1], dtype=np.float64)
    for start_s, f_val in notes:
        freq[t >= start_s] = f_val
    vib = 1.0 + 0.009 * np.sin(2.0 * np.pi * 5.5 * t) * (t >= 0.280)
    freq = butter_lowpass(freq, sr, 75.0, order=2) * vib
    pulse = bandlimited_pulse(freq, sr, duty=0.35, max_hz=5500.0)
    tri = bandlimited_triangle(freq * 0.5, sr, max_hz=4500.0)
    env = adsr_envelope(n, sr, a_ms=14.0, d_ms=130.0, s_level=0.65, r_ms=135.0)
    return (0.42 * pulse + 0.58 * tri) * env


def synth_retro_idle(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    t = np.linspace(0.0, duration_ms / 1000.0, n, endpoint=False)
    # Ultra-soft, slow retro lullaby sigh: E4 -> C4
    freq = np.where(t < 0.36, 329.63, 261.63)
    freq = butter_lowpass(freq, sr, 20.0, order=2)
    freq *= 1.0 + 0.006 * np.sin(2.0 * np.pi * 2.5 * t)
    tri = bandlimited_triangle(freq, sr, max_hz=3000.0)
    shimmer = 0.14 * np.sin(phase_from_freq(freq * 1.5, sr))
    env = adsr_envelope(n, sr, a_ms=90.0, d_ms=190.0, s_level=0.55, r_ms=260.0)
    return (0.86 * tri + shimmer) * env


def synth_retro_panic(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    t = np.linspace(0.0, duration_ms / 1000.0, n, endpoint=False)
    # Slow, cute 4-step soft retro wobble (G5 -> E5 -> F5 -> D5)
    steps = [783.99, 659.25, 698.46, 523.25]
    step_len = (duration_ms / 1000.0) / len(steps)
    freq = np.zeros(n, dtype=np.float64)
    for i, f_val in enumerate(steps):
        mask = (t >= i * step_len) & (t < (i + 1) * step_len + 1e-6)
        freq[mask] = f_val
    freq = butter_lowpass(freq, sr, 90.0, order=2)
    freq *= 1.0 + 0.011 * np.sin(2.0 * np.pi * 10.0 * t)
    pulse = bandlimited_pulse(freq, sr, duty=0.38, max_hz=5500.0)
    tri = bandlimited_triangle(freq * 0.5, sr, max_hz=4500.0)
    syllable_mod = 0.86 + 0.14 * np.abs(np.sin(np.pi * t / step_len))
    env = adsr_envelope(n, sr, a_ms=14.0, d_ms=150.0, s_level=0.62, r_ms=135.0) * syllable_mod
    return (0.40 * pulse + 0.60 * tri) * env


# ---------------------------------------------------------------------------
# COLLECTION B — CUTE ROBOT (Flagship Expressive Character!)
# ---------------------------------------------------------------------------
def fm_robot_voice(freq: np.ndarray, sr: int, mod_ratio: float, mod_index: np.ndarray) -> np.ndarray:
    """Warm expressive FM robot voice with carrier + harmonic formant sweetness."""
    c_phase = phase_from_freq(freq, sr)
    m_phase = phase_from_freq(freq * mod_ratio, sr)
    carrier = np.sin(c_phase + mod_index * np.sin(m_phase))
    harm2 = 0.22 * np.sin(2.0 * c_phase + 0.4 * mod_index * np.sin(m_phase))
    harm3 = 0.08 * np.sin(3.0 * c_phase)
    return carrier + harm2 + harm3


def synth_robot_click(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    t = np.linspace(0.0, duration_ms / 1000.0, n, endpoint=False)
    u = t / (duration_ms / 1000.0)
    # Adorable "bwoop!" upward glide with cute settle bounce
    freq = 440.0 + 540.0 * np.sin(np.pi * np.clip(u * 1.15, 0.0, 1.0)) - 120.0 * (u ** 2)
    mod_idx = 1.6 * np.exp(-u * 3.8) + 0.25
    voice = fm_robot_voice(freq, sr, mod_ratio=2.0, mod_index=mod_idx)
    # Tiny organic pop transient
    pop = 0.22 * np.sin(2.0 * np.pi * 1650.0 * t) * np.exp(-t / 0.006)
    env = adsr_envelope(n, sr, a_ms=5.0, d_ms=45.0, s_level=0.45, r_ms=65.0)
    return voice * env + pop


def synth_robot_curious(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    dur = duration_ms / 1000.0
    t = np.linspace(0.0, dur, n, endpoint=False)
    # Two-syllable living robot question: "bwee - oo-wee?!"
    split = int(n * 0.42)
    gap = int(sr * 0.022)
    n1 = max(1, split - gap // 2)
    n2 = max(1, n - split - gap // 2)

    # Syllable 1: gentle inquisitive lift (520 -> 680 Hz)
    u1 = np.linspace(0.0, 1.0, n1, endpoint=False)
    f1 = 520.0 + 160.0 * (u1 ** 1.4) + 12.0 * np.sin(2.0 * np.pi * 9.0 * u1)
    m1 = 0.9 + 0.5 * np.sin(np.pi * u1)
    s1 = fm_robot_voice(f1, sr, mod_ratio=1.5, mod_index=m1) * adsr_envelope(n1, sr, 8.0, 35.0, 0.65, 35.0)

    # Syllable 2: bright questioning rise (620 -> 1140 Hz) with cute warble
    u2 = np.linspace(0.0, 1.0, n2, endpoint=False)
    f2 = 620.0 + 520.0 * (u2 ** 1.25) + 18.0 * np.sin(2.0 * np.pi * 14.0 * u2)
    m2 = 1.15 * np.exp(-u2 * 1.4) + 0.3
    s2 = fm_robot_voice(f2, sr, mod_ratio=2.0, mod_index=m2) * adsr_envelope(n2, sr, 8.0, 50.0, 0.72, 65.0)

    out = np.zeros(n, dtype=np.float64)
    out[:n1] = s1 * 0.85
    out[n - n2:] += s2
    return out


def synth_robot_idle(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    dur = duration_ms / 1000.0
    t = np.linspace(0.0, dur, n, endpoint=False)
    u = t / dur
    # Contented breathing robot purr-hum (265 -> 248 -> 278 -> 252 Hz)
    freq = 258.0 + 16.0 * np.sin(2.0 * np.pi * 1.25 * u) - 8.0 * u
    # Warm gentle purr amplitude modulation (~17 Hz)
    purr_am = 0.84 + 0.16 * np.sin(2.0 * np.pi * 17.0 * t)
    mod_idx = 0.45 + 0.25 * np.sin(np.pi * u)
    voice = fm_robot_voice(freq, sr, mod_ratio=1.5, mod_index=mod_idx)
    # Soft fifth overtone whisper
    fifth = 0.16 * np.sin(phase_from_freq(freq * 1.498, sr))
    env = adsr_envelope(n, sr, a_ms=70.0, d_ms=160.0, s_level=0.62, r_ms=210.0) * purr_am
    return (0.85 * voice + fifth) * env


def synth_robot_panic(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    dur = duration_ms / 1000.0
    t = np.linspace(0.0, dur, n, endpoint=False)
    # Expressive startled yelp + 3 cute panicked warble syllables ("eep! bwa-bwa-bwa!")
    seg_edges = [0.0, 0.095, 0.205, 0.315, dur]
    out = np.zeros(n, dtype=np.float64)
    specs = [
        (600.0, 1220.0, 1.5, 1.3),   # Startled upward "eep!"
        (960.0, 690.0, 2.0, 1.1),    # Rapid downward warble 1
        (880.0, 610.0, 2.0, 1.0),    # Rapid downward warble 2
        (780.0, 520.0, 1.5, 0.85),   # Rapid downward settle 3
    ]
    for idx, (f_start, f_end, ratio, m_peak) in enumerate(specs):
        i0 = int(seg_edges[idx] * sr)
        i1 = min(n, int(seg_edges[idx + 1] * sr))
        m = i1 - i0
        if m <= 1:
            continue
        u = np.linspace(0.0, 1.0, m, endpoint=False)
        wobble = 26.0 * np.sin(2.0 * np.pi * 22.0 * u)
        freq = f_start + (f_end - f_start) * (u ** 0.85) + wobble
        mod_idx = np.full(m, m_peak) * (1.0 - 0.35 * u)
        seg = fm_robot_voice(freq, sr, mod_ratio=ratio, mod_index=mod_idx)
        seg_env = adsr_envelope(m, sr, a_ms=5.0, d_ms=25.0, s_level=0.72, r_ms=24.0)
        out[i0:i1] += seg * seg_env * (1.0 if idx == 0 else 0.92 - 0.08 * idx)
    return out


# ---------------------------------------------------------------------------
# COLLECTION C — SOFT DIGITAL (Modern Premium Minimal UI)
# ---------------------------------------------------------------------------
def synth_soft_click(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    t = np.linspace(0.0, duration_ms / 1000.0, n, endpoint=False)
    # Silky glass droplet tap: subtle upward lift 780 -> 1040 Hz
    freq = 780.0 + 260.0 * (1.0 - np.exp(-t / 0.018))
    p = phase_from_freq(freq, sr)
    tone = 0.78 * np.sin(p) + 0.18 * np.sin(2.0 * p) + 0.04 * np.sin(3.0 * p)
    env = np.exp(-t / 0.036) * (1.0 - np.exp(-t / 0.0025))
    return tone * env


def synth_soft_curious(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    t = np.linspace(0.0, duration_ms / 1000.0, n, endpoint=False)
    # Warm modern ascending fifth chime: E5 (659.25) -> B5 (987.77) + gentle bell shimmer
    n_delay = int(sr * 0.105)
    t1 = t
    e1 = np.exp(-t1 / 0.115) * (1.0 - np.exp(-t1 / 0.006))
    s1 = (0.80 * np.sin(2.0 * np.pi * 659.25 * t1) + 0.16 * np.sin(2.0 * np.pi * 1318.5 * t1)) * e1

    s2 = np.zeros(n, dtype=np.float64)
    if n_delay < n:
        t2 = t[:n - n_delay]
        e2 = np.exp(-t2 / 0.135) * (1.0 - np.exp(-t2 / 0.006))
        s2[n_delay:] = (
            0.78 * np.sin(2.0 * np.pi * 987.77 * t2)
            + 0.18 * np.sin(2.0 * np.pi * 1975.53 * t2)
            + 0.06 * np.sin(2.0 * np.pi * 1479.98 * t2)
        ) * e2
    return 0.65 * s1 + 0.78 * s2


def synth_soft_idle(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    dur = duration_ms / 1000.0
    t = np.linspace(0.0, dur, n, endpoint=False)
    # Warm peaceful major-7th ambient swell (C4 + G4 + soft E5)
    bell_env = np.sin(np.pi * t / dur) ** 1.6
    c4 = 0.58 * np.sin(2.0 * np.pi * 261.63 * t)
    g4 = 0.30 * np.sin(2.0 * np.pi * 392.00 * t)
    e5 = 0.12 * np.sin(2.0 * np.pi * 659.25 * t) * np.clip((t / dur) * 1.4, 0.0, 1.0)
    return (c4 + g4 + e5) * bell_env


def synth_soft_panic(sr: int, duration_ms: int, rng: np.random.Generator) -> np.ndarray:
    n = int(sr * duration_ms / 1000.0)
    dur = duration_ms / 1000.0
    # Three silky quick descending-flutter pulses (urgent but soft & pleasant)
    pulses = [(0.0, 0.125, 880.0, 659.25), (0.125, 0.255, 783.99, 587.33), (0.255, dur, 698.46, 523.25)]
    out = np.zeros(n, dtype=np.float64)
    for t0, t1, f_hi, f_lo in pulses:
        i0, i1 = int(t0 * sr), min(n, int(t1 * sr))
        m = i1 - i0
        if m <= 1:
            continue
        u = np.linspace(0.0, 1.0, m, endpoint=False)
        freq = f_hi + (f_lo - f_hi) * (u ** 0.9) + 12.0 * np.sin(2.0 * np.pi * 16.0 * u)
        p = phase_from_freq(freq, sr)
        tone = 0.78 * np.sin(p) + 0.18 * np.sin(2.0 * p) + 0.05 * np.sin(3.0 * p)
        env = adsr_envelope(m, sr, a_ms=6.0, d_ms=35.0, s_level=0.55, r_ms=38.0)
        out[i0:i1] += tone * env
    return out


SYNTH_DISPATCH = {
    ("retro", "click"): synth_retro_click,
    ("retro", "curious"): synth_retro_curious,
    ("retro", "idle"): synth_retro_idle,
    ("retro", "panic"): synth_retro_panic,
    ("cute_robot", "click"): synth_robot_click,
    ("cute_robot", "curious"): synth_robot_curious,
    ("cute_robot", "idle"): synth_robot_idle,
    ("cute_robot", "panic"): synth_robot_panic,
    ("soft_digital", "click"): synth_soft_click,
    ("soft_digital", "curious"): synth_soft_curious,
    ("soft_digital", "idle"): synth_soft_idle,
    ("soft_digital", "panic"): synth_soft_panic,
}


# ---------------------------------------------------------------------------
# Visual Inspection Plots (Waveforms & Spectrograms)
# ---------------------------------------------------------------------------
def generate_visual_previews(audio_map: Dict[Tuple[str, str], np.ndarray], sr: int) -> None:
    PREVIEWS_DIR.mkdir(parents=True, exist_ok=True)
    collections = ["retro", "cute_robot", "soft_digital"]
    col_titles = {"retro": "A — Retro", "cute_robot": "B — Cute Robot", "soft_digital": "C — Soft Digital"}
    cues = ["click", "curious", "idle", "panic"]
    colors = {"retro": "#FFD45C", "cute_robot": "#49D6D0", "soft_digital": "#9974F5"}

    # 1) waveforms.png (4 rows x 3 cols)
    fig, axes = plt.subplots(4, 3, figsize=(14, 10), facecolor="#151826")
    fig.suptitle("DesktopCar Custom Sound Effects — Waveforms (44.1 kHz, 16-bit Mono)", color="#FFF6E5", fontsize=14, fontweight="bold")
    for r, cue in enumerate(cues):
        for c_i, col in enumerate(collections):
            ax = axes[r, c_i]
            ax.set_facecolor("#1E2235")
            y = audio_map[(col, cue)]
            t_ms = np.arange(len(y)) * 1000.0 / sr
            ax.plot(t_ms, y, color=colors[col], linewidth=0.9)
            ax.axhline(0.7079, color="#F04452", linestyle="--", linewidth=0.6, alpha=0.65)
            ax.axhline(-0.7079, color="#F04452", linestyle="--", linewidth=0.6, alpha=0.65)
            ax.set_ylim(-0.85, 0.85)
            ax.tick_params(colors="#A8B4C8", labelsize=8)
            for spine in ax.spines.values():
                spine.set_color("#353C58")
            if r == 0:
                ax.set_title(col_titles[col], color="#FFF6E5", fontsize=11, fontweight="bold")
            if c_i == 0:
                ax.set_ylabel(f"{cue}.wav", color="#FFD45C", fontsize=10, fontweight="bold")
            if r == 3:
                ax.set_xlabel("Time (ms)", color="#A8B4C8", fontsize=8)
            peak_db = 20.0 * math.log10(max(float(np.max(np.abs(y))), 1e-12))
            ax.text(0.98, 0.88, f"{len(y)*1000.0/sr:.0f} ms | {peak_db:.1f} dBFS",
                    transform=ax.transAxes, ha="right", va="top", color="#E2E8F0", fontsize=7.5)
    plt.tight_layout(rect=[0, 0, 1, 0.96])
    fig.savefig(PREVIEWS_DIR / "waveforms.png", dpi=130, facecolor=fig.get_facecolor())
    plt.close(fig)

    # 2) spectrograms.png (4 rows x 3 cols)
    fig, axes = plt.subplots(4, 3, figsize=(14, 10), facecolor="#151826")
    fig.suptitle("DesktopCar Custom Sound Effects — Spectrograms (0–8 kHz)", color="#FFF6E5", fontsize=14, fontweight="bold")
    for r, cue in enumerate(cues):
        for c_i, col in enumerate(collections):
            ax = axes[r, c_i]
            ax.set_facecolor("#101320")
            y = audio_map[(col, cue)]
            f_hz, t_s, sxx = signal.spectrogram(y, fs=sr, nperseg=512, noverlap=448, window="hann")
            sxx_db = 10.0 * np.log10(np.maximum(sxx, 1e-12))
            ax.pcolormesh(t_s * 1000.0, f_hz / 1000.0, sxx_db, shading="gouraud", cmap="magma", vmin=-90, vmax=-20)
            ax.set_ylim(0, 8.0)
            ax.tick_params(colors="#A8B4C8", labelsize=8)
            for spine in ax.spines.values():
                spine.set_color("#353C58")
            if r == 0:
                ax.set_title(col_titles[col], color="#FFF6E5", fontsize=11, fontweight="bold")
            if c_i == 0:
                ax.set_ylabel(f"{cue}.wav (kHz)", color="#FFD45C", fontsize=9, fontweight="bold")
            if r == 3:
                ax.set_xlabel("Time (ms)", color="#A8B4C8", fontsize=8)
    plt.tight_layout(rect=[0, 0, 1, 0.96])
    fig.savefig(PREVIEWS_DIR / "spectrograms.png", dpi=130, facecolor=fig.get_facecolor())
    plt.close(fig)


def sha256_file(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main() -> None:
    params = json.loads(PARAMS_PATH.read_text(encoding="utf-8"))
    sr = int(params["sample_rate"])
    max_peak_dbfs = float(params["max_peak_dbfs"])
    base_seed = int(params["seed"])

    audio_map: Dict[Tuple[str, str], np.ndarray] = {}
    manifest_entries: List[Dict[str, object]] = []

    for col_idx, (col_name, col_cfg) in enumerate(params["collections"].items()):
        for cue_idx, (cue_name, cue_cfg) in enumerate(col_cfg["sounds"].items()):
            rng = np.random.default_rng(base_seed + col_idx * 100 + cue_idx)
            synth_fn = SYNTH_DISPATCH[(col_name, cue_name)]
            raw = synth_fn(sr, int(cue_cfg["duration_ms"]), rng)
            final = finalize_audio(
                raw,
                sr=sr,
                lowpass_hz=float(cue_cfg["lowpass_hz"]),
                target_peak_dbfs=float(cue_cfg["target_peak_dbfs"]),
                max_peak_dbfs=max_peak_dbfs,
            )
            out_path = ROOT_DIR / col_name / f"{cue_name}.wav"
            write_wav_pcm16(out_path, final, sr)
            audio_map[(col_name, cue_name)] = final
            manifest_entries.append({
                "collection": col_name,
                "cue": cue_name,
                "path": f"{col_name}/{cue_name}.wav",
                "duration_ms": int(cue_cfg["duration_ms"]),
                "sample_rate": sr,
                "bit_depth": 16,
                "channels": 1,
                "sha256": sha256_file(out_path),
            })

    generate_visual_previews(audio_map, sr)

    manifest = {
        "name": "DesktopCar Custom Synthesized Sound Effects",
        "version": params["version"],
        "origin": "100% mathematically synthesized from scratch in Python (NumPy, SciPy, wave). No external audio samples or third-party recordings used.",
        "deterministic_seed": base_seed,
        "format": {
            "container": "WAV PCM",
            "sample_rate_hz": sr,
            "bit_depth": 16,
            "channels": 1,
            "max_peak_dbfs": max_peak_dbfs,
        },
        "libraries": ["numpy", "scipy", "wave", "matplotlib"],
        "sounds": manifest_entries,
    }
    (ROOT_DIR / "manifest.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"Synthesized {len(manifest_entries)} WAV files, waveforms.png, spectrograms.png, and manifest.json.")


if __name__ == "__main__":
    main()

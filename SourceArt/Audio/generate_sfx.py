"""Synthesizes the game's placeholder sound effects (no recordings): filtered noise, damped resonances
(metal, wood, bone), pitch sweeps and volume envelopes. Several variations of each sound (different seeds).

usage: python generate_sfx.py <Assets/_Project/Audio folder>
Writes 16-bit 44.1 kHz mono WAVs into SFX/<Category>/ and Music/. Safe to run again (overwrites).
"""
import os
import sys
import wave

import numpy as np

SR = 44100
OUT = sys.argv[1]


# ========================================================
# BUILDING BLOCKS
# ========================================================

def samples(seconds):
    return int(seconds * SR)


def time(n):
    return np.arange(n) / SR


def filt(x, lo=None, hi=None, order=2, peaks=None):
    """Frequency-domain filter: high pass at lo, low pass at hi, plus resonant peaks [(freq, width, gain)]."""
    spectrum = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    gain = np.ones_like(f)
    if hi:
        gain *= 1 / np.sqrt(1 + (f / hi) ** (2 * order))
    if lo:
        gain *= 1 / np.sqrt(1 + (lo / np.maximum(f, 1e-3)) ** (2 * order))
    if peaks:
        shape = np.zeros_like(f)
        for freq, width, amount in peaks:
            shape += amount * np.exp(-0.5 * ((f - freq) / width) ** 2)
        gain *= 0.15 + shape
    return np.fft.irfft(spectrum * gain, n=len(x))


def env(n, attack=0.002, decay=0.1, hold=0.0):
    """Fast rise, optional hold, exponential fall."""
    t = time(n)
    rise = np.clip(t / max(attack, 1e-5), 0, 1)
    fall = np.where(t < attack + hold, 1.0, np.exp(-(t - attack - hold) / max(decay, 1e-5)))
    return rise * fall


def mode(n, freq, decay, amp=1.0, start=0.0, rng=None):
    """A damped resonance (struck metal, wood, bone)."""
    out = np.zeros(n)
    s = samples(start)
    if s >= n:
        return out
    t = time(n - s)
    phase = rng.uniform(0, 2 * np.pi) if rng is not None else 0.0
    out[s:] = amp * np.sin(2 * np.pi * freq * t + phase) * np.exp(-t / decay)
    return out


def sweep(n, f0, f1, decay, amp=1.0):
    """Sine gliding from f0 to f1 (a low thump that drops in pitch)."""
    t = time(n)
    freq = f1 + (f0 - f1) * np.exp(-t / (decay * 0.5))
    return amp * np.sin(2 * np.pi * np.cumsum(freq) / SR) * np.exp(-t / decay)


def burst(n, rng, lo=None, hi=None, attack=0.001, decay=0.05, amp=1.0, start=0.0, hold=0.0):
    """Filtered noise with an envelope, placed at `start` seconds."""
    out = np.zeros(n)
    s = samples(start)
    if s >= n:
        return out
    noise = filt(rng.standard_normal(n - s), lo, hi)
    noise /= np.max(np.abs(noise)) + 1e-9
    out[s:] = amp * noise * env(n - s, attack, decay, hold)
    return out


def crackle(n, rng, density, length, lo=1500, hi=7000, amp=1.0, start=0.0):
    """Many tiny random pops (splatter, splinters, sizzle)."""
    out = np.zeros(n)
    pops = int(density * length)
    for _ in range(pops):
        at = start + rng.uniform(0, length)
        size = rng.uniform(0.002, 0.012)
        out += burst(n, rng, lo, hi, 0.0005, size, amp * rng.uniform(0.2, 1.0) * np.exp(-(at - start) / length), at)
    return out


def glottal(n, pitch_from, pitch_to, jitter, rng):
    """A throat buzz: sawtooth with a falling pitch and some wobble (voice source)."""
    t = time(n)
    pitch = np.linspace(pitch_from, pitch_to, n) * (1 + jitter * np.convolve(rng.standard_normal(n), np.ones(800) / 800, 'same') * 20)
    phase = np.cumsum(pitch) / SR
    return 2 * (phase % 1.0) - 1


def saturate(x, drive=2.0):
    return np.tanh(x * drive) / np.tanh(drive)


def fade(x, inn=0.002, out=0.02):
    n = len(x)
    a, b = min(samples(inn), n // 2), min(samples(out), n // 2)
    if a:
        x[:a] *= np.linspace(0, 1, a)
    if b:
        x[-b:] *= np.linspace(1, 0, b)
    return x


def loopable(x, overlap):
    """Crossfades the extra tail into the head, so the clip loops without a click."""
    o = samples(overlap)
    body, tail = x[:-o].copy(), x[-o:]
    ramp = np.linspace(0, 1, o)
    body[:o] = body[:o] * ramp + tail * (1 - ramp)
    return body


def write(folder, name, x, peak=0.9):
    x = np.nan_to_num(x)
    x = x / (np.max(np.abs(x)) + 1e-9) * peak
    path = os.path.join(OUT, folder)
    os.makedirs(path, exist_ok=True)
    with wave.open(os.path.join(path, name + '.wav'), 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((x * 32767).astype(np.int16).tobytes())
    print(f'{folder}/{name}.wav  {len(x) / SR:.2f} s')


# ========================================================
# WEAPON
# ========================================================

def gunshot(rng):
    n = samples(1.2)
    crack = burst(n, rng, lo=2500, decay=0.004, amp=1.0)
    body = burst(n, rng, hi=1800, decay=0.07, amp=0.9)
    thump = sweep(n, 140 * rng.uniform(0.9, 1.1), 55, 0.12, amp=0.9)
    tail = burst(n, rng, lo=150, hi=900, attack=0.01, decay=0.35, amp=0.25)
    mech = mode(n, 3400 * rng.uniform(0.95, 1.05), 0.03, 0.15, rng=rng)
    return fade(saturate(crack + body + thump + tail + mech, 2.5))


def dry_fire(rng):
    n = samples(0.25)
    x = burst(n, rng, lo=3000, decay=0.003)
    x += mode(n, 2100 * rng.uniform(0.95, 1.05), 0.025, 0.5, rng=rng)
    x += mode(n, 3600 * rng.uniform(0.95, 1.05), 0.018, 0.35, rng=rng)
    x += burst(n, rng, lo=2500, decay=0.003, amp=0.6, start=0.035) + mode(n, 2800, 0.02, 0.3, 0.035, rng)
    return fade(x)


def mag_out(rng):
    n = samples(0.45)
    click = burst(n, rng, lo=2500, decay=0.004) + mode(n, 2600 * rng.uniform(0.95, 1.05), 0.03, 0.4, rng=rng)
    slide = burst(n, rng, lo=1800, hi=5500, attack=0.03, decay=0.06, amp=0.45, start=0.02, hold=0.05)
    knock = mode(n, 420, 0.05, 0.3, 0.16, rng)
    return fade(click + slide + knock)


def mag_in(rng):
    n = samples(0.4)
    slide = burst(n, rng, lo=1500, hi=5000, attack=0.02, decay=0.04, amp=0.4, hold=0.04)
    seat = burst(n, rng, lo=2000, decay=0.005, amp=1.0, start=0.1)
    seat += mode(n, 190 * rng.uniform(0.9, 1.1), 0.06, 0.7, 0.1, rng)
    seat += mode(n, 3100 * rng.uniform(0.95, 1.05), 0.03, 0.4, 0.1, rng)
    latch = burst(n, rng, lo=3000, decay=0.003, amp=0.6, start=0.125) + mode(n, 4200, 0.02, 0.3, 0.125, rng)
    return fade(slide + seat + latch)


def slide_rack(rng):
    n = samples(0.5)
    back = burst(n, rng, lo=1500, hi=6000, attack=0.01, decay=0.03, amp=0.5, hold=0.06)
    catch = burst(n, rng, lo=2500, decay=0.004, amp=0.7, start=0.08) + mode(n, 2300, 0.03, 0.4, 0.08, rng)
    forward = burst(n, rng, lo=1500, hi=6000, attack=0.005, decay=0.02, amp=0.5, start=0.2, hold=0.03)
    snap = burst(n, rng, lo=1800, decay=0.006, amp=1.0, start=0.25)
    snap += mode(n, 1700 * rng.uniform(0.95, 1.05), 0.05, 0.6, 0.25, rng) + mode(n, 3900, 0.03, 0.4, 0.25, rng)
    return fade(back + catch + forward + snap)


def shell_casing(rng):
    n = samples(0.9)
    x = np.zeros(n)
    at, amp = 0.0, 1.0
    for _ in range(rng.integers(3, 5)):
        for freq in (4300, 6900, 9200):
            x += mode(n, freq * rng.uniform(0.97, 1.03), rng.uniform(0.08, 0.2), amp * rng.uniform(0.4, 1.0), at, rng)
        x += burst(n, rng, lo=4000, decay=0.002, amp=amp * 0.5, start=at)
        at += rng.uniform(0.06, 0.16) * amp + 0.03
        amp *= rng.uniform(0.4, 0.6)
    return fade(x)


# ========================================================
# PLAYER
# ========================================================

def footstep(rng, run=False):
    n = samples(0.35)
    heel = burst(n, rng, hi=700, decay=0.03 if run else 0.045, amp=1.0)
    heel += mode(n, rng.uniform(80, 110), 0.035, 0.8, rng=rng)
    scuff = burst(n, rng, lo=900, hi=3500, attack=0.005, decay=0.03, amp=0.35 if run else 0.25, start=0.015)
    toe = burst(n, rng, hi=900, decay=0.025, amp=0.5, start=rng.uniform(0.05, 0.08) if not run else 0.035)
    return fade(saturate(heel + scuff + toe, 1.5 if run else 1.0))


def breathing(rng):
    n = samples(2.6)
    x = np.zeros(n)
    at = 0.0
    while at < 2.3:
        inhale = rng.uniform(0.22, 0.3)
        exhale = rng.uniform(0.28, 0.38)
        x += burst(n, rng, lo=600, hi=2600, attack=inhale * 0.7, decay=0.05, amp=0.5, start=at)
        x += filt(burst(n, rng, lo=300, hi=1800, attack=0.03, decay=exhale * 0.5, amp=0.8, start=at + inhale),
                  peaks=[(700, 250, 1.0), (1200, 300, 0.6)])
        at += inhale + exhale + rng.uniform(0.02, 0.08)
    return fade(x, 0.01, 0.1)


def player_pain(rng):
    n = samples(0.45)
    voice = glottal(n, rng.uniform(150, 175), rng.uniform(100, 120), 0.02, rng)
    voice = filt(voice, lo=80, hi=4000, peaks=[(650, 120, 1.0), (1080, 150, 0.7), (2500, 300, 0.35)])
    breath = burst(n, rng, lo=800, hi=4000, decay=0.2, amp=0.15)
    return fade(saturate((voice / np.max(np.abs(voice))) * env(n, 0.015, 0.14, 0.08) + breath, 1.5), 0.005, 0.05)


# ========================================================
# HOLLOW
# ========================================================

def door_bash(rng):
    n = samples(0.9)
    x = burst(n, rng, hi=1500, decay=0.05, amp=1.0)
    for freq, decay, amp in ((70, 0.25, 1.0), (115, 0.18, 0.7), (170, 0.12, 0.5), (420, 0.08, 0.3), (780, 0.05, 0.2)):
        x += mode(n, freq * rng.uniform(0.92, 1.08), decay, amp, rng=rng)
    x += burst(n, rng, lo=300, hi=2500, attack=0.005, decay=0.12, amp=0.25, start=0.01)
    return fade(saturate(x, 2.0))


def door_break(rng):
    n = samples(1.6)
    x = door_bash(rng)[:n] if samples(0.9) >= n else np.pad(door_bash(rng), (0, n - samples(0.9)))
    x += crackle(n, rng, 160, 0.45, lo=1200, hi=7000, amp=0.6, start=0.02)
    x += burst(n, rng, lo=200, hi=3000, attack=0.02, decay=0.4, amp=0.4, start=0.05)
    x += mode(n, 90, 0.4, 0.5, 0.35, rng) + burst(n, rng, hi=800, decay=0.1, amp=0.6, start=0.35)
    return fade(saturate(x, 1.8))


def body_fall(rng):
    n = samples(1.0)
    x = burst(n, rng, hi=350, decay=0.09, amp=1.0) + sweep(n, 90, 45, 0.15, 0.8)
    second = rng.uniform(0.1, 0.18)
    x += burst(n, rng, hi=500, decay=0.06, amp=0.6, start=second) + mode(n, 70, 0.1, 0.5, second, rng)
    x += burst(n, rng, lo=400, hi=2500, attack=0.01, decay=0.12, amp=0.2, start=0.02)
    x += burst(n, rng, hi=600, decay=0.04, amp=0.3, start=second + rng.uniform(0.12, 0.2))
    return fade(saturate(x, 1.5))


def zombie_step(rng):
    n = samples(0.7)
    drag = burst(n, rng, lo=250, hi=1600, attack=0.12, decay=0.15, amp=0.5, hold=0.12)
    thud = burst(n, rng, hi=500, decay=0.05, amp=1.0, start=0.3) + mode(n, rng.uniform(70, 95), 0.05, 0.7, 0.3, rng)
    return fade(drag + thud, 0.01, 0.05)


def growl(rng):
    n = samples(rng.uniform(1.4, 2.0))
    base = rng.uniform(70, 95)
    voice = glottal(n, base * 1.15, base * 0.85, 0.05, rng)
    rough = 1 + 0.5 * np.sin(2 * np.pi * rng.uniform(22, 32) * time(n))
    voice = voice * rough
    voice = filt(voice, lo=60, hi=3500, peaks=[(rng.uniform(450, 600), 110, 1.0), (rng.uniform(850, 1050), 140, 0.8), (2300, 300, 0.3)])
    voice /= np.max(np.abs(voice)) + 1e-9
    rasp = burst(n, rng, lo=900, hi=4500, attack=0.15, decay=0.6, amp=0.35, hold=0.3)
    shape = env(n, 0.18, n / SR * 0.35, n / SR * 0.3)
    return fade(saturate(voice * shape + rasp, 2.2), 0.02, 0.2)


def bite(rng):
    n = samples(0.6)
    teeth = burst(n, rng, lo=2500, decay=0.004) + mode(n, 3100, 0.015, 0.5, rng=rng)
    teeth += burst(n, rng, lo=2500, decay=0.004, amp=0.8, start=0.05) + mode(n, 2700, 0.015, 0.4, 0.05, rng)
    squish = burst(n, rng, lo=200, hi=2200, attack=0.01, decay=0.12, amp=0.7, start=0.06)
    squish *= 1 + 0.6 * np.sin(2 * np.pi * 30 * time(n))
    tear = crackle(n, rng, 120, 0.25, lo=800, hi=5000, amp=0.4, start=0.1)
    return fade(teeth + squish + tear)


# ========================================================
# GORE
# ========================================================

def flesh_hit(rng):
    n = samples(0.45)
    thwack = burst(n, rng, hi=1500, decay=0.04, amp=1.0) + mode(n, rng.uniform(110, 140), 0.05, 0.8, rng=rng)
    splatter = crackle(n, rng, 220, 0.18, lo=1500, hi=6000, amp=0.45, start=0.01)
    return fade(saturate(thwack + splatter, 1.8))


def limb_tear(rng):
    n = samples(1.0)
    rip = burst(n, rng, lo=300, hi=3000, attack=0.15, decay=0.08, amp=0.7, hold=0.15)
    rip *= 1 + 0.8 * np.sign(np.sin(2 * np.pi * rng.uniform(35, 55) * time(n))) * rng.uniform(0.3, 0.6)
    rip += crackle(n, rng, 260, 0.35, lo=700, hi=5000, amp=0.5)
    snap = burst(n, rng, lo=1000, decay=0.006, amp=0.9, start=0.3) + mode(n, 1300, 0.03, 0.5, 0.3, rng)
    squish = burst(n, rng, lo=150, hi=1500, attack=0.01, decay=0.15, amp=0.6, start=0.32)
    return fade(saturate(rip + snap + squish, 1.6))


def head_burst(rng):
    n = samples(1.4)
    boom = sweep(n, 160, 50, 0.2, 1.0) + burst(n, rng, hi=1200, decay=0.08, amp=1.0)
    wet = burst(n, rng, lo=150, hi=4000, attack=0.003, decay=0.25, amp=0.7)
    crunch = sum(mode(n, f * rng.uniform(0.9, 1.1), 0.04, 0.3, rng.uniform(0, 0.03), rng) for f in (900, 1500, 2300))
    splatter = crackle(n, rng, 300, 0.6, lo=1200, hi=6500, amp=0.6, start=0.02)
    return fade(saturate(boom + wet + crunch + splatter, 2.2))


def gib_splat(rng):
    n = samples(0.4)
    x = burst(n, rng, hi=1200, decay=0.035, amp=1.0) + crackle(n, rng, 180, 0.1, lo=1200, hi=5000, amp=0.5)
    return fade(saturate(x, 1.5))


def blood_gush(rng):
    n = samples(1.6)
    flow = burst(n, rng, lo=350, hi=2600, attack=0.05, decay=0.6, amp=0.8, hold=0.3)
    gurgle = np.cumsum(rng.standard_normal(n))
    gurgle = filt(gurgle - gurgle.mean(), hi=12)
    gurgle = 0.6 + 0.4 * gurgle / (np.max(np.abs(gurgle)) + 1e-9)
    bubbles = crackle(n, rng, 60, 1.2, lo=500, hi=2500, amp=0.3)
    return fade(flow * gurgle + bubbles, 0.01, 0.2)


# ========================================================
# DOORS
# ========================================================

def door_creak(rng):
    n = samples(rng.uniform(1.0, 1.5))
    t = time(n)
    rate = np.interp(t, [0, t[-1] * 0.4, t[-1]], [rng.uniform(35, 50), rng.uniform(90, 130), rng.uniform(55, 75)])
    phase = np.cumsum(rate) / SR
    pulses = (np.diff(np.floor(phase), prepend=0) > 0).astype(float)
    pulses += 0.05 * rng.standard_normal(n)
    x = filt(pulses, lo=150, hi=4000, peaks=[(310, 40, 1.0), (720, 60, 0.8), (1350, 90, 0.5), (2400, 150, 0.25)])
    return fade(x * env(n, 0.08, n / SR * 0.4, n / SR * 0.4), 0.02, 0.1)


def door_slam(rng):
    n = samples(1.0)
    x = burst(n, rng, hi=1800, decay=0.04, amp=1.0)
    for freq, decay, amp in ((95, 0.2, 0.9), (160, 0.15, 0.6), (330, 0.09, 0.4), (650, 0.05, 0.3)):
        x += mode(n, freq * rng.uniform(0.92, 1.08), decay, amp, rng=rng)
    x += burst(n, rng, lo=2500, decay=0.004, amp=0.6, start=0.04) + mode(n, 2900, 0.04, 0.4, 0.04, rng)
    return fade(saturate(x, 1.8))


def latch(rng):
    n = samples(0.3)
    x = burst(n, rng, lo=2500, decay=0.003) + mode(n, 2500 * rng.uniform(0.95, 1.05), 0.03, 0.5, rng=rng)
    x += mode(n, 4100, 0.02, 0.3, rng=rng)
    x += burst(n, rng, lo=2500, decay=0.003, amp=0.5, start=0.06) + mode(n, 3300, 0.02, 0.3, 0.06, rng)
    return fade(x)


# ========================================================
# AMBIENCE (Music folder)
# ========================================================

def drone(rng):
    length, overlap = 20.0, 2.0
    n = samples(length + overlap)
    t = time(n)
    x = np.zeros(n)
    for freq, amp in ((41.2, 1.0), (41.2 * 1.006, 0.8), (61.7, 0.5), (82.4 * 0.997, 0.35), (123.5, 0.15)):
        wobble = 1 + 0.002 * np.sin(2 * np.pi * rng.uniform(0.05, 0.12) * t)
        x += amp * np.sin(2 * np.pi * np.cumsum(freq * wobble) / SR)
    air = filt(rng.standard_normal(n), lo=80, hi=600)
    air /= np.max(np.abs(air))
    swell = 0.6 + 0.4 * np.sin(2 * np.pi * (1 / 11) * t)
    x = x / np.max(np.abs(x)) * swell + 0.25 * air * (0.5 + 0.5 * np.sin(2 * np.pi * (1 / 7) * t))
    return loopable(x, overlap)


def hum(rng):
    length, overlap = 10.0, 1.0
    n = samples(length + overlap)
    t = time(n)
    x = sum(a * np.sin(2 * np.pi * f * t) for f, a in ((60, 1.0), (120, 0.6), (180, 0.35), (240, 0.25), (300, 0.1)))
    buzz = filt(rng.standard_normal(n), lo=2000, hi=8000) * (0.5 + 0.5 * np.sign(np.sin(2 * np.pi * 120 * t)))
    buzz /= np.max(np.abs(buzz))
    flicker = 1 - 0.15 * (filt(rng.standard_normal(n), hi=3) > 0.4)
    return loopable((x / np.max(np.abs(x)) + 0.08 * buzz) * flicker, overlap)


def stinger(rng):
    n = samples(4.0)
    t = time(n)
    x = np.zeros(n)
    root = rng.uniform(52, 62)
    for ratio in (1, 1.06, 1.41, 1.5, 2.12, 2.83):
        f = root * ratio * rng.uniform(0.995, 1.005)
        x += np.sign(np.sin(2 * np.pi * f * t)) * 0.3 + np.sin(2 * np.pi * f * 2 * t) * 0.2
    x = filt(x, hi=2500) * env(n, 0.01, 1.2, 0.2)
    boom = sweep(n, 120, 35, 0.8, 1.2)
    screech = np.sin(2 * np.pi * np.cumsum(np.linspace(1800, 2600, n)) / SR) * env(n, 0.05, 0.8) * 0.15
    return fade(saturate(x + boom + screech, 1.6), 0.005, 0.5)


# ========================================================

SOUNDS = [
    ('SFX/Weapon', 'SFX_Pistol_Shot', gunshot, 3),
    ('SFX/Weapon', 'SFX_Pistol_DryFire', dry_fire, 2),
    ('SFX/Weapon', 'SFX_Pistol_MagOut', mag_out, 2),
    ('SFX/Weapon', 'SFX_Pistol_MagIn', mag_in, 2),
    ('SFX/Weapon', 'SFX_Pistol_SlideRack', slide_rack, 2),
    ('SFX/Weapon', 'SFX_Pistol_Casing', shell_casing, 3),
    ('SFX/Player', 'SFX_Player_Step', lambda r: footstep(r, False), 4),
    ('SFX/Player', 'SFX_Player_StepRun', lambda r: footstep(r, True), 4),
    ('SFX/Player', 'SFX_Player_Breathing', breathing, 2),
    ('SFX/Player', 'SFX_Player_Pain', player_pain, 3),
    ('SFX/Hollow', 'SFX_Door_Bash', door_bash, 3),
    ('SFX/Hollow', 'SFX_Door_Break', door_break, 2),
    ('SFX/Hollow', 'SFX_Hollow_BodyFall', body_fall, 3),
    ('SFX/Hollow', 'SFX_Hollow_Step', zombie_step, 4),
    ('SFX/Hollow', 'SFX_Hollow_Growl', growl, 3),
    ('SFX/Hollow', 'SFX_Hollow_Bite', bite, 2),
    ('SFX/Gore', 'SFX_Gore_FleshHit', flesh_hit, 4),
    ('SFX/Gore', 'SFX_Gore_LimbTear', limb_tear, 3),
    ('SFX/Gore', 'SFX_Gore_HeadBurst', head_burst, 2),
    ('SFX/Gore', 'SFX_Gore_Splat', gib_splat, 4),
    ('SFX/Gore', 'SFX_Gore_BloodGush', blood_gush, 2),
    ('SFX/Doors', 'SFX_Door_Creak', door_creak, 3),
    ('SFX/Doors', 'SFX_Door_Slam', door_slam, 2),
    ('SFX/Doors', 'SFX_Door_Latch', latch, 2),
    ('Music', 'AMB_Drone', drone, 1),
    ('Music', 'AMB_Hum', hum, 1),
    ('Music', 'STG_Spotted', stinger, 2),
]

PEAKS = {'Music': 0.5}

if __name__ == '__main__':
    for folder, name, make, count in SOUNDS:
        for i in range(count):
            rng = np.random.default_rng(sum(map(ord, name)) * 7 + i * 101)  # stable seed: same files every run
            write(folder, f'{name}_{i + 1:02d}', make(rng), PEAKS.get(folder, 0.9))

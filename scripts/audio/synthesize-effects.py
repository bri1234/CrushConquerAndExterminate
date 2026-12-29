"""Synthesize original mono game effects from oscillators and filtered noise.

Wordless reactions use the projectâ€™s synthetic VoiceDesign takes.
IDs are shared with the event, unit and weapon catalogs in GameCoreLib.
"""

from pathlib import Path

import numpy as np
import soundfile as sf
from scipy import signal

RATE = 24000
ROOT = Path(__file__).resolve().parents[2] / "assets" / "sounds"


def clock(duration):
    """Return one sample time per frame."""
    return np.arange(round(RATE * duration)) / RATE


def phase(hz):
    """Integrate instantaneous frequency in Hz to radians."""
    return 2 * np.pi * np.cumsum(hz) / RATE


def band(samples, low, high):
    """Filter and equalize the energy of a layer before mixing."""
    sos = signal.butter(3, [low, high], btype="bandpass", fs=RATE, output="sos")
    out = signal.sosfilt(sos, samples)
    return out / max(np.std(out), 1e-8)


def noise(rng, t, low, high):
    """Make an independent band of noise."""
    return band(rng.normal(size=t.size), low, high)


def mix(track, offset, sound):
    """Place a mono layer at the given time."""
    start = round(offset * RATE)
    count = min(len(track) - start, len(sound))
    if count > 0:
        track[start : start + count] += sound[:count]


def blast(rng, duration, pitch):
    """Combine the first crack, the pressure wave, rolling rumble and falling debris."""
    t = clock(duration)
    body = noise(rng, t, pitch * 0.55, pitch * 2.4)
    body += 0.85 * np.sin(phase(pitch * (0.68 + 1.8 * np.exp(-t * 44))))
    roar = noise(rng, t, 135, 1250)
    crack = noise(rng, t, 500, 9300)
    wave = body * np.exp(-4.3 * t / duration)
    wave += roar * np.exp(-8 * t / duration) + 1.8 * crack * np.exp(-48 * t)
    for i in range(round(15 * duration)):
        delay = rng.uniform(0.048, 0.78 * duration)
        clink = np.sin(2 * np.pi * rng.uniform(880, 4800) * t)
        mix(
            wave,
            delay,
            (0.09 * clink + 0.37 * crack)
            * np.exp(-t * rng.uniform(26, 113) - 4 * delay / duration),
        )
    tail = noise(rng, t, 63, 460) * (1 + 0.24 * noise(rng, t, 3, 14))
    wave += tail * 0.65 * np.exp(-3.7 * t / duration) * (1 - np.exp(-19 * t))
    if duration > 1:
        for delay, gain in [(0.091, 0.55), (0.265, 0.32), (0.49, 0.18)]:
            mix(wave, delay, gain * (body + 0.55 * roar) * np.exp(-8 * t / duration))
    return np.tanh(0.78 * wave) * np.minimum(1, 14 * (1 - t / duration))


def gun(rng, rounds):
    """Layer muzzle cracks, short resonances and bolt noise, with irregular timing."""
    sound = np.zeros(round(RATE * (0.31 + 0.102 * (rounds - 1))))
    for n in range(rounds):
        t = clock(0.3)
        pulse = np.sin(phase(94 + 310 * np.exp(-67 * t)))
        hit = 1.1 * pulse * np.exp(-25 * t)
        hit += 1.65 * noise(rng, t, 480, 8100) * np.exp(-102 * t)
        hit += noise(rng, t, 105, 1400) * np.exp(-22 * t)
        mix(hit, 0.056, noise(rng, t, 2200, 6400) * 0.33 * np.exp(-164 * t))
        mix(sound, n * 0.097 + rng.uniform(0, 0.003), np.tanh(hit) * rng.uniform(0.8, 1))
    return sound


def sweep(rng, start, end, duration, grit=0.22):
    """Make a pitch glide with inharmonic partials and a short reflected tail."""
    t = clock(duration)
    p = phase(end + (start - end) * np.exp(-4.2 * t / duration))
    out = np.sin(p + 0.6 * np.sin(p * 1.52)) + 0.24 * np.sin(2.07 * p)
    out += grit * noise(rng, t, 320, 7800)
    out *= np.exp(-4.4 * t / duration)
    mix(out, 0.039, out.copy() * 0.19)
    mix(out, 0.075, out.copy() * 0.09)
    return out


def jet(rng, duration, low, high):
    """A rising then fading stream of turbulent air, gas or flame."""
    t = clock(duration)
    u = t / duration
    bed = noise(rng, t, low, high)
    bed *= 1 + 0.17 * noise(rng, t, 9, 38)
    bed += 0.7 * noise(rng, t, 65, 215)
    return (
        np.tanh(0.6 * bed) * (1 - np.exp(-21 * u)) * np.exp(-3.2 * u) * np.minimum(1, 10 * (1 - u))
    )


def creature(rng, base, length, resonance, flutter, rasp):
    """A vocal tract made from harmonics, turbulent breath and moving formants."""
    t = clock(length)
    u = t / length
    pitch = base * np.interp(u, [0, 0.16, 0.51, 0.73, 1], [0.72, 1.26, 1.15, 0.88, 0.54])
    pitch *= 1 + 0.04 * np.sin(2 * np.pi * t * 8) + 0.052 * noise(rng, t, 5, 50)
    p = phase(pitch)
    throat = signal.sawtooth(p, 0.16) + 0.43 * np.sin(0.5 * p) + rasp * noise(rng, t, 110, 5500)
    throat *= 0.65 + 0.35 * np.sin(phase(flutter * (1 + 0.2 * u)))
    vocal = 0.65 * band(throat, base * 0.7, base * 2)
    vocal += band(throat, resonance * 0.77, resonance * 1.31)
    vocal += 0.6 * band(throat, 1520, 2260) + 0.18 * band(throat, 2680, 3750)
    return np.tanh(0.56 * vocal) * np.interp(
        u, [0, 0.06, 0.25, 0.6, 0.87, 1], [0, 0.69, 1, 0.85, 0.35, 0]
    )


def beast(rng, index):
    """Distinguish trumpets, large predators, beetles, crabs and scorpions."""
    variant = index % 2
    duration = [0.71, 1.21, 1.08, 0.94, 0.53, 0.73, 0.6, 0.82, 0.98, 1.14][index]
    t = clock(duration)
    u = t / duration
    if index < 2:
        # A brassy, sliding harmonic stack from the mastodon's trunk.
        note = np.interp(u, [0, 0.16, 0.28, 0.7, 1], [169, 385, 533, 393, 182])
        p = phase(note * (1 - 0.18 * variant) * (1 + 0.04 * np.sin(2 * np.pi * 9 * t)))
        horn = (
            np.sin(p + 0.9 * np.sin(2 * p)) + 0.49 * np.sin(2 * p) + 0.12 * noise(rng, t, 400, 3100)
        )
        return horn * np.sin(np.pi * u) ** 0.7
    if index < 4:
        snarl = creature(rng, 76 + variant * 39, duration, 433, 26, 0.42)
        breath = noise(rng, t, 90, 620) * np.sin(np.pi * u)
        return snarl + 0.5 * breath + 0.08 * noise(rng, t, 500, 6300) * np.sin(np.pi * u)
    if index < 6:
        wings = signal.sawtooth(phase(94 + 73 * np.sin(np.pi * u)), 0.27)
        wings += 0.51 * noise(rng, t, 190, 2550)
        return wings * (0.5 + 0.4 * np.cos(2 * np.pi * (17 + variant * 12) * t)) * np.sin(np.pi * u)
    x = np.zeros_like(t)
    if index < 8:
        # Pincers closing in pairs.
        for delay in [0.0, 0.056, 0.244, 0.33, 0.442]:
            mix(x, delay, sweep(rng, rng.uniform(370, 490), 115, 0.15, 0.86))
        return x + 0.21 * jet(rng, duration, 155, 990)
    # A breathy rattle under short chirps.
    x += 0.25 * jet(rng, duration, 1270, 6800)
    for k in range(3 + variant):
        mix(x, 0.17 * k, sweep(rng, 2470 - 130 * k, 1740 - 130 * k, 0.22, 0.46))
    return x


def hit_reaction(rng, number):
    """Mix a dry synthesized cry with a short thud and cloth movement."""
    path = ROOT.parents[1] / "design/audio/cries" / f"{number}.wav"
    wave, sr = sf.read(path)
    if sr != RATE or wave.ndim != 1:
        raise ValueError(path)
    active = np.flatnonzero(np.abs(wave) > 0.02 * np.max(np.abs(wave)))
    wave = wave[max(0, active[0] - 360) : active[-1] + 1080]
    voice = np.tanh(0.39 * band(wave, 92, 7500))
    t = clock(0.39)
    impact = noise(rng, t, 80, 260) * np.exp(-21 * t)
    impact += 0.44 * noise(rng, t, 260, 4400) * np.exp(-13 * t)
    out = np.zeros(max(len(voice) + 2112, len(t)))
    mix(out, 0, impact * 0.29)
    mix(out, 0.034, voice)
    mix(out, 0.077, voice * 0.08)
    return out


def design(i, rng):
    """Choose one sound design per event, including the Ashborn beast responses."""
    if 123 <= i <= 132:
        return beast(rng, i - 123)
    if 133 <= i <= 137 or 175 <= i <= 177:
        return hit_reaction(rng, i)
    if i in (146, 147, 149, 150, 151, 152, 163, 178):
        duration, freq = {
            146: (0.72, 84),
            147: (2.08, 56),
            149: (0.88, 72),
            150: (0.62, 105),
            151: (0.41, 167),
            152: (0.95, 96),
            163: (0.52, 57),
            178: (0.64, 68),
        }[i]
        x = blast(rng, duration, freq)
        if i == 178:
            mix(x, 0.006, 0.56 * sweep(rng, 520, 77, 0.18))
        if i in (151, 152):
            mix(x, 0.022, 0.38 * sweep(rng, 2110, 366, 0.3))
        return x
    if i in (148, 156, 168):
        return gun(rng, {148: 3, 156: 1, 168: 4}[i])
    if i in (153, 157, 169, 170):
        x = jet(
            rng,
            *{
                153: (1.63, 165, 1840),
                157: (0.55, 330, 6800),
                169: (0.64, 1100, 5270),
                170: (1.28, 400, 2700),
            }[i],
        )
        t = clock(len(x) / RATE)
        u = t / t[-1]
        if i == 153:
            mix(x, 0, 0.7 * blast(rng, 0.32, 118))
            x += 0.07 * np.sin(phase(390 + 710 * u)) * np.sin(np.pi * u) ** 2
        if i == 170:
            x += 0.42 * np.sin(phase(2010 - 1430 * u)) * np.sin(np.pi * u)
        if i == 169:
            x *= 0.65 + 0.35 * np.sin(phase(39 - 14 * u))
        return x
    if i == 154:
        return beast(rng, 3)[: round(0.59 * RATE)]
    if i == 159:
        x = np.zeros(RATE)
        for k in range(6):
            mix(x, 0.11 * k, 0.75 * sweep(rng, 640 + 30 * k, 81, 0.32, 0.54))
        return x
    if i == 160:
        return sweep(rng, 1100, 360, 0.16, 0.83)
    if i in (161, 162):
        t = clock(0.11 if i == 161 else 0.19)
        return (
            0.5 * noise(rng, t, 600, 8600) + np.sin(phase(155 + 610 * np.exp(-80 * t)))
        ) * np.exp(-6 * t / t[-1])
    if i == 165:
        x = sweep(rng, 555, 510, 0.22, 0.07)
        mix(x, 0.044, 0.88 * sweep(rng, 869, 825, 0.16, 0.04))
        return x
    if i == 166:
        x = np.zeros(round(0.24 * RATE))
        for onset in [0, 0.093]:
            mix(x, onset, sweep(rng, 277, 204, 0.135, 0.09))
        return x
    if i == 167:
        # Foundation seats, then two metal catches lock into place.
        t = clock(0.39)
        x = (noise(rng, t, 65, 305) + np.sin(phase(78 + 95 * np.exp(-48 * t)))) * np.exp(-14 * t)
        for offset, pitch in [(0.064, 540), (0.137, 410)]:
            mix(x, offset, 0.41 * sweep(rng, pitch, pitch * 0.64, 0.11, 0.68))
        return x
    if i == 179:
        # Plasma discharge with a hollow descending resonance.
        t = clock(0.42)
        x = 0.65 * noise(rng, t, 160, 1900) * np.exp(-24 * t)
        pitch = 98 + 722 * np.exp(-15 * t)
        return x + (np.sin(phase(pitch)) + 0.38 * np.sin(phase(1.51 * pitch))) * np.exp(-9 * t)
    if i == 180:
        # Irregular electric cracks above a short, low thunder tail.
        t = clock(0.67)
        x = 0.53 * noise(rng, t, 56, 320) * np.exp(-6 * t)
        for offset in (0, 0.023, 0.062, 0.098, 0.183):
            burst = clock(0.11)
            crack = noise(rng, burst, 480, 5400) * np.exp(-57 * burst)
            mix(x, offset, crack * np.exp(-8 * offset))
        return x
    if i == 181:
        # One muted report per fighter burst, shared by both guns.
        t = clock(0.115)
        return (noise(rng, t, 125, 1140) + 0.4 * noise(rng, t, 1400, 2900)) * np.exp(-39 * t)
    if i == 173:
        x = jet(rng, 1.31, 1050, 4180)
        t = clock(1.31)
        return x * (0.6 + 0.4 * np.sin(phase(32 + 54 * t))) + 0.24 * sweep(rng, 2480, 705, 1.31)
    return sweep(
        rng,
        *{
            155: (2660, 764, 0.67, 0.42),
            158: (1830, 204, 0.36, 0.15),
            164: (205, 602, 0.84, 0.35),
            171: (390, 1960, 0.29, 0.26),
            172: (1970, 235, 0.37, 0.31),
            174: (985, 4060, 0.68, 0.67),
        }[i],
    )


def main():
    """Export reproducible 16-bit effects with headroom for simultaneous events."""
    for i in [*range(123, 138), *range(146, 182)]:
        rng = np.random.default_rng(38800 + i)
        data = design(i, rng)
        data = signal.sosfilt(signal.butter(2, 42, "highpass", fs=RATE, output="sos"), data)
        data[:36] *= np.linspace(0, 1, 36)
        data[-400:] *= np.linspace(1, 0, 400)
        group = (
            "interface"
            if 165 <= i <= 167
            else "weapons"
            if i in (148, 153, 155, 156, 157, 158, 159, 160, 161, 162, 168, 169, 170, 173, 174, 178, 179, 180, 181)
            else "effects"
        )
        peak = 0.43 if group == "interface" else 0.74
        data *= min(peak / np.max(np.abs(data)), 0.155 / np.std(data))
        if i == 181:
            data *= 0.34
        path = ROOT / group / f"{i:03}.wav"
        path.parent.mkdir(parents=True, exist_ok=True)
        sf.write(path, data, RATE, subtype="PCM_16")


if __name__ == "__main__":
    main()

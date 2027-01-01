"""Synthesize original mono game effects from oscillators and filtered noise.

Wordless reactions use the projectâ€™s synthetic VoiceDesign takes.
IDs are shared with the event, unit and weapon catalogs in GameCoreLib.
"""

import argparse
from pathlib import Path

import numpy as np
import soundfile as sf
from scipy import signal

RATE = 24000
ROOT = Path(__file__).resolve().parents[2] / "assets" / "sounds"
VARIANTS = {146, 147, 148, 149, 150, 153, 157, 158, 178, 181}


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
    return np.tanh(0.78 * wave) * np.minimum(1, 14 * (1 - t / duration))


def explosion(rng, duration, pitch):
    """Scatter secondary blasts and individual pieces of debris across the decay."""
    t = clock(duration)
    wave = blast(rng, duration, pitch)
    rumble = noise(rng, t, 80, 330) + 0.5 * noise(rng, t, 310, 950)
    wave += 1.15 * rumble * np.exp(-3.2 * t / duration)
    if duration <= 2:
        reflection = noise(rng, t, 160, 660) * (1 - np.exp(-48 * t))
        wave += 0.66 * reflection * np.exp(-3.3 * t / duration)
        return np.tanh(0.82 * wave) * np.exp(-1.35 * t / duration)

    for delay, gain in [(0.12, 0.9), (0.32, 0.64), (0.57, 0.37)]:
        echo = noise(rng, t, 120, 420) + 0.45 * noise(rng, t, 430, 2500)
        mix(wave, duration * delay * rng.uniform(0.85, 1.15), gain * echo * np.exp(-10 * t / duration))

    fragment = clock(0.26)
    wave += 0.67 * noise(rng, t, 640, 4800) * np.exp(-6 * t / duration)
    for _ in range(24):
        delay = rng.uniform(0.12, 1.83)
        ring = np.sin(2 * np.pi * rng.uniform(580, 3400) * fragment)
        clank = noise(rng, fragment, 540, 6900) * np.exp(-65 * fragment)
        clank += (0.35 * ring + noise(rng, fragment, 240, 1150)) * np.exp(-24 * fragment)
        mix(wave, delay, rng.uniform(0.35, 1.3) * clank * np.exp(-0.7 * delay))
    return np.tanh(0.76 * wave)


def gun(rng, rounds):
    """Vary the reports and add a separate bolt return between shots."""
    sound = np.zeros_like(clock(0.27 + 0.081 * (rounds - 1)))
    t = clock(0.21)
    mix(sound, 0, 0.3 * noise(rng, t, 860, 4700) * np.exp(-85 * t))
    for n in range(rounds):
        pulse = np.sin(phase(rng.uniform(86, 108) + 160 * np.exp(-105 * t)))
        hit = 1.05 * pulse * np.exp(-39 * t)
        hit += 1.28 * noise(rng, t, 1200, 7600) * np.exp(-148 * t)
        hit += noise(rng, t, 360, 1320) * np.exp(-46 * t)
        bolt = noise(rng, t, 2300, 6400) + 0.35 * np.sin(2 * np.pi * 2650 * t)
        mix(hit, rng.uniform(0.041, 0.05), 0.48 * bolt * np.exp(-155 * t))
        offset = 0.026 + n * 0.081 + rng.uniform(-0.003, 0.003)
        mix(sound, offset, np.tanh(0.8 * hit) * rng.uniform(0.78, 1))
    return sound


def cannon(rng, duration, pitch):
    """Layer a muzzle crack, a rolling low report and a metallic recoil."""
    t = clock(duration)
    wave = 0.68 * noise(rng, t, 400, 3950) * np.exp(-41 * t)
    wave += 0.65 * noise(rng, t, 110, 340) * np.exp(-13 * t)
    for delay, gain in [(0, 1), (0.19, 0.86), (0.365, 0.68)]:
        onset = delay * rng.uniform(0.92, 1.08)
        body = noise(rng, t, pitch, 97) + 0.19 * noise(rng, t, 125, 320)
        body += 0.65 * np.sin(phase(pitch + 85 * np.exp(-43 * t)))
        envelope = (1 - np.exp(-66 * t)) * np.exp(-9 * t)
        mix(wave, onset, gain * body * envelope)
    catch = noise(rng, t, 340, 2100) * np.exp(-48 * t)
    mix(wave, 0.136, 0.24 * catch)
    return np.tanh(1.45 * wave)


def discharge(rng, start, end, duration):
    """Sweep a noisy electric arc down through a moving resonance."""
    t = clock(duration)
    u = t / duration
    hz = end + (start - end) * np.exp(-3.6 * u)
    p = phase(hz * (1 + 0.085 * noise(rng, t, 13, 95)))
    core = np.sin(p + 0.55 * np.sin(2.1 * p)) + 0.42 * np.sin(2.53 * p)
    arc = noise(rng, t, 280, 4200) * (0.53 + 0.32 * noise(rng, t, 12, 120))
    envelope = np.interp(u, [0, 0.08, 0.39, 0.81, 1], [0.35, 0.74, 1, 0.69, 0])
    return np.tanh(core + arc) * envelope


def whistle(rng, duration, pitches, wind_band):
    """Sweep a wind-blown whistle through its loudest point in mid-flight."""
    t = clock(duration)
    u = t / duration
    pitch = np.interp(u, np.linspace(0, 1, len(pitches)), pitches)
    p = phase(pitch + 13 * noise(rng, t, 11, 52))
    tone = np.sin(p) + 0.31 * np.sin(1.026 * p)
    wind = noise(rng, t, *wind_band)
    return (tone + 0.56 * wind) * np.sin(np.pi * u) ** 1.25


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
    if i in (146, 178):
        return cannon(rng, 0.76, 47) if i == 146 else cannon(rng, 0.68, 39)
    if i == 147:
        return explosion(rng, 2.24, 126)
    if i == 149:
        return explosion(rng, 1.04, 165)
    if i == 150:
        return explosion(rng, 0.65, 156)
    if i == 151:
        t = clock(0.44)
        ricochet = np.sin(phase(310 + 810 * np.exp(-14 * t))) * np.exp(-12 * t)
        return blast(rng, 0.44, 352) + 0.68 * ricochet
    if i == 152:
        # A shell glancing off armor leaves a sliding metallic ring.
        t = clock(0.92)
        p = phase(708 - 168 * t + 5 * np.sin(73 * t))
        ring = np.sin(p) + 0.55 * np.sin(1.91 * p) + 0.3 * noise(rng, t, 610, 1900)
        return ring * np.exp(-4.8 * t) + noise(rng, t, 300, 4500) * np.exp(-64 * t)
    if i == 163:
        return blast(rng, 0.52, 57)
    if i == 148:
        return gun(rng, 4)
    if i == 155:
        t = clock(0.93)
        p = phase(860 + 1830 * t + 39 * noise(rng, t, 7, 42))
        charge = np.sin(p + 0.53 * np.sin(1.48 * p)) + 0.25 * noise(rng, t, 1000, 4950)
        return charge * np.interp(t, [0, 0.09, 0.7, 0.93], [0, 1, 0.89, 0.54])
    if i == 156:
        t = clock(0.76)
        clatter = noise(rng, t, 300, 1440) + 0.39 * noise(rng, t, 1760, 3820)
        x = clatter * (0.65 + 0.35 * np.cos(94 * t)) * np.exp(-5.3 * t)
        mix(x, 0, gun(rng, 1))
        return x
    if i == 153:
        # A brief ignition followed by the receding rocket motor.
        t = clock(3.42)
        motor = noise(rng, t, 220, 560) + 0.43 * noise(rng, t, 600, 980)
        motor += 0.81 * noise(rng, t, 970, 2450) * np.exp(-1.3 * t)
        motor *= 1 + 0.11 * noise(rng, t, 3, 14)
        motor += 0.27 * np.sin(phase(325 + 330 * np.exp(-1.9 * t)))
        x = np.tanh(0.65 * motor) * np.interp(
            t, [0, 0.55, 1.15, 1.7, 2.45, 3.42], [0, 0.54, 1, 0.89, 0.23, 0]
        )
        mix(x, 0, 0.19 * blast(rng, 0.35, 115))
        return x
    if i == 157:
        t = clock(0.47)
        roar = noise(rng, t, 65, 182) + 0.43 * noise(rng, t, 350, 5200)
        return np.tanh(roar) * np.interp(t, [0, 0.07, 0.19, 0.34, 0.47], [0, 0.25, 1, 0.47, 0])
    if i == 158:
        return discharge(rng, 1570, 380, 0.32)
    if i == 154:
        t = clock(0.59)
        bite = noise(rng, t, 150, 780) + 0.47 * noise(rng, t, 850, 4100)
        return np.tanh(bite) * np.exp(-11 * t) + 0.23 * beast(rng, 3)[:len(t)] * np.exp(-3 * t)
    if i == 159:
        t = clock(1.09)
        body = np.sin(phase(94 - 66 * t)) + 0.6 * noise(rng, t, 45, 93)
        gust = noise(rng, t, 610, 4150) * (1 + 0.19 * noise(rng, t, 6, 27))
        return (body + 0.35 * gust) * np.interp(t, [0, 0.5, 0.61, 0.94], [0, 1, 0.84, 0])
    if i == 160:
        t = clock(0.11)
        return (noise(rng, t, 680, 1230) + np.sin(phase(1080 - 2820 * t))) * np.exp(-22 * t)
    if i in (161, 162):
        t = clock(0.064 if i == 161 else 0.135)
        click = noise(rng, t, 610, 7900)
        knock = noise(rng, t, 142, 980) + np.sin(phase(220 + 590 * np.exp(-80 * t)))
        return (click + (0.7 if i == 161 else 1.52) * knock) * np.exp(-4 * t / t[-1])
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
    if i == 168:
        t = clock(0.65)
        bolt = discharge(rng, 3500, 520, 0.65)
        thump = noise(rng, t, 58, 135) * np.exp(-11 * t)
        return bolt * np.exp(-2.3 * t) + 0.75 * thump
    if i == 179:
        t = clock(0.65)
        crack = noise(rng, t, 720, 1860) + 0.69 * noise(rng, t, 2070, 3960)
        rasp = np.sin(phase(865 + 260 * np.exp(-13 * t)))
        return (crack + rasp) * (0.65 + 0.35 * np.cos(153 * t)) * np.exp(-5.4 * t)
    if i == 169:
        t = clock(0.7)
        spray = noise(rng, t, 2080, 3950) * (0.71 + 0.29 * np.sin(phase(39 - 14 * t)))
        return spray * (1 - np.exp(-64 * t)) * np.exp(-5 * t) + 0.53 * discharge(rng, 2270, 410, 0.7)
    if i == 170:
        return whistle(rng, 1.45, [2310, 2160, 1830, 1570, 1480], (180, 600))
    if i == 173:
        return whistle(rng, 1.36, [1220, 1710, 1920, 1720, 1520], (1220, 2640))
    if i == 174:
        t = clock(0.78)
        p = phase(310 + 165 * t + 20 * np.sin(23 * t) + 15 * noise(rng, t, 8, 41))
        buzz = np.sin(p + 0.42 * np.sin(2 * p)) + 0.37 * noise(rng, t, 218, 508)
        arc = noise(rng, t, 2600, 8600) * (0.73 + 0.16 * np.cos(215 * t))
        return buzz * np.interp(t, [0, 0.36, 0.56], [0.52, 0.8, 0]) + arc * np.interp(
            t, [0.38, 0.44, 0.73, 0.78], [0, 1, 0.84, 0]
        )
    if i == 180:
        # Irregular electric cracks above a short, low thunder tail.
        t = clock(0.67)
        x = 0.74 * noise(rng, t, 85, 400) * np.exp(-5 * t)
        for offset in (0, 0.023, 0.062, 0.098, 0.183):
            burst = clock(0.11)
            crack = noise(rng, burst, 480, 5400) * np.exp(-57 * burst)
            mix(x, offset, crack * np.exp(-8 * offset))
        return x
    if i == 181:
        # One muted report per fighter burst, shared by both guns.
        return gun(rng, 2)
    return sweep(
        rng,
        *{
            164: (205, 602, 0.84, 0.35),
            171: (390, 1960, 0.29, 0.26),
            172: (1970, 235, 0.37, 0.31),
        }[i],
    )


def render(i, take):
    """Export a repeatable mono take with headroom for overlapping events."""
    rng = np.random.default_rng(38800 + i + 1000 * (take - 1))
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
    # Leave space for repeated bursts, overlapping bomb whistles and ricochets.
    rms = {
        146: 0.195, 148: 0.085, 149: 0.122, 150: 0.122, 151: 0.07, 152: 0.055,
        159: 0.119, 160: 0.09, 168: 0.10, 169: 0.075, 170: 0.095, 173: 0.12,
        174: 0.12, 178: 0.195, 179: 0.10, 181: 0.085,
    }.get(i, 0.155)
    data *= min(peak / np.max(np.abs(data)), rms / np.std(data))
    if i == 181:
        data *= 0.34
    folder = ROOT / group if take == 1 else ROOT / "variants" / str(take)
    path = folder / f"{i:03}.wav"
    path.parent.mkdir(parents=True, exist_ok=True)
    sf.write(path, data, RATE, subtype="PCM_16")


def main():
    """Render the complete sound set or just weapon and impact recordings."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--combat", action="store_true", help="Render only weapon and impact effects")
    args = parser.parse_args()
    ids = [*range(123, 138), *range(146, 182)]
    if args.combat:
        ids = [*range(146, 163), 168, 169, 170, 173, 174, 178, 179, 180, 181]

    for i in ids:
        render(i, 1)
        if i in VARIANTS:
            render(i, 2)
            render(i, 3)


if __name__ == "__main__":
    main()

"""Render Astral's short mono gameplay cues as 48 kHz PCM WAVs (NumPy only).

Second pass (29 Nov 2026): layered transients, swept air for blades, a short "cosmic"
room tail, and several takes per frequent cue (steps, swings, hits) so repetition never
ticks. Variants are written as Name, NameB, NameC... GameplayAudio loads every take.
"""

import wave
import sys
from pathlib import Path

import numpy as np


RATE = 48000
DEST = Path(__file__).resolve().parents[2] / "Assets/Astral/Resources/GameplayAudio"


class Sound:
    def __init__(self, seconds, seed):
        self.t = np.arange(round(RATE * seconds)) / RATE
        self.rng = np.random.default_rng(seed)

    def tone(self, frequency):
        return np.sin(2 * np.pi * np.cumsum(np.broadcast_to(frequency, self.t.shape)) / RATE)

    def band(self, low, high):
        white = np.fft.rfft(self.rng.normal(size=len(self.t)))
        hz = np.fft.rfftfreq(len(self.t), 1 / RATE)
        response = (1 - np.exp(-(hz / low) ** 2)) * np.exp(-(hz / high) ** 4)
        filtered = np.fft.irfft(white * response, n=len(self.t))
        return filtered / (np.std(filtered) + 1e-9)

    def sweep(self, centre, width=.55):
        """Noise through a moving band-pass; `centre` is an array of Hz over time (log-width band)."""
        n = len(self.t)
        frame, hop = 1024, 256
        window = np.hanning(frame)
        out = np.zeros(n + frame)
        norm = np.zeros(n + frame)
        hz = np.fft.rfftfreq(frame, 1 / RATE)
        noise = self.rng.normal(size=n + frame)
        centre = np.broadcast_to(centre, self.t.shape)
        for start in range(0, n, hop):
            c = centre[min(start + frame // 2, n - 1)]
            spectrum = np.fft.rfft(noise[start:start + frame] * window)
            response = np.exp(-0.5 * (np.log2((hz + 1) / c) / width) ** 2)
            out[start:start + frame] += np.fft.irfft(spectrum * response, n=frame) * window
            norm[start:start + frame] += window ** 2
        y = out[:n] / np.maximum(norm[:n], 1e-3)
        return y / (np.std(y) + 1e-9)

    def grains(self, density, low, high, decay=.003):
        """Sparse crunchy impulses (grit, gravel) filtered into a band."""
        impulses = np.zeros(len(self.t))
        count = max(1, int(density * self.t[-1]))
        at = self.rng.integers(0, len(self.t), count)
        impulses[at] = self.rng.uniform(-1, 1, count)
        k = np.exp(-np.arange(int(RATE * decay * 6)) / (RATE * decay))
        y = np.convolve(impulses, k)[:len(self.t)]
        spectrum = np.fft.rfft(y)
        hz = np.fft.rfftfreq(len(y), 1 / RATE)
        y = np.fft.irfft(spectrum * (1 - np.exp(-(hz / low) ** 2)) * np.exp(-(hz / high) ** 4), n=len(y))
        return y / (np.max(np.abs(y)) + 1e-9)

    def decay(self, seconds, onset=0, attack=.002):
        age = np.maximum(self.t - onset, 0)
        return (1 - np.exp(-age / attack)) * np.exp(-age / seconds) * (self.t >= onset)

    def swell(self, center, width):
        return np.exp(-.5 * ((self.t - center) / width) ** 2)

    def rise(self, peak, seconds):
        """Exponential build that stops at `peak` (a reversed decay)."""
        return np.where(self.t <= peak, np.exp(-(peak - self.t) / seconds), 0.0)

    def glass(self, frequency, decay, onset=0):
        return sum(level * self.tone(frequency * ratio) * self.decay(decay / damping, onset)
                   for ratio, level, damping in [(1, 1, 1), (2.71, .28, 1.7), (4.06, .11, 2.8)])

    def space(self, y, seconds, wet, low=250, high=7000):
        """A short, airy room tail: convolution with decaying filtered noise."""
        n = int(RATE * seconds)
        tail = self.rng.normal(size=n) * np.exp(-np.arange(n) / (RATE * seconds / 5.5))
        spectrum = np.fft.rfft(tail)
        hz = np.fft.rfftfreq(n, 1 / RATE)
        tail = np.fft.irfft(spectrum * (1 - np.exp(-(hz / low) ** 2)) * np.exp(-(hz / high) ** 2), n=n)
        size = len(y) + n
        wet_signal = np.fft.irfft(np.fft.rfft(y, size) * np.fft.rfft(tail, size), size)[:len(y)]
        wet_signal *= np.max(np.abs(y)) / (np.max(np.abs(wet_signal)) + 1e-9)
        return y + wet * wet_signal


LENGTHS = {"Swing": .28, "Pulse": .22, "Miss": .26, "Hit": .34, "HammerLift": .28, "HammerSwing": .44,
           "HammerHit": .58, "HammerGround": .52, "Hurt": .40, "Parry": .42, "Dash": .36,
           "Land": .32, "Inventory": .50, "EnemyWindup": .36, "EnemyStrike": .28,
           "StepStone": .20, "StepSpore": .22, "StepMetal": .24, "Thrust": .46, "Blink": .62, "Whip": .55}

VARIANTS = {"Swing": 3, "Miss": 2, "Hit": 3, "HammerSwing": 2, "HammerHit": 2, "Land": 2, "Dash": 2,
            "EnemyStrike": 2, "StepStone": 4, "StepSpore": 4, "StepMetal": 4, "Whip": 3}


def render(cue, seed):
    s = Sound(LENGTHS[cue], seed)
    t = s.t
    grain = s.rng.uniform(.92, 1.08)
    jitter = s.rng.uniform(-.008, .008)
    room = (0, 0)
    if cue == "Swing":
        # Blade through air: a fast band sweep up and down, a soft low body and a faint starry glint.
        peak = .072 + jitter
        centre = 520 + 2300 * np.exp(-.5 * ((t - peak) / .032) ** 2) * grain
        y = .9 * s.sweep(centre, .5) * s.swell(peak, .03)
        y += .38 * s.band(160, 700) * s.swell(peak + .012, .04)
        y += .10 * s.glass(2900 * grain, .06, peak - .01)
        room = (.18, .10)
    elif cue == "Whip":
        snap = .27 + jitter
        y = .37*s.sweep(380+4100*np.clip(t/snap, 0, 1)**2, .54)*s.swell(snap-.055, .074)
        y += .85*s.band(2400, 9900)*s.decay(.009, snap)
        y += .54*s.tone(88+540*np.exp(-np.maximum(t-snap, 0)*62))*s.decay(.042, snap)
        y += .22*s.glass(1830*grain, .074, snap+.008)
        room = (.22, .12)
    elif cue == "Pulse":
        y = s.tone(1340 * np.exp(-t * 24) + 340) * s.decay(.035)
        y += .36 * s.tone(2290 - 2600 * t) * s.decay(.05) + .25 * s.band(1900, 4800) * s.decay(.013)
        room = (.2, .12)
    elif cue == "Miss":
        # An airy trailing whistle after the blade has passed.
        centre = 3400 * np.exp(-t * 7) * grain + 900
        y = (.8 * s.sweep(centre, .35) + .30 * s.tone(2200 * np.exp(-t * 6) * grain)) * s.swell(.07 + jitter, .036)
        room = (.2, .14)
    elif cue == "Hit":
        # Click, crunch, body thump, and a short crystal ring of the cosmic material.
        y = .75 * s.band(2400, 9000) * s.decay(.005)
        y += .70 * s.band(600, 3400) * s.decay(.022, .002)
        y += .95 * s.tone(60 + 170 * np.exp(-t * 46)) * s.decay(.065, .001)
        y += .42 * s.glass(1150 * grain, .10, .006) + .18 * s.glass(1730 * grain, .07, .01)
        y += .22 * s.grains(900, 1500, 7000) * s.decay(.04, .004)
        room = (.26, .16)
    elif cue == "HammerLift":
        y = (.58 * s.band(190, 840) + .47 * s.tone(126 + 285 * t)) * s.swell(.09, .044)
        y += .28 * s.glass(344, .050, .015)
        room = (.2, .1)
    elif cue == "HammerSwing":
        centre = 260 + 900 * np.exp(-.5 * ((t - .2) / .07) ** 2) * grain
        y = .85 * s.sweep(centre, .65) * s.swell(.19 + jitter, .075)
        y += .45 * s.tone(70 + 160 * t) * s.swell(.17, .07)
        y += (.40 * s.band(790, 2900) + .18 * s.tone(455 * grain + 960 * t)) * s.swell(.25, .045)
        room = (.24, .12)
    elif cue == "HammerHit":
        y = 1.15 * s.tone(48 + 170 * np.exp(-t * 34)) * s.decay(.13)
        y += .75 * s.band(420, 6500) * s.decay(.02) + .34 * s.band(90, 900) * s.decay(.09)
        y += .52 * s.glass(440 * grain, .14, .006) + .26 * s.glass(773 * grain, .09, .009)
        y += .25 * s.grains(1500, 900, 5000) * s.decay(.08, .01)
        room = (.38, .2)
    elif cue == "HammerGround":
        y = 1.05 * s.tone(42 + 120 * np.exp(-t * 22)) * s.decay(.13)
        y += .80 * s.band(120, 1700) * s.decay(.055) + .40 * s.band(900, 3600) * s.decay(.045, .027)
        y += .45 * s.grains(2200, 700, 4500) * s.decay(.12, .015)
        room = (.4, .2)
    elif cue == "Hurt":
        growl = np.tanh(2 * s.tone(345 * np.exp(-t * 8) + 82) + .65 * s.tone(179 * np.exp(-t * 3)))
        y = growl * (s.decay(.051) + .64 * s.decay(.066, .102))
        y += .46 * s.band(390, 2100) * s.decay(.038) + .35 * s.tone(96) * s.decay(.14)
        room = (.2, .1)
    elif cue == "Parry":
        y = .58 * s.band(900, 6200) * s.decay(.014) + s.glass(1200, .11) + .48 * s.glass(1800, .095, .023)
        room = (.35, .2)
    elif cue == "Dash":
        lift = (290 + 1600 * (1 - np.exp(-t * 12))) * grain
        centre = 600 + 3200 * (1 - np.exp(-t * 14))
        y = (.70 * s.sweep(centre, .55) + .42 * s.tone(lift)) * s.swell(.08 + jitter, .05)
        y += .42 * s.band(2000, 5600) * s.decay(.06, .065, .015)
        room = (.22, .12)
    elif cue.startswith("Step"):
        # A soft padded foot of a small nebula creature: a short thud plus the surface texture.
        y = .80 * s.tone((72 + 110 * np.exp(-60 * t)) * grain) * s.decay(.028)
        y += .45 * s.band(70, 420) * s.decay(.03)
        if cue == "StepMetal":
            y += .40 * s.glass(610 * grain, .055) + .17 * s.glass(1530 * grain, .04, .002)
            y += .22 * s.band(1400, 5100) * s.decay(.012)
        elif cue == "StepSpore":
            squish = s.band(160, 900) * (1 + .5 * s.tone(37 * grain))
            y += .55 * squish * s.decay(.055, .004) + .14 * s.band(980, 2200) * s.decay(.026, .024)
        else:
            y += .50 * s.grains(1800 * grain, 1200, 6500) * s.decay(.04)
            y += .30 * s.band(480, 3200) * s.decay(.022)
        # A barely audible starry shimmer ties the steps to the hero's cosmic body.
        y += .035 * s.glass(3100 * grain, .05, .004)
        room = (.12, .06)
    elif cue == "Land":
        y = 1.0 * s.tone(52 + 90 * np.exp(-t * 34)) * s.decay(.07)
        y += .75 * s.band(140, 1700) * s.decay(.035) + .30 * s.band(1000, 3500) * s.decay(.026, .03)
        y += .30 * s.grains(1300, 900, 5500) * s.decay(.06, .004)
        room = (.25, .12)
    elif cue == "Inventory":
        y = .72 * s.glass(660, .11) + s.glass(990, .11, .084)
        y += .18 * s.band(2300, 4900) * s.swell(.083, .036)
        room = (.45, .25)
    elif cue == "EnemyWindup":
        # Two reed-like notes occupy a different register and rhythm from weapon noise.
        pitch = 660 + 1150 * t + 19 * np.sin(2 * np.pi * 23 * t)
        reed = s.tone(pitch) + .38 * s.tone(2 * pitch) + .26 * s.tone(pitch * 1.067)
        y = reed * (s.swell(.043, .02) + .96 * s.swell(.155, .043))
        room = (.2, .1)
    elif cue == "EnemyStrike":
        y = (.79 * s.band(270, 1980) + .43 * np.tanh(2.4 * s.tone(270 * grain * np.exp(-t * 8) + 100)))
        y *= s.decay(.05) * (.76 + .24 * np.cos(2 * np.pi * 31 * t))
        y += .35 * s.tone(70 + 90 * np.exp(-t * 30)) * s.decay(.06)
        room = (.25, .14)
    elif cue == "Thrust":
        # Lunge: a quick inhale of air, then the body tears forward with a low push and blade song.
        hit = .10
        centre = np.where(t < hit, 380 + 1500 * (t / hit) ** 2, 1900 * np.exp(-(t - hit) * 9) + 500)
        y = .85 * s.sweep(centre, .5) * (s.rise(hit, .035) + s.decay(.07, hit))
        y += .80 * s.tone(44 + 70 * np.exp(-np.maximum(t - hit, 0) * 22)) * s.decay(.12, hit - .01)
        y += .50 * s.band(2200, 8000) * s.decay(.012, hit)
        y += .34 * s.glass(1480, .16, hit + .004) + .12 * s.glass(2230, .12, hit + .008)
        room = (.32, .18)
    elif cue == "Blink":
        # Katana blink: space is drawn in, a bright cut rings out, and the rift closes with a hiss.
        cut = .155
        y = .70 * s.band(300, 5000) * s.rise(cut, .045)
        y += .45 * s.tone(180 + 900 * (t / cut) ** 2) * s.rise(cut, .03)
        y += .80 * s.band(3000, 11000) * s.decay(.006, cut)
        y += .55 * s.glass(2380, .26, cut) + .30 * s.glass(3570, .2, cut + .002) + .14 * s.glass(5210, .14, cut + .004)
        y += .75 * s.tone(34 + 110 * np.exp(-np.maximum(t - cut, 0) * 18)) * s.decay(.16, cut)
        tail = np.where(t > cut, 4800 * np.exp(-(t - cut) * 7) + 700, 4800)
        y += .35 * s.sweep(tail, .45) * s.decay(.12, cut + .02)
        room = (.48, .24)
    else:
        raise ValueError(cue)
    if room[1] > 0:
        y = s.space(y, room[0], room[1])
    # Remove DC, gently saturate the peaks, fade both ends to a true zero.
    y -= np.mean(y)
    y = np.tanh(1.5 * y / (np.max(np.abs(y)) + 1e-9)) / np.tanh(1.5)
    y *= np.minimum(t / .0015, 1) * np.minimum((t[-1] - t) / .02, 1)
    return np.rint(y * (.84 * 32767 / (np.max(np.abs(y)) + 1e-9))).astype("<i2")


if __name__ == "__main__":
    DEST.mkdir(exist_ok=True, parents=True)
    order = ("Swing", "Pulse", "Miss", "Hit", "HammerSwing", "HammerHit", "HammerGround",
             "Hurt", "Parry", "Dash", "Land", "Inventory", "EnemyWindup", "EnemyStrike", "HammerLift",
             "StepStone", "StepSpore", "StepMetal", "Thrust", "Blink", "Whip")
    for index, name in enumerate(order):
        if len(sys.argv)>1 and name not in sys.argv[1:]:
            continue
        takes = [render(name, 7153 + index * 41 + variant * 7).astype(float) for variant in range(VARIANTS.get(name, 1))]
        # Takes of one cue share loudness, so alternation never sounds like a volume wobble.
        levels = [np.sqrt(np.mean(x ** 2)) for x in takes]
        target = float(np.exp(np.mean(np.log(levels))))
        takes = [np.clip(np.rint(x * min(target / level, 31000 / np.max(np.abs(x)))), -32767, 32767).astype("<i2")
                 for x, level in zip(takes, levels)]
        for variant, pcm in enumerate(takes):
            suffix = "" if variant == 0 else chr(ord("A") + variant)
            with wave.open(str(DEST / (name + suffix + ".wav")), "wb") as wav:
                wav.setparams((1, 2, RATE, len(pcm), "NONE", ""))
                wav.writeframes(pcm.tobytes())
            print("wrote", name + suffix, len(pcm) / RATE, "s")

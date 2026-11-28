"""Render Astral's short mono gameplay cues as 48 kHz PCM WAVs (NumPy)."""

import wave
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
        return filtered / np.std(filtered)

    def decay(self, seconds, onset=0, attack=.002):
        age = np.maximum(self.t - onset, 0)
        return (1 - np.exp(-age / attack)) * np.exp(-age / seconds)

    def swell(self, center, width):
        return np.exp(-.5 * ((self.t - center) / width) ** 2)

    def glass(self, frequency, decay, onset=0):
        return sum(level * self.tone(frequency * ratio) * self.decay(decay / damping, onset)
                   for ratio, level, damping in [(1, 1, 1), (2.71, .28, 1.7), (4.06, .11, 2.8)])


def render(cue, seed):
    length = {"Swing": .17, "Pulse": .19, "Miss": .20, "Hit": .24, "HammerLift": .25, "HammerSwing": .39,
              "HammerHit": .46, "HammerGround": .37, "Hurt": .34, "Parry": .32, "Dash": .30,
              "Land": .23, "Inventory": .42, "EnemyWindup": .34, "EnemyStrike": .22,
              "StepStone": .17, "StepSpore": .19, "StepMetal": .20}[cue]
    s = Sound(length, seed)
    t = s.t
    grain = s.rng.uniform(.92, 1.08)
    if cue == "Swing":
        y = (.65 * s.band(800, 3700) + .30 * s.tone(670 + 1800 * t)) * s.swell(.043, .026)
        y += .32 * s.band(200, 1100) * s.swell(.082, .034)
    elif cue == "Pulse":
        y = s.tone(1340 * np.exp(-t * 24) + 340) * s.decay(.035)
        y += .36 * s.tone(2290 - 2600 * t) * s.decay(.05) + .25 * s.band(1900, 4800) * s.decay(.013)
    elif cue == "Miss":
        # An airy trailing whistle after the initial displacement of the blade.
        y = (.67 * s.band(1900, 5200) + .38 * s.tone(2200 * np.exp(-t * 6))) * s.swell(.068, .034)
    elif cue == "Hit":
        y = .86 * s.band(670, 6200) * s.decay(.014) + .70 * s.tone(115 + 230 * np.exp(-t * 58)) * s.decay(.048)
        y += .50 * s.glass(1160 * grain, .047, .007) + .21 * s.band(1900, 6000) * s.decay(.023, .019)
    elif cue == "HammerLift":
        y = (.58 * s.band(190, 840) + .47 * s.tone(126 + 285 * t)) * s.swell(.09, .044)
        y += .28 * s.glass(344, .050, .015)
    elif cue == "HammerSwing":
        y = (.70 * s.band(150, 1100) + .31 * s.tone(104 + 320 * t)) * s.swell(.17, .069)
        y += (.46 * s.band(790, 2900) + .20 * s.tone(455 * grain + 960 * t)) * s.swell(.243, .044)
    elif cue == "HammerHit":
        y = 1.08 * s.tone(70 + 180 * np.exp(-t * 38)) * s.decay(.103)
        y += .69 * s.band(420, 5500) * s.decay(.022) + .26 * s.band(100, 920) * s.decay(.071)
        y += .54 * s.glass(440 * grain, .115, .006) + .26 * s.glass(773 * grain, .079, .009)
    elif cue == "HammerGround":
        y = .94 * s.tone(60 + 115 * np.exp(-t * 26)) * s.decay(.094)
        y += .76 * s.band(120, 1700) * s.decay(.047) + .38 * s.band(900, 3600) * s.decay(.041, .027)
    elif cue == "Hurt":
        growl = np.tanh(2 * s.tone(345 * np.exp(-t * 8) + 82) + .65 * s.tone(179 * np.exp(-t * 3)))
        y = growl * (s.decay(.051) + .64 * s.decay(.066, .102))
        y += .46 * s.band(390, 2100) * s.decay(.038) + .35 * s.tone(96) * s.decay(.14)
    elif cue == "Parry":
        y = .58 * s.band(900, 6200) * s.decay(.014) + s.glass(1200, .086) + .48 * s.glass(1800, .078, .023)
    elif cue == "Dash":
        lift = 290 + 1600 * (1 - np.exp(-t * 12))
        y = (.61 * s.band(430, 3100) + .56 * s.tone(lift)) * s.swell(.072, .045)
        y += .42 * s.band(2000, 5600) * s.decay(.057, .065, .015)
    elif cue.startswith("Step"):
        y = .72 * s.tone(81 + 125 * np.exp(-55*t)) * s.decay(.032)
        if cue == "StepMetal":
            y += .43*s.glass(610*grain,.043) + .24*s.band(1400,5100)*s.decay(.012)
        elif cue == "StepSpore":
            y += .52*s.band(100,720)*s.decay(.057) + .15*s.band(980,2200)*s.decay(.026,.024)
        else:
            y += .57*s.band(480,3200)*s.decay(.031) + .25*s.band(1800,6100)*s.decay(.016,.018)
    elif cue == "Land":
        y = .89 * s.tone(87 + 83 * np.exp(-t * 38)) * s.decay(.048)
        y += .70 * s.band(140, 1700) * s.decay(.03) + .29 * s.band(1000, 3500) * s.decay(.026, .03)
    elif cue == "Inventory":
        y = .72 * s.glass(660, .096) + s.glass(990, .098, .084)
        y += .18 * s.band(2300, 4900) * s.swell(.083, .036)
    elif cue == "EnemyWindup":
        # Two reed-like notes occupy a different register and rhythm from weapon noise.
        pitch = 660 + 1150 * t + 19 * np.sin(2 * np.pi * 23 * t)
        reed = s.tone(pitch) + .38 * s.tone(2 * pitch) + .26 * s.tone(pitch * 1.067)
        y = reed * (s.swell(.043, .02) + .96 * s.swell(.155, .043))
    else:  # EnemyStrike
        y = (.79 * s.band(270, 1980) + .43 * np.tanh(2.4 * s.tone(270 * np.exp(-t * 8) + 100)))
        y *= s.decay(.047) * (.76 + .24 * np.cos(2 * np.pi * 31 * t))
    # Round the transients and trim both boundaries to a true zero crossing.
    y -= np.mean(y)
    y = np.tanh(y / np.percentile(np.abs(y), 97) * .87)
    y *= np.minimum(t / .002, 1) * np.minimum((t[-1] - t) / .013, 1)
    return np.rint(y * (.83 * 32767 / np.max(np.abs(y)))).astype("<i2")


if __name__ == "__main__":
    DEST.mkdir(exist_ok=True, parents=True)
    for index, name in enumerate(("Swing", "Pulse", "Miss", "Hit", "HammerSwing", "HammerHit", "HammerGround",
                                  "Hurt", "Parry", "Dash", "Land", "Inventory", "EnemyWindup", "EnemyStrike", "HammerLift",
                                  "StepStone", "StepSpore", "StepMetal")):
        variants = 2 if name in {"Swing", "Hit", "HammerSwing", "HammerHit", "Land"} else 1
        for variant in range(variants):
            pcm = render(name, 7153 + index * 41 + variant)
            with wave.open(str(DEST / (name + ("B" if variant else "") + ".wav")), "wb") as wav:
                wav.setparams((1, 2, RATE, len(pcm), "NONE", ""))
                wav.writeframes(pcm.tobytes())

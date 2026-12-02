"""Fuga sounds (44.1kHz 16-bit mono, the format ShrineSoundBank reads)."""
import numpy as np, wave, sys
from scipy import signal
SR = 44100
rng = np.random.default_rng(31)
out = sys.argv[1]


def write(name, x, peak=.88):
    x = x / (np.max(np.abs(x)) + 1e-9) * peak
    w = wave.open(out + "/" + name, "wb"); w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
    w.writeframes((np.clip(x, -1, 1) * 32767).astype("<i2").tobytes()); w.close()


def bp(x, lo, hi, order=2):
    return signal.sosfilt(signal.butter(order, [lo, hi], "bandpass", fs=SR, output="sos"), x)


def lp(x, f, order=2):
    return signal.sosfilt(signal.butter(order, f, "lowpass", fs=SR, output="sos"), x)


def sweep_bp(x, f0, f1, q=1.6, blocks=200):
    """Band-pass whose centre glides from f0 to f1 (block-wise, crossfaded)."""
    n = len(x); y = np.zeros(n); edges = np.linspace(0, n, blocks + 1).astype(int)
    for i in range(blocks):
        a, b = edges[i], edges[i + 1]
        fc = f0 * (f1 / f0) ** (i / (blocks - 1))
        lo, hi = fc / (1 + 1 / (2 * q)), fc * (1 + 1 / (2 * q))
        seg = x[max(0, a - 2048):b]
        f = bp(seg, lo, min(hi, SR / 2 - 100))[-(b - a):]
        y[a:b] = f
    return y


def crackle(n, density, lo=1800, hi=6000):
    imp = np.zeros(n); k = rng.random(n) < density / SR
    imp[k] = rng.standard_normal(k.sum()) * (.4 + rng.random(k.sum()))
    return bp(imp, lo, hi)


# 1. release: a fire whoosh as the arrow leaves the hand
n = int(SR * 1.15); t = np.arange(n) / SR
x = sweep_bp(rng.standard_normal(n), 1400, 320, 1.2)
env = np.minimum(1, t / .025) * np.exp(-t * 3.2)
thump = np.sin(2 * np.pi * np.cumsum(55 + 40 * np.exp(-t * 12)) / SR) * np.exp(-t * 9) * .7
x = x * env * 1.6 + crackle(n, 90) * np.exp(-t * 4) * .9 + thump
x *= np.minimum(1, (t[-1] - t) / .08)
write("fuga-release.wav", np.tanh(x * 1.3), .86)

# 2. roar: the pillar burning (sustained, then dying away)
n = int(SR * 8.6); t = np.arange(n) / SR
brown = np.cumsum(rng.standard_normal(n)); brown = signal.sosfilt(signal.butter(1, 20, "highpass", fs=SR, output="sos"), brown)
low = lp(brown, 260) * (.75 + .25 * np.sin(2 * np.pi * .7 * t))
mid = bp(rng.standard_normal(n), 280, 1300) * (.55 + .45 * np.sin(2 * np.pi * 11 * t + 3 * np.sin(2 * np.pi * .9 * t)))
sub = np.sin(2 * np.pi * 34 * t) * .35
cr = crackle(n, 70) * np.exp(-t * .15)
x = low / np.std(low) * .9 + mid / np.std(mid) * .35 + sub + cr * 2.5
env = np.minimum(1, t / .35) * (1 - np.clip((t - 7.2) / 1.4, 0, 1) ** 1.5)
write("fuga-roar.wav", np.tanh(x * env * .8), .82)

# 3. fold: everything drawn back in, a rising swell that snaps shut, then a soft deep boom
n = int(SR * 2.9); t = np.arange(n) / SR
cut = 2.05
pre = t < cut
sw = sweep_bp(rng.standard_normal(n), 180, 2600, 1.4)
rise = np.where(pre, (t / cut) ** 3, 0)
tone = np.sin(2 * np.pi * np.cumsum(70 + 330 * (np.clip(t / cut, 0, 1) ** 2)) / SR) * rise * .35
boomt = np.clip(t - cut, 0, None)
boom = np.where(~pre, np.sin(2 * np.pi * np.cumsum(np.where(~pre, 52 * np.exp(-boomt * 1.5) + 28, 0)) / SR) * np.exp(-boomt * 3.2), 0)
x = sw * rise * 1.4 + tone + boom * 1.1
x[pre] *= np.minimum(1, (cut - t[pre]) / .006)
write("fuga-fold.wav", np.tanh(x * 1.2), .85)
print("ok")

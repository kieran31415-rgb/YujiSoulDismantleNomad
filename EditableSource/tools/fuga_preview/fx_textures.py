"""Generates the Fuga (Domain Furnace) VFX textures: ShrineBeta/Assets/FX/*.png.
Every texture is straight (non-premultiplied) RGBA; RGB is kept meaningful in transparent texels so
bilinear filtering never pulls in dark fringes. Run: python3 fx_textures.py <outdir>"""
import sys, os
import numpy as np
from PIL import Image

OUT = sys.argv[1] if len(sys.argv) > 1 else "fx"
os.makedirs(OUT, exist_ok=True)


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def lattice_noise(w, h, gx, gy, seed, wrapx=True, wrapy=True):
    """Value noise on a gx*gy lattice, smoothly interpolated to w*h (periodic when wrapping)."""
    rng = np.random.default_rng(seed)
    g = rng.random((gy + 1, gx + 1))
    if wrapx: g[:, -1] = g[:, 0]
    if wrapy: g[-1, :] = g[0, :]
    xs = np.linspace(0, gx, w, endpoint=not wrapx)
    ys = np.linspace(0, gy, h, endpoint=not wrapy)
    xi = np.minimum(xs.astype(int), gx - 1); yi = np.minimum(ys.astype(int), gy - 1)
    fx = xs - xi; fy = ys - yi
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy)
    a = g[yi][:, xi]; b = g[yi][:, xi + 1]; c = g[yi + 1][:, xi]; d = g[yi + 1][:, xi + 1]
    top = a + (b - a) * fx[None, :]; bot = c + (d - c) * fx[None, :]
    return top + (bot - top) * fy[:, None]


def fbm(w, h, gx, gy, seed, octaves=4, wrapx=True, wrapy=True):
    acc = np.zeros((h, w)); amp = 1.0; tot = 0.0
    for o in range(octaves):
        acc += amp * lattice_noise(w, h, gx * 2 ** o, gy * 2 ** o, seed + o * 101, wrapx, wrapy)
        tot += amp; amp *= .5
    return acc / tot


def save(name, rgb, a):
    # rows are generated with index == v; PNG row 0 is the top, which Unity samples at v=1: flip
    img = np.dstack([np.clip(rgb, 0, 1), np.clip(a, 0, 1)])[::-1]
    Image.fromarray((img * 255 + .5).astype(np.uint8), "RGBA").save(os.path.join(OUT, name))


def radius_grid(n):
    y, x = np.mgrid[0:n, 0:n]
    x = (x + .5) / n * 2 - 1; y = (y + .5) / n * 2 - 1
    return x, y, np.sqrt(x * x + y * y)


# 1 ---- soft glow (two-scale falloff, reaches exactly 0 at the rim)
def glow():
    n = 256; x, y, r = radius_grid(n)
    a = .5 * np.exp(-(r / .14) ** 2) + .5 * np.exp(-(r / .46) ** 2)
    a *= smooth(1.0, .82, r)
    a /= a.max()
    save("fuga_glow.png", np.ones((n, n, 3)), a)


# 2 ---- cel-shaded anime fire billows, 2x2 atlas
CORE = np.array([1.0, .98, .86]); YEL = np.array([1.0, .86, .32]); ORA = np.array([1.0, .52, .10])
RED = np.array([.88, .17, .05]); DARK = np.array([.42, .05, .03])


def band_colour(f, dark_mask):
    w = .018
    c = np.zeros(f.shape + (3,)) + RED
    for col, th in ((ORA, .22), (YEL, .42), (CORE, .68)):
        k = smooth(th - w, th + w, f)[..., None]
        c = c * (1 - k) + col * k
    d = (dark_mask * (1 - smooth(.30, .40, f)))[..., None]
    return c * (1 - d) + DARK * d


def puffs():
    n = 256; cells = []
    for s in range(4):
        x, y, r = radius_grid(n)
        wx = fbm(n, n, 4, 4, 11 + s * 7, 4) - .5; wy = fbm(n, n, 4, 4, 23 + s * 7, 4) - .5
        xx = x + .46 * wx; yy = y + .40 * wy + .10
        rr = np.sqrt(xx * xx + yy * yy); th = np.arctan2(-yy, xx)
        ang = fbm(512, 1, 7, 1, 77 + s, 3, True, False)[0]
        R = .54 + .30 * ang[((th + np.pi) / (2 * np.pi) * 511).astype(int)] + .16 * np.maximum(0, np.sin(th)) ** 2
        detail = fbm(n, n, 6, 6, 91 + s * 3, 4) - .5
        f = (1 - rr / R) * .92 + .36 * detail
        dark = smooth(.58, .70, fbm(n, n, 5, 5, 300 + s, 3))
        col = band_colour(f, dark)
        a = smooth(.035, .075, f) * smooth(1.0, .86, np.maximum(np.abs(x), np.abs(y)))
        cells.append((col, a))
    rgb = np.zeros((2 * n, 2 * n, 3)); al = np.zeros((2 * n, 2 * n))
    for i, (c, a) in enumerate(cells):
        oy, ox = (i // 2) * n, (i % 2) * n
        rgb[oy:oy + n, ox:ox + n] = c; al[oy:oy + n, ox:ox + n] = a
    save("fuga_puff.png", rgb, al)


# 3 ---- flowing vertical flame (tiles along V): the pillar's body
def flame():
    w, h = 256, 512
    u = (np.arange(w) + .5) / w
    prof = 1 - np.abs(2 * u - 1) ** 1.5
    n1 = fbm(w, h, 10, 2, 5, 4, False, True)
    n2 = fbm(w, h, 3, 6, 9, 3, False, True)
    streak = np.sin(u[None, :] * np.pi * 9 + 3.0 * n2) * .5 + .5
    f = prof[None, :] * .92 + .80 * (n1 - .5) + .30 * (streak - .5)
    col = band_colour(f * .98, np.zeros_like(f))
    a = smooth(.07, .13, f)
    save("fuga_flame.png", col, a)


# 4 ---- streamer ribbon (grey: hue comes from the vertex colour; tiles along V)
def ribbon():
    w, h = 128, 512
    u = (np.arange(w) + .5) / w
    nv = fbm(1, h, 1, 10, 41, 4, False, True)[:, 0]
    nv2 = fbm(1, h, 1, 23, 43, 3, False, True)[:, 0]
    half = .40 + .07 * (nv - .5) * 2 + .04 * (nv2 - .5) * 2
    d = np.abs(u[None, :] - .5)
    a = smooth(half[:, None] + .02, half[:, None] - .03, d)
    fib = fbm(w, h, 12, 2, 55, 3, False, True)
    lum = .74 + .26 * fib + .22 * (1 - smooth(0, .22, d))
    rgb = np.repeat(np.clip(lum, 0, 1)[..., None], 3, axis=2)
    save("fuga_ribbon.png", rgb, a)


# 5 ---- thin light line (gaussian across the width)
def line():
    w, h = 64, 8
    u = (np.arange(w) + .5) / w
    a = .65 * np.exp(-((u - .5) / .10) ** 2) + .35 * np.exp(-((u - .5) / .24) ** 2)
    a = a / a.max() * smooth(.5, .40, np.abs(u - .5))
    save("fuga_line.png", np.ones((h, w, 3)), np.repeat(a[None, :], h, 0))


# 6 ---- light ray (soft across, fibres along, fades toward the far end v=1)
def ray():
    w, h = 64, 256
    u = (np.arange(w) + .5) / w; v = (np.arange(h) + .5) / h
    across = np.exp(-((u - .5) / .22) ** 2) * smooth(.5, .38, np.abs(u - .5))
    fib = .75 + .25 * fbm(w, h, 10, 2, 61, 3, True, False)
    along = (1 - v) ** 1.25 * smooth(0, .05, v)
    a = across[None, :] * fib * along[:, None]
    save("fuga_ray.png", np.ones((h, w, 3)), a / a.max())


# 7 ---- lens flare star: long horizontal streak, shorter vertical spike, hot core
def flare():
    n = 256; x, y, r = radius_grid(n)
    hz = 1.4 * np.exp(-(y / .02) ** 2) * np.exp(-(np.abs(x) / .5) ** 1.1)
    vt = .9 * np.exp(-(x / .02) ** 2) * np.exp(-(np.abs(y) / .26) ** 1.2)
    dg = .18 * (np.exp(-((x - y) / .02) ** 2) + np.exp(-((x + y) / .02) ** 2)) * np.exp(-(r / .16) ** 1.5)
    core = np.exp(-(r / .07) ** 2) + .35 * np.exp(-(r / .22) ** 2)
    a = np.clip(hz + vt + dg + core, 0, None) * smooth(1, .9, r)
    save("fuga_flare.png", np.ones((n, n, 3)), a / a.max())


# 8 ---- spark streak: hot head at v=1, fading tail
def spark():
    w, h = 16, 64
    u = (np.arange(w) + .5) / w; v = (np.arange(h) + .5) / h
    a = np.exp(-((u - .5) / .2) ** 2)[None, :] * (v ** 1.6 * smooth(1, .9, v))[:, None]
    save("fuga_spark.png", np.ones((h, w, 3)), a / a.max())


# 9 ---- smoke puff
def smoke():
    n = 256; x, y, r = radius_grid(n)
    wx = fbm(n, n, 3, 3, 71, 4) - .5; wy = fbm(n, n, 3, 3, 73, 4) - .5
    rr = np.sqrt((x + .4 * wx) ** 2 + (y + .4 * wy) ** 2)
    det = fbm(n, n, 6, 6, 79, 4)
    a = smooth(.95, .35, rr) * (.45 + .55 * det)
    lum = .62 + .38 * det - .15 * (y * .5 + .5)
    save("fuga_smoke.png", np.repeat(np.clip(lum, 0, 1)[..., None], 3, 2), a)


# 10 ---- shock ring (lies on the ground)
def ring():
    n = 256; x, y, r = radius_grid(n)
    th = np.arctan2(y, x)
    wob = .012 * np.sin(th * 9) + .008 * np.sin(th * 23 + 1)
    a = np.exp(-((r - .88 - wob) / .035) ** 2) + .35 * np.exp(-((r - .80) / .10) ** 2) + .08 * smooth(0, .85, r)
    a *= smooth(1, .96, r)
    save("fuga_ring.png", np.ones((n, n, 3)), a / a.max())


# 11 ---- single anime flame tongues, 2x2 atlas (v=0 base, v=1 pointed tip)
def tongues():
    n = 256; cells = []
    for c in range(4):
        u = (np.arange(n) + .5) / n * 2 - 1          # -1..1 across
        v = (np.arange(n) + .5) / n                  # 0 base .. 1 tip
        U_, V_ = np.meshgrid(u, v)
        wob = fbm(1, n, 1, 7, 400 + c, 3, False, False)[:, 0] - .5
        lean = (.55 * wob + .12 * ((c % 2) * 2 - 1)) * V_ ** 1.3
        hw = .88 * (1 - V_) ** .62 * smooth(0, .30, V_) ** .5 + .015
        det = fbm(n, n, 6, 10, 420 + c, 4, False, False) - .5
        f = (1 - np.abs(U_ - lean) / hw) * .95 + .55 * det * (.35 + .65 * V_)
        if c >= 2:   # a forked tip: a second, thinner tongue peeling off one side
            side = .38 if c == 2 else -.38
            lean2 = lean + side * smooth(.35, 1, V_) ** 1.2
            hw2 = .30 * (1 - V_) ** .7 * smooth(.30, .55, V_) + .01
            f2 = (1 - np.abs(U_ - lean2) / hw2) * .95 + .45 * det
            f = np.maximum(f, f2 * smooth(.3, .5, V_) - .6 * smooth(.82, .98, V_))
        col = band_colour(f * 1.04 - .10 * V_, np.zeros_like(f))
        a = smooth(.04, .09, f) * smooth(0, .05, V_) * (1 - smooth(.94, 1, V_))
        cells.append((col, a))
    rgb = np.zeros((2 * n, 2 * n, 3)); al = np.zeros((2 * n, 2 * n))
    for i, (cc, a) in enumerate(cells):
        oy, ox = (i // 2) * n, (i % 2) * n
        rgb[oy:oy + n, ox:ox + n] = cc; al[oy:oy + n, ox:ox + n] = a
    save("fuga_tongue.png", rgb, al)


# 12 ---- the flame body: the same flowing column, but big smooth tongues (fewer, broader bands, softer edges)
def body():
    w, h = 256, 512
    u = (np.arange(w) + .5) / w
    prof = 1 - np.abs(2 * u - 1) ** 1.25
    n1 = fbm(w, h, 4, 2, 501, 3, False, True)
    n2 = fbm(w, h, 2, 3, 503, 3, False, True)
    streak = np.sin(u[None, :] * np.pi * 5 + 2.5 * n2) * .5 + .5
    f = prof[None, :] * .95 + .48 * (n1 - .5) + .16 * (streak - .5)
    c = np.zeros(f.shape + (3,)) + RED
    for col, th in ((ORA, .22), (YEL, .40), (CORE, .60)):
        k = smooth(th - .035, th + .035, f)[..., None]
        c = c * (1 - k) + col * k
    a = smooth(.05, .17, f)
    save("fuga_body.png", c, a)


# 13 ---- volumetric flow (tiles both ways): soft rising streaks for the 3D shells of the column
def flow():
    n = 256
    n1 = fbm(n, n, 6, 2, 601, 4, True, True)
    n2 = fbm(n, n, 12, 4, 603, 3, True, True)
    v = .62 * n1 + .38 * n2
    a = .10 + .90 * smooth(.40, .70, v)
    lum = .65 + .35 * smooth(.30, .80, v)
    save("fuga_flow.png", np.repeat(lum[..., None], 3, 2), a)


# 14 ---- wisp: a soft band of flame for the red ribbons (soft edges, fibres along it, tiles along V)
def wisp():
    w, h = 64, 256
    u = (np.arange(w) + .5) / w
    across = np.exp(-((u - .5) / .26) ** 2) * smooth(.5, .40, np.abs(u - .5))
    fib = fbm(w, h, 8, 3, 701, 3, False, True)
    a = across[None, :] * (.45 + .55 * smooth(.25, .75, fib))
    lum = .78 + .22 * fib
    save("fuga_wisp.png", np.repeat(lum[..., None], 3, 2), a / a.max())


for fn in (glow, puffs, flame, ribbon, line, ray, flare, spark, smoke, ring, tongues, body, flow, wisp):
    fn()
print("textures ->", OUT, sorted(os.listdir(OUT)))

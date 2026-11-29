"""R60 hit VFX prototype (offline preview, 1:1 design for the C# ShrineVfxDriver).

A successful Dismantle / Cleave hit, drawn the way the Domain Furnace is: soft textured layers, HDR glow at low
alpha (pseudo-additive), anti-aliased ink, eased timing, everything oriented to the real cut.
Batches (draw order): SMOKE, GLOW, SHOCK, INK, SPARK, FLARE.
"""
import math, os, sys, struct, subprocess
import numpy as np
from PIL import Image
import fuga_proto as F
from fuga_proto import V, norm, Camera, clip_project

UP = V(0, 1, 0)
B_SMOKE, B_GLOW, B_SHOCK, B_INK, B_SPARK, B_FLARE = range(6)
BATCH_TEX = ["smoke", "glow", "line", "blade", "spark", "flare"]
TEXFILE = {"smoke": "fuga_smoke", "glow": "fuga_glow", "line": "fuga_line", "blade": "fx_blade", "spark": "fuga_spark",
           "flare": "fuga_flare"}


def C(r, g, b, a=1.0): return np.array([r, g, b, a], dtype=np.float64)
def clamp01(x): return 0.0 if x < 0 else (1.0 if x > 1 else x)
def smooth(x): x = clamp01(x); return x * x * (3 - 2 * x)
def ease_out(x): x = 1 - clamp01(x); return 1 - x * x * x
def lum(c): return .3 * c[0] + .59 * c[1] + .11 * c[2]


class Fx(F.Fx):
    def __init__(self, eye):
        self.eye = eye
        self.v = [[] for _ in BATCH_TEX]; self.uv = [[] for _ in BATCH_TEX]
        self.c = [[] for _ in BATCH_TEX]; self.t = [[] for _ in BATCH_TEX]


def glow_boost(c):
    """Bright colours glow: brighter than white at lower alpha (adds light instead of covering)."""
    if lum(c) > .55:
        d = c.copy(); d[:3] *= 1.7; d[3] *= .62; return d
    return c


PX = [0.0017]   # world size of one pixel at 1m (set per camera)


def min_width(w, p, eye, col, px=1.6):
    """Thin lines alias and crawl in VR: below ~1.6 pixels a line keeps that width and fades instead."""
    m = np.linalg.norm(p - eye) * PX[0] * px
    if w >= m: return w, col
    c = col.copy(); c[3] *= w / m
    return m, c


class Driver:
    def __init__(self, seed=1):
        self.rng = np.random.default_rng(seed)
        self.puffs = []; self.streaks = []; self.rings = []; self.lines = []; self.cuts = []; self.glints = []

    # ---------------- random helpers (UnityEngine.Random equivalents)
    def r(self, a, b): return float(self.rng.uniform(a, b))
    def sphere(self):
        v = self.rng.normal(size=3); v /= np.linalg.norm(v); return v * self.rng.uniform() ** (1 / 3)
    def onsphere(self):
        v = self.rng.normal(size=3); return v / np.linalg.norm(v)

    # ---------------- emitters (same API as the C# driver)
    def add_puff(self, p, v, size, grow, life, drag, grav, col, delay=0.0, smoke=True):
        self.puffs.append(dict(p=p.copy(), v=v.copy(), size=size, grow=grow, life=life, age=-delay, drag=drag, grav=grav,
                               col=col, smoke=smoke, rot=self.r(0, 6.283), spin=self.r(-1.5, 1.5)))
    def flash(self, p, size, life, col): self.add_puff(p, V(0, 0, 0), size * .5, size * 1.5, life, 0, 0, col, 0, False)
    def add_streak(self, p, v, length, width, life, drag, grav, col, delay=0.0):
        self.streaks.append(dict(p=p.copy(), v=v.copy(), length=length, width=width, life=life, age=-delay, drag=drag,
                                 grav=grav, col=col))
    def add_ring(self, c, n, r0, r1, width, life, col, delay=0.0):
        self.rings.append(dict(c=c, n=norm(n), r0=r0, r1=r1, width=width, life=life, age=-delay, col=col))
    def add_line(self, a, b, width, life, col, ink, delay=0.0, grow=0.0):
        self.lines.append(dict(a=a, b=b, width=width, life=life, age=-delay, col=col, ink=ink, grow=grow))
    def add_cut(self, c, along, across, length, core, rim, life, hold, wipe, sharp, delay=0.0, glint=True):
        self.cuts.append(dict(c=c, d=norm(along), s=norm(across), L=length, core=core, rim=rim, life=life, hold=hold,
                              wipe=wipe, sharp=sharp, age=-delay, glint=glint))
    def add_glint(self, p, size, life, col, axis, delay=0.0):
        self.glints.append(dict(p=p, size=size, life=life, col=col, axis=axis, age=-delay))

    # ---------------- composites
    def impact_frame(self, p, view, size, spikes, life):
        u = np.cross(view, UP)
        if u @ u < 1e-4: u = np.cross(view, V(1, 0, 0))
        u = norm(u); w = norm(np.cross(view, u))
        off = self.r(0, 6.283)
        for k in range(spikes):
            a = off + (k + self.r(-.3, .3)) * 6.283 / spikes
            d = u * math.cos(a) + w * math.sin(a)
            r0 = size * self.r(.22, .32); r1 = r0 + size * self.r(.45, .9)
            self.add_line(p + d * r0, p + d * r1, size * self.r(.026, .04), life, C(0, 0, 0, .95), True, 0, .025)

    def directional_sparks(self, p, n, line, count, vmin, vmax, col):
        for i in range(count):
            side = 1 if i % 2 == 0 else -1
            d = line * side * self.r(.55, 1.0) + n * self.r(.15, .7) + self.sphere() * .35
            self.add_streak(p, norm(d) * self.r(vmin, vmax), .04, .009, self.r(.2, .35), 3.0, 4.0, col)

    def blood_spray(self, p, n, line, count):
        for i in range(count):
            d = n * self.r(.6, 1.2) + line * self.r(-.9, .9) + self.sphere() * .45
            self.add_streak(p + self.sphere() * .02, norm(d) * self.r(1.4, 3.8), .03, self.r(.012, .022),
                            self.r(.45, .8), .8, 9.8, C(.34, .012, .012, .95))

    def blood_mist(self, p, n, count):
        for i in range(count):
            self.add_puff(p + n * .03 + self.sphere() * .03, n * self.r(.4, .9) + self.sphere() * .35, self.r(.04, .07),
                          self.r(.15, .25), self.r(.35, .55), 3.0, .6, C(.30, .015, .015, .4))

    def fractures(self, p, n, line, size, count, view):
        """Sukuna's extra cuts round the main one: small razor cuts, staggered."""
        for i in range(count):
            ang = self.r(-38, 38) * math.pi / 180
            k = np.cross(n, line)
            d = norm(line * math.cos(ang) + k * math.sin(ang))
            at = p + line * self.r(-.5, .5) * size + self.sphere() * .04 + n * .012
            ln = size * self.r(.25, .5)
            s = np.cross(view, d)
            if s @ s < 1e-6: s = np.cross(n, d)
            self.add_cut(at, d, norm(s), ln, size * .016, size * .026, .3, .03, .03, False, self.r(.015, .07), False)

    # ---------------- simulation
    def step(self, dt):
        for L in (self.puffs, self.streaks, self.rings, self.lines, self.cuts, self.glints):
            keep = []
            for q in L:
                q['age'] += dt
                if q['age'] >= q['life']: continue
                if q['age'] > 0 and 'v' in q:
                    q['v'] = q['v'] * max(0.0, 1 - q['drag'] * dt) + V(0, -1, 0) * q['grav'] * dt
                    q['p'] = q['p'] + q['v'] * dt
                keep.append(q)
            L[:] = keep

    # ---------------- drawing
    def build(self, fx, cam):
        eye = cam.pos; right = cam.r; up = cam.u
        for q in self.puffs:
            if q['age'] < 0: continue
            t = q['age'] / q['life']
            if q['smoke']:
                a = q['col'][3] * smooth(q['age'] / .06) * (1 - t) ** 1.2
                col = q['col'].copy(); col[:3] *= 1 - .35 * t; col[3] = a
                size = q['size'] + q['grow'] * ease_out(t)
                fx.billboard(B_SMOKE, q['p'], size, q['rot'] + q['spin'] * q['age'], col, -1)
            else:
                a = q['col'][3] * clamp01(q['age'] / .012) * (1 - t) ** 1.4
                col = glow_boost(q['col']); col = col.copy(); col[3] *= a / max(1e-6, q['col'][3])
                fx.billboard(B_GLOW, q['p'], q['size'] + q['grow'] * t, 0, col, -1)
        for q in self.streaks:
            if q['age'] < 0: continue
            t = q['age'] / q['life']
            sp = np.linalg.norm(q['v'])
            d = q['v'] / sp if sp > 1e-4 else UP
            L = max(q['length'], sp * .03)
            col = glow_boost(q['col']); col = col.copy(); col[3] *= (1 - t) ** 1.2
            w, col = min_width(q['width'], q['p'], eye, col, 2.2)
            fx.axial(B_SPARK, q['p'] - d * L, q['p'], w * .5, w * .5, col, col)
        for q in self.rings:
            if q['age'] < 0: continue
            t = q['age'] / q['life']
            e = ease_out(t)
            col = glow_boost(q['col']); col = col.copy(); col[3] *= (1 - t) ** 1.5
            self.ring_strip(fx, q['c'], q['n'], q['r0'] + (q['r1'] - q['r0']) * e, q['width'] * (1 - .6 * t), col)
        for q in self.lines:
            if q['age'] < 0: continue
            t = q['age'] / q['life']
            env = clamp01(q['age'] / .02) * (1 - t) ** 2
            g = 1.0 if q['grow'] <= 0 else ease_out(q['age'] / q['grow'])
            b = q['a'] + (q['b'] - q['a']) * g
            if q['ink']:
                rim = C(.95, .96, 1.0, .7 * env * q['col'][3] / .95)
                core = q['col'].copy(); core[3] = min(1.0, core[3] * 1.05) * env
                self.lens(fx, B_INK, q['a'], b, q['width'] * 1.18, rim, eye)
                self.lens(fx, B_INK, q['a'], b, q['width'], core, eye)
            else:
                col = glow_boost(q['col']); col = col.copy(); col[3] *= env
                self.lens(fx, B_SHOCK, q['a'], b, q['width'], col, eye)
        for q in self.cuts:
            if q['age'] < 0: continue
            self.cut(fx, q)
        for q in self.glints:
            if q['age'] < 0: continue
            t = q['age'] / q['life']
            k = ease_out(q['age'] / .03) * (1 - t) ** 1.6
            col = q['col'].copy(); col[3] *= k
            # the long arm along the cut, as seen on screen
            ax = q['axis']; sx = ax @ right; sy = ax @ up
            rot = math.atan2(sy, sx)
            fx.billboard(B_FLARE, q['p'], q['size'] * (.75 + .5 * ease_out(t)), rot, col, -1)

    def lens(self, fx, b, a, e, w, col, eye, sections=7):
        """A stroke from a to e facing the eye, tapered to points at both ends (soft blade profile across)."""
        d = e - a
        if d @ d < 1e-10: return
        m = (a + e) * .5
        w, col = min_width(w, m, eye, col)
        side = np.cross(d, eye - m)
        if side @ side < 1e-14: return
        side = norm(side)
        pts = [a + d * (i / (sections - 1)) for i in range(sections)]
        hw = [w * .5 * max(0.0, math.sin(math.pi * i / (sections - 1))) ** .85 for i in range(sections)]
        base = len(fx.v[b])
        for i in range(sections):
            fx.v[b] += [pts[i] - side * hw[i], pts[i] + side * hw[i]]
            fx.uv[b] += [(0, i / (sections - 1)), (1, i / (sections - 1))]
            fx.c[b] += [col, col]
        for i in range(sections - 1):
            q = base + i * 2
            fx.t[b] += [q, q + 1, q + 3, q, q + 3, q + 2]

    def ring_strip(self, fx, c, n, r, w, col, seg=48):
        """A circle of radius r round c in the plane normal n, drawn as a ribbon that faces the eye (so it never
        thins to nothing when the circle is seen edge-on)."""
        if r <= 0 or w <= 0: return
        eye = fx.eye
        w, col = min_width(w, c, eye, col)
        u = np.cross(n, UP)
        if u @ u < 1e-4: u = np.cross(n, V(1, 0, 0))
        u = norm(u); v = norm(np.cross(n, u))
        base = len(fx.v[B_SHOCK])
        for k in range(seg + 1):
            a = k * 6.283185 / seg
            d = u * math.cos(a) + v * math.sin(a)
            tan = v * math.cos(a) - u * math.sin(a)
            P = c + d * r
            side = np.cross(tan, eye - P)
            side = norm(side) * (w * .5) if side @ side > 1e-12 else d * (w * .5)
            fx.v[B_SHOCK] += [P - side, P + side]
            fx.uv[B_SHOCK] += [(0, k / seg), (1, k / seg)]
            fx.c[B_SHOCK] += [col, col]
            if k > 0:
                j = base + (k - 1) * 2
                fx.t[B_SHOCK] += [j, j + 2, j + 1, j + 1, j + 2, j + 3]

    def cut(self, fx, q):
        """The razor cut (Slash Colour default: black core, silver rim): it draws itself across in a blink with a
        white-hot head, a hot line burns down its middle for a moment, then it thins and fades."""
        age = q['age']; life = q['life']; hold = q['hold']
        reveal = ease_out(age / q['wipe']) if q['wipe'] > 0 else 1.0
        t = 0.0 if age <= hold else clamp01((age - hold) / max(1e-3, life - hold))
        fade = (1 - t) ** 2
        Lk = 1 - .08 * t; Wk = 1 - .6 * t
        n = 13
        L = q['L'] * Lk
        x0 = -.5 * L
        # sections up to the reveal point, with the drawing head pointed
        def profile(tt):
            if q['sharp']: return max(0.0, 1 - abs(2 * tt - 1)) ** .8
            return max(0.0, math.sin(math.pi * tt)) ** .85
        eye = fx.eye
        def layer(b, width, col):
            width, col = min_width(width, q['c'], eye, col)
            base = len(fx.v[b])
            for i in range(n):
                tt = i / (n - 1) * reveal
                head = 1.0 if reveal >= .999 else smooth((reveal - tt) / .12)
                pr = profile(tt) * head
                tilt = .045 * math.sin(tt * math.pi * 1.45)
                up_w = .5 * width * pr * (1 + tilt); lo_w = .5 * width * pr * (1 - tilt * .65)
                p = q['c'] + q['d'] * (x0 + L * tt)
                fx.v[b] += [p - q['s'] * lo_w, p + q['s'] * up_w]
                fx.uv[b] += [(0, tt), (1, tt)]
                fx.c[b] += [col, col]
            for i in range(n - 1):
                j = base + i * 2
                fx.t[b] += [j, j + 1, j + 3, j, j + 3, j + 2]
        hot = 1 - smooth(age / .11)          # white-hot at the instant of the cut, cooling to ink
        glow = C(1.25, 1.35, 1.65, (.16 + .22 * hot) * fade * (1 - .5 * t))
        rim = C(.82, .87, .95, .7 * fade)
        ink = np.array([.008, .009, .014]); white = np.array([2.5, 2.6, 2.9])
        core = C(*(ink + (white - ink) * hot), .96 * fade)
        layer(B_SHOCK, q['rim'] * 3.4 * Wk, glow)
        layer(B_INK, q['rim'] * Wk, rim)
        layer(B_INK, q['core'] * Wk, core)
        if q['glint'] and reveal < .999:
            headp = q['c'] + q['d'] * (x0 + L * reveal)
            ax = q['d']
            fx_size = max(.06, q['rim'] * 3.5)
            self.glints.append(dict(p=headp + 0 * ax, size=fx_size, life=.0001, col=C(2.4, 2.5, 2.8, .8), axis=ax, age=0))


# ---------------------------------------------------------------- the hits (ports of ShrineVfx.OnStrong / WeakHit)
def on_strong(d, cam, p, n, line, strong_len_mult, body=True, cleave=False):
    size = .42 if cleave else .5 + (.95 - .5) * clamp01((strong_len_mult - 1) / 3.5)
    view = norm(cam.pos - p)
    cut_n = np.cross(line, n)
    cut_n = norm(cut_n) if cut_n @ cut_n > 1e-6 else view
    d.add_glint(p + view * .03, size * .8, .09, C(2.2, 2.3, 2.6, .9), line)
    d.flash(p + view * .02, size * .55, .06, C(1, 1, 1, .6))
    d.impact_frame(p, view, size, 5 if cleave else 6, .075)
    d.add_ring(p, cut_n, .03, size * 1.5, .015 * size / .6, .2, C(1, 1, 1, .7))
    d.add_ring(p, cut_n, .05, size * 1.9, .03 * size / .6, .28, C(0, 0, 0, .35), .03)
    d.directional_sparks(p, n, line, 10 if cleave else 14, 3.0, 9.0, C(.93, .96, 1.0, 1.0))
    if body:
        d.blood_spray(p, n, line, 10 if cleave else 12)
        d.blood_mist(p, n, 2 if cleave else 3)
    d.fractures(p, n, line, size, 3 if cleave else 4, view)


def weak_hit(d, cam, p, n, line, body=True):
    view = norm(cam.pos - p)
    d.add_glint(p + view * .02, .2, .07, C(2.2, 2.3, 2.6, .85), line)
    d.impact_frame(p, view, .26, 3, .06)
    d.directional_sparks(p, n, line, 5, 2.0, 6.0, C(.93, .96, 1.0, 1.0))
    if body:
        d.blood_spray(p, n, line, 4)
        d.blood_mist(p, n, 1)


def body_cut(d, cam, p, n, line, length, core, rim, life, hold, wipe, sharp):
    view = norm(cam.pos - p)
    across = np.cross(view, line)
    if across @ across < 1e-6: across = np.cross(n, line)
    d.add_cut(p + n * .006 + view * .002, line, norm(across), length, core, rim, life, hold, wipe, sharp)


# ---------------------------------------------------------------- scene and rendering
def mannequin(z=2.4):
    tris = []; cols = []
    def box(c, s, col):
        x, y, zz = c; sx, sy, sz = s
        P = [V(x + dx * sx, y + dy * sy, zz + dz * sz) for dx in (-.5, .5) for dy in (-.5, .5) for dz in (-.5, .5)]
        Fc = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        for f in Fc:
            q = [P[i] for i in f]
            tris.append([q[0], q[1], q[2]]); tris.append([q[0], q[2], q[3]]); cols.extend([col, col])
    skin = V(.55, .42, .36); cloth = V(.22, .24, .30); dark = V(.14, .14, .16)
    box((0, 1.27, z), (.42, .58, .24), cloth)
    box((0, 1.70, z), (.20, .25, .22), skin)
    box((-.30, 1.30, z), (.12, .55, .12), cloth); box((.30, 1.30, z), (.12, .55, .12), cloth)
    box((-.12, .55, z), (.15, .9, .16), dark); box((.12, .55, z), (.15, .9, .16), dark)
    G = 12
    for i in range(-G, G):
        for j in range(-2, G * 2):
            a = V(i, 0, j); b = a + V(1, 0, 0); c = a + V(1, 0, 1); dd = a + V(0, 0, 1)
            sh = .23 + .03 * ((i + j) % 2)
            tris.append([a, b, c]); tris.append([a, c, dd]); cols.extend([V(sh, sh * .95, sh * .9)] * 2)
    tris = np.array(tris); cols = np.array(cols)
    nrm = np.cross(tris[:, 1] - tris[:, 0], tris[:, 2] - tris[:, 0])
    nrm /= np.linalg.norm(nrm, axis=1, keepdims=True) + 1e-9
    Ld = norm(V(-.4, .8, -.5))
    lit = cols * (.38 + .62 * np.abs(nrm @ Ld))[:, None]
    return tris, np.clip(lit, 0, 1)


def load_textures():
    names = sorted(set(BATCH_TEX)); out = {}
    for nme in names:
        a = np.array(Image.open(os.path.join(F.TEXDIR, TEXFILE[nme] + ".png")).convert("RGBA")).astype(np.float32) / 255.0
        out[nme] = a[::-1].copy()
    return names, out


def render(d, cam, path, names, texs, world, bg=(.10, .11, .14)):
    W, Hh = cam.W, cam.H
    ys = np.linspace(0, 1, Hh)[:, None]
    top = np.array([.07, .08, .11]); hor = np.array(bg)
    sky = np.repeat((top[None, :] * (1 - ys) + hor[None, :] * ys)[:, None, :], W, 1).astype(np.float32)
    fx = Fx(cam.pos)
    d.build(fx, cam)
    wt, wc = world
    wv = cam.to_view(wt.reshape(-1, 3)).reshape(-1, 3, 3)
    wp = clip_project(cam, wv, np.repeat(wc[:, None, :], 3, 1))
    tex_index = {n: i for i, n in enumerate(names)}
    fxt = []; fxid = []
    for b in range(len(BATCH_TEX)):
        if not fx.t[b]: continue
        v = np.array(fx.v[b]); uv = np.array(fx.uv[b], dtype=np.float64); c = np.array(fx.c[b])
        idx = np.array(fx.t[b]).reshape(-1, 3)
        tv = cam.to_view(v[idx].reshape(-1, 3)).reshape(-1, 3, 3)
        pr = clip_project(cam, tv, np.concatenate([uv[idx], c[idx]], -1))
        fxt.append(pr); fxid += [tex_index[BATCH_TEX[b]]] * len(pr)
    fxt = np.concatenate(fxt, 0) if fxt else np.zeros((0, 3, 10))
    with open("/tmp/hframe.bin", "wb") as f:
        f.write(struct.pack("ii", W, Hh)); f.write(sky.tobytes())
        f.write(struct.pack("i", len(names)))
        for n in names:
            a = texs[n]
            f.write(struct.pack("iiii", a.shape[1], a.shape[0], 0, 0)); f.write(a.astype(np.float32).tobytes())
        f.write(struct.pack("i", len(wp))); f.write(wp.astype(np.float32).tobytes())
        f.write(struct.pack("i", len(fxt)))
        for tri, tid in zip(fxt, fxid):
            f.write(struct.pack("i", tid)); f.write(tri.astype(np.float32).tobytes())
    subprocess.run([os.path.join(os.path.dirname(os.path.abspath(__file__)), "raster"), "/tmp/hframe.bin", "/tmp/hframe.out"], check=True)
    img = np.fromfile("/tmp/hframe.out", np.float32).reshape(Hh, W, 3)
    Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)).save(path)


SCRIPT = [
    # (time, kind, point, outward, line)
    (.10, "dismantle", V(0, 1.30, 2.28), V(0, 0, -1), norm(V(1, .55, 0))),
    (1.10, "cleave", V(.02, 1.25, 2.28), V(0, 0, -1), norm(V(.18, 1, 0))),
    (2.00, "weak", V(-.10, 1.42, 2.28), V(0, 0, -1), norm(V(1, -.3, 0))),
    (2.12, "weak", V(.12, 1.18, 2.28), V(0, 0, -1), norm(V(1, .4, 0))),
    (2.24, "weak", V(-.30, 1.20, 2.23), V(-.3, 0, -1), norm(V(.2, 1, 0))),
    (2.36, "weak", V(.05, 1.66, 2.29), V(0, 0, -1), norm(V(1, .1, 0))),
]


def fire(d, cam, kind, p, n, line):
    n = norm(n)
    if kind == "dismantle":
        # CleaveSlashVisuals (strong Dismantle): length clamp(w*1.6,.65,2.05)*3*1.3, widths x2.25 (thickness 1.5 x High 1.5)
        body_cut(d, cam, p, n, line, 2.5, .019 * 2.25, .029 * 2.25, .25 * 1.8, .05 * 1.8, .04, False)
        on_strong(d, cam, p, n, line, 3.0)
    elif kind == "cleave":
        body_cut(d, cam, p, n, line, .65 * 1.8, .019 * 1.5 * .5, .029 * 1.5 * .5, .25 * 2.0, .05 * 2.0, .035, True)
        on_strong(d, cam, p, n, line, 1.0, cleave=True)
    else:
        # invisible weak Dismantle: the minor cut + the weak burst
        body_cut(d, cam, p, n, line, .6, .0055 * 1.5 * 1.5, .0085 * 1.5 * 1.5, .19 * 1.8, .035 * 1.8, .03, False)
        weak_hit(d, cam, p, n, line)


if __name__ == "__main__":
    out = sys.argv[1] if len(sys.argv) > 1 else "hvid"
    times = None
    if len(sys.argv) > 2 and sys.argv[2] not in ("", "-"): times = [float(x) for x in sys.argv[2].split(",")]
    W, Hh = (int(sys.argv[3]), int(sys.argv[4])) if len(sys.argv) > 4 else (640, 480)
    slow = float(sys.argv[5]) if len(sys.argv) > 5 else 1.0
    names, texs = load_textures()
    PX[0] = 2 * math.tan(math.radians(80) / 2) / Hh
    cam = Camera(V(0, 1.45, float(os.environ.get("CAMZ", "1.0"))), 0.0, math.radians(-2), 80, W, Hh)
    world = mannequin()
    d = Driver(7)
    os.makedirs(out, exist_ok=True)
    dt = 1 / 240.0
    end = max(times) + .001 if times else float(os.environ.get("END", "2.9"))
    step_out = (1 / 30.0) * slow   # frame spacing in sim time
    tnext = 0.0; t = 0.0; fired = set(); k = 0
    while t <= end:
        for i, (ts, kind, p, n, line) in enumerate(SCRIPT):
            if i not in fired and t >= ts:
                fired.add(i); fire(d, cam, kind, p, n, line)
        if times is not None:
            for tt in times:
                if abs(t - tt) < dt * .5:
                    render(d, cam, "%s/t_%05.3f.png" % (out, t), names, texs, world)
        elif t >= tnext - 1e-9:
            render(d, cam, "%s/%04d.png" % (out, k), names, texs, world); k += 1; tnext += step_out
        d.step(dt); t += dt
    print("done", k)

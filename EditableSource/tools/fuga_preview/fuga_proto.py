"""Fuga (Domain Furnace) VFX prototype. Every function here is ported 1:1 to Domain/ShrineFuga*.cs.
render(t) builds the frame's geometry, then raster.c draws it like Unity's Sprites/Default would."""
import math, struct, subprocess, os, sys
import numpy as np
from PIL import Image

M32 = 0xffffffff


def hash_i(n):
    """ShrineFurnaceFlow.Hash (int32 wrap-around arithmetic)."""
    n &= M32
    n = (((n << 13) & M32) ^ n) & M32
    n = (n * ((n * n * 15731 + 789221) & M32) + 1376312589) & M32
    return (n & 0x7fffffff) / 2147483648.0


def H(k, salt):
    return hash_i(k * 7919 + salt * 104729)


def V(x, y, z): return np.array([x, y, z], dtype=np.float64)


UP = V(0, 1, 0)


def norm(v):
    n = math.sqrt(float(v @ v))
    return v / n if n > 1e-9 else v * 0.0


def clamp01(x): return 0.0 if x < 0 else (1.0 if x > 1 else x)
def smooth(x): x = clamp01(x); return x * x * (3 - 2 * x)
def ease_out(x): x = 1 - clamp01(x); return 1 - x * x * x
def lerp(a, b, t): return a + (b - a) * t
def win(t, a, b, c, d): return smooth((t - a) / (b - a)) * (1 - smooth((t - c) / (d - c)))


def C4(r, g, b, a=1.0): return np.array([r, g, b, a], dtype=np.float64)


def with_a(c, a): d = c.copy(); d[3] = a; return d


# ---------------------------------------------------------------- batches (draw order = index)
# R56: the column is real 3D geometry - three nested shells, each split into the half facing away from you
# (drawn first) and the half facing you (drawn last), so the volume layers correctly from any side.
(B_SKY, B_RAY, B_RING, B_GGLOW, B_VEIN, B_SH2B, B_SH1B, B_FILB, B_SH0B, B_SH0F, B_HALO, B_SH1F, B_SH2F, B_FILF,
 B_PILLAR, B_STREAM, B_CORE, B_LINES, B_SPARK, B_SMOKE, B_FLASH, B_FLARE) = range(22)
BATCH_TEX = ["glow", "ray", "ring", "glow", "line", "flow", "flow", "line", "flow", "flow", "glow", "flow", "flow", "line",
             "flame", "wisp", "line", "line", "spark", "smoke", "glow", "flare"]
ORDER = list(range(22))   # draw order = batch index


class Fx:
    def __init__(self, eye):
        self.eye = eye
        self.v = [[] for _ in BATCH_TEX]; self.uv = [[] for _ in BATCH_TEX]
        self.c = [[] for _ in BATCH_TEX]; self.t = [[] for _ in BATCH_TEX]

    def quad(self, b, p, uv, c):
        base = len(self.v[b])
        self.v[b] += p; self.uv[b] += uv; self.c[b] += c
        self.t[b] += [base, base + 1, base + 2, base, base + 2, base + 3]

    def billboard(self, b, centre, size, rot, col, cell=-1):
        to = norm(self.eye - centre)
        r = norm(np.cross(UP, to)) if abs(to[1]) < .98 else V(1, 0, 0)
        u = np.cross(to, r)
        cs, sn = math.cos(rot), math.sin(rot)
        rr = (r * cs + u * sn) * (size * .5); uu = (u * cs - r * sn) * (size * .5)
        u0, v0, u1, v1 = (0, 0, 1, 1) if cell < 0 else ((cell % 2) * .5, (cell // 2) * .5, (cell % 2) * .5 + .5, (cell // 2) * .5 + .5)
        self.quad(b, [centre - rr - uu, centre + rr - uu, centre + rr + uu, centre - rr + uu],
                  [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], [col, col, col, col])

    def axial(self, b, a, e, wa, we, ca, ce, v0=0.0, v1=1.0):
        """Quad from a to e (half widths wa, we), turned to face the eye round its own axis."""
        d = e - a
        mid = (a + e) * .5
        side = np.cross(d, self.eye - mid)
        if side @ side < 1e-12: return
        side = norm(side)
        self.quad(b, [a - side * wa, a + side * wa, e + side * we, e - side * we],
                  [(0, v0), (1, v0), (1, v1), (0, v1)], [ca, ca, ce, ce])

    def strip(self, b, pts, hw, cols, vs, normal=None):
        """Ribbon through pts (half widths hw); faces the eye unless a fixed normal (ground) is given."""
        n = len(pts)
        if n < 2: return
        base = len(self.v[b])
        for i in range(n):
            tan = pts[min(n - 1, i + 1)] - pts[max(0, i - 1)]
            side = np.cross(tan, normal if normal is not None else (self.eye - pts[i]))
            if side @ side < 1e-14: side = V(1, 0, 0)
            side = norm(side) * hw[i]
            self.v[b] += [pts[i] - side, pts[i] + side]
            self.uv[b] += [(0, vs[i]), (1, vs[i])]
            self.c[b] += [cols[i], cols[i]]
        for i in range(n - 1):
            a = base + i * 2
            self.t[b] += [a, a + 1, a + 3, a, a + 3, a + 2]

    def raw(self, b, verts, uvs, cols, tris):
        """Append ready-made geometry (verts/uvs/cols as arrays, tris as indices into them)."""
        base = len(self.v[b])
        self.v[b] += list(verts); self.uv[b] += [tuple(x) for x in uvs]; self.c[b] += list(cols)
        self.t[b] += [base + int(i) for i in tris]

    def tongue(self, b, base, tip, hw, col, cell):
        """A flame-tongue sprite standing from base to tip, turned to face the eye round its own axis."""
        d = tip - base
        side = np.cross(d, self.eye - (base + tip) * .5)
        if side @ side < 1e-12: return
        side = norm(side) * hw
        u0, v0 = (cell % 2) * .5, (cell // 2) * .5
        self.quad(b, [base - side, base + side, tip + side, tip - side],
                  [(u0, v0), (u0 + .5, v0), (u0 + .5, v0 + .5), (u0, v0 + .5)], [col, col, col, col])

    def ground(self, b, centre, size, col, rot=0.0):
        cs, sn = math.cos(rot), math.sin(rot)
        x = V(cs, 0, sn) * (size * .5); z = V(-sn, 0, cs) * (size * .5)
        self.quad(b, [centre - x - z, centre + x - z, centre + x + z, centre - x + z],
                  [(0, 0), (1, 0), (1, 1), (0, 1)], [col, col, col, col])


# ---------------------------------------------------------------- the sequence
FOLD = 9.0          # fold-in begins (seconds after impact)
END = 13.4          # everything gone
BODY_H = 3.4        # the column's height in units of U
PREVIEW_ARROW = True
SEA = .9            # radius of the sea of fire, in U
PILLAR_H = 3.0      # pillar height in units of U


class Fuga:
    """One shot: release at t=0 from `start` toward the epicentre `epi` (on the ground)."""

    def __init__(self, start, epi, viewer):
        self.start = start; self.epi = epi
        flat = epi - viewer; flat[1] = 0
        self.U = max(22.0, min(100.0, math.sqrt(float(flat @ flat))))
        self.fwd = norm(flat) if flat @ flat > 1e-6 else V(0, 0, 1)
        self.right = norm(np.cross(UP, self.fwd))
        dist = float(np.linalg.norm(epi - start))
        self.flight = max(.45, min(1.1, dist / 70.0))
        self.build_veins()

    # -------------------------------------------------------- helpers
    def axis_point(self, y, tau):
        U = self.U
        sway = .022 * U * (y / (PILLAR_H * U)) * math.sin(y / (.9 * U) * 6.2832 - 1.5 * tau) \
            + .006 * U * math.sin(y / (.55 * U) * 6.2832 - 2.3 * tau)
        return self.epi + UP * y + self.right * sway

    def pillar_top(self, tau):
        return PILLAR_H * self.U * ease_out((tau - .1) / 1.15)

    def half_width(self, y, tau):
        U = self.U; top = self.pillar_top(tau)
        if top < .01: return 0.0
        body = .17 * U * (1 + .13 * math.sin(6.2832 * (y / (.45 * U) - .9 * tau)) + .07 * math.sin(6.2832 * (y / (.17 * U) - 1.7 * tau)))
        flare = 1 + 1.1 * math.exp(-y / (.09 * U))
        taper = (1 - smooth((y - .55 * top) / (.45 * top))) ** .7
        bulb = .55 * math.exp(-((y - top) / (.12 * U)) ** 2) * (1 - smooth((tau - .7) / .9))
        thin = lerp(1.0, .10, smooth((tau - FOLD) / 1.0))
        return body * (flare * taper + bulb) * thin

    def fold_centre(self):
        return self.epi + UP * (.5 * self.U)

    # -------------------------------------------------------- precomputed ground veins
    def build_veins(self):
        U = self.U; self.veins = []
        for i in range(16):
            yaw = (i + H(i, 1) * .7) / 16 * 6.2832
            pts = self.vein_walk(self.epi, yaw, 14, 1.3 * U / 13, i * 10 + 3)
            self.veins.append((pts, 1.0, 0.0))
            for b in range(2):
                at = 3 + int(H(i * 3 + b, 2) * 7)
                by = yaw + (.4 + .9 * H(i * 3 + b, 4)) * (-1 if H(i * 3 + b, 5) < .5 else 1)
                self.veins.append((self.vein_walk(pts[at], by, 8, .7 * U / 7, i * 10 + 5 + b), .6, at / 13.0 * .85))

    def vein_walk(self, frm, yaw, n, step, seed):
        out = []; pos = frm.copy(); h = yaw
        for i in range(n):
            out.append(pos.copy())
            h += (H(seed * 31 + i, 6) - .5) * .7
            pos = pos + V(math.sin(h), 0, math.cos(h)) * step * (.75 + .5 * H(seed * 31 + i, 7))
        return out

    # -------------------------------------------------------- frame
    def build(self, t, eye):
        fx = Fx(eye)
        tau = t - self.flight
        if tau < 0:
            self.fly(fx, t)
        else:
            self.trail_after(fx, tau)
            self.sky(fx, tau)
            self.rays(fx, tau)
            self.ground(fx, tau)
            self.surge(fx, tau)
            for k in range(3): self.shell(fx, tau, k)
            self.cap(fx, tau)
            self.halo(fx, tau)
            self.filaments(fx, tau)
            self.heat_rings(fx, tau)
            self.pillar(fx, tau)
            self.streamers(fx, tau)
            self.lines(fx, tau)
            self.fireworks(fx, tau)
            self.sparks(fx, tau)
            self.flash(fx, tau)
            self.smoke(fx, tau)
        return fx

    # -------------------------------------------------------- the flame body (R55)
    def morph(self, tau):
        """0 = the giant swaying flame, 1 = the tall thin pillar the fold starts from."""
        return smooth((tau - (FOLD - 2.2)) / 1.6)

    def body_height(self, tau):
        rise = ease_out((tau - .03) / 1.0)
        over = 1 + .08 * math.sin(clamp01((tau - .3) / 1.2) * math.pi)
        return BODY_H * self.U * rise * over

    def body_axis(self, y, tau):
        U = self.U; Hc = max(1e-3, self.body_height(tau))
        s = clamp01(y / Hc)
        calm = 1 - .7 * self.morph(tau)
        lat = calm * (.12 * U * s ** 1.3 * math.sin(2.73 * tau - 6.2832 * y / (1.4 * U))
                      + .035 * U * s * math.sin(5.7 * tau - 6.2832 * y / (.6 * U) + .8))
        dep = calm * .05 * U * s ** 1.3 * math.sin(2.1 * tau - 6.2832 * y / (.8 * U) + 1.3)
        return self.epi + UP * y + self.right * lat + self.fwd * dep

    def body_width(self, y, tau):
        U = self.U; Hc = self.body_height(tau)
        if Hc < .01: return 0.0
        s = clamp01(y / Hc)
        m = self.morph(tau)
        Wb = lerp(.40 * U, .10 * U, m) * (.85 + .15 * ease_out(tau / 1.0))
        prof = 1 - .4 * s
        flare = 1 + (.3 + .8 * (1 - smooth(tau / 1.5))) * math.exp(-y / (.08 * U))
        bulge = 1 + .14 * math.sin(6.2832 * (y / (.55 * U) - .55 * tau)) + .06 * math.sin(6.2832 * (y / (.21 * U) - 1.3 * tau))
        head = 1.0 * math.exp(-((y - Hc * .9) / (.25 * U)) ** 2) * (1 - smooth((tau - .5) / .9))
        return Wb * (prof * flare * bulge + head)

    def edge_point(self, y, tau, rdir, k=.85):
        """A point on the flame's (or, later, the pillar's) surface at height y, facing rdir."""
        m = self.morph(tau)
        a = self.body_axis(y, tau) + rdir * (self.body_width(y, tau) * k)
        b = self.axis_point(y, tau) + rdir * (self.half_width(y, tau) * .6)
        return a + (b - a) * m

    # -------------------------------------------------------- R56: the arrow in flight (the game draws your own arrow;
    # here only its light trail and, for the preview, a stand-in for the arrow)
    def fly(self, fx, t):
        d = self.epi + UP * 1.0 - self.start
        dn = norm(d)
        head = self.start + d * (t / self.flight)
        travelled = float(np.linalg.norm(head - self.start))
        tr = smooth(travelled / 4.0)
        fx.axial(B_LINES, self.start, head, .012, .02, C4(1.8, 1.0, .4, .2 * tr), C4(2.2, 1.8, 1.2, .8 * tr))
        if PREVIEW_ARROW:
            fx.axial(B_PILLAR, head - dn * .9, head, .06, .02, C4(1.6, .6, .12, .9), C4(2.2, 1.8, .9, .95), 0, .5)

    # -------------------------------------------------------- R56: the column - three nested 3D shells
    SHELLS = [
        # k = radius scale, h = height scale, spin rad/s, rep = texture repeats round, lam = texture length (U),
        # spd = texture flow up (per s), edge/centre colours, amax = densest alpha, p = falloff to the silhouette
        dict(k=1.20, h=1.00, spin=.10, rep=3, lam=.9, spd=.55, edge=C4(1.1, .18, .05), centre=C4(1.8, .72, .18), amax=.55, p=.55, floor=.22, back=B_SH2B, front=B_SH2F),
        dict(k=.82, h=.92, spin=-.14, rep=3, lam=.7, spd=.85, edge=C4(1.7, .66, .15), centre=C4(2.3, 1.65, .7), amax=.55, p=.7, floor=.12, back=B_SH1B, front=B_SH1F),
        dict(k=.46, h=.80, spin=.20, rep=2, lam=.55, spd=1.15, edge=C4(2.3, 1.6, .65), centre=C4(2.8, 2.6, 2.2), amax=.75, p=.8, floor=.12, back=B_SH0B, front=B_SH0F),
    ]
    WAVES = [(.10, 2, 1.1, 2.2), (.07, 3, .55, 3.4), (.05, 5, .35, 4.6), (.03, 8, .20, 6.0)]   # amp, m, wavelength (U), omega

    def turbulence(self, th, y, tau, sidx):
        """Helical bulges that roll round and up the column (th, y arrays of the same shape)."""
        U = self.U; d = 0
        for w, (a, m, lam, om) in enumerate(self.WAVES):
            d = d + a * np.sin(m * th + 6.2832 * y / (lam * U) - om * tau + 6.2832 * H(sidx * 10 + w, 400))
        return d

    def shell(self, fx, tau, sidx):
        U = self.U; sp = self.SHELLS[2 - sidx] if False else self.SHELLS[sidx]
        m = self.morph(tau); vis = 1 - smooth((m - .4) / .6)
        if vis <= .005: return
        Hc = self.body_height(tau) * sp['h']
        if Hc < .05: return
        N, M = 34, 30
        q = np.linspace(0, 1, N); ys = Hc * q ** 1.1
        axis = np.array([self.body_axis(y, tau) for y in ys])
        W = np.array([self.body_width(y, tau) for y in ys]) * sp['k']
        th = 6.2832 * np.arange(M + 1) / M + sp['spin'] * tau
        radial = np.cos(th)[:, None] * self.right[None, :] + np.sin(th)[:, None] * self.fwd[None, :]
        TH, Y = np.meshgrid(th, ys)
        d = self.turbulence(TH, Y, tau, sidx)
        r = W[:, None] * (1 + (.6 + .8 * q)[:, None] * d)
        P = axis[:, None, :] + radial[None, :, :] * r[..., None]
        toE = fx.eye[None, None, :] - P
        toE /= np.linalg.norm(toE, axis=-1, keepdims=True)
        side = (radial[None, :, :] * toE).sum(-1)
        w = np.abs(side) ** sp['p']
        fade = np.array([smooth(x / .06) * (1 - smooth((x - .62) / .38)) for x in q])[:, None]
        col = sp['edge'][None, None, :3] + (sp['centre'][:3] - sp['edge'][:3])[None, None, :] * w[..., None]
        cool = np.array([1.0, .62, .42])[None, None, :] ** (q[:, None, None] ** 1.4)   # hotter low, redder high
        col = col * cool
        alpha = sp['amax'] * (sp['floor'] + (1 - sp['floor']) * w) * fade * vis
        cols = np.concatenate([col, alpha[..., None]], -1).reshape(-1, 4)
        U_ = np.repeat((np.arange(M + 1) / M * sp['rep'])[None, :], N, 0)
        V_ = np.repeat((ys / (sp['lam'] * U) - tau * sp['spd'])[:, None], M + 1, 1)
        uvs = np.stack([U_, V_], -1).reshape(-1, 2)
        verts = P.reshape(-1, 3)
        back = []; front = []
        for j in range(N - 1):
            for i in range(M):
                a0 = j * (M + 1) + i; a1 = a0 + 1; b0 = a0 + M + 1; b1 = b0 + 1
                quad = [a0, a1, b1, a0, b1, b0]
                (front if side[j, i] + side[j, i + 1] + side[j + 1, i] + side[j + 1, i + 1] > 0 else back).extend(quad)
        fx.raw(sp['back'], verts, uvs, cols, back)
        fx.raw(sp['front'], verts, uvs, cols, front)

    def torus(self, fx, tau, centre, R, r, col0, alpha, roll, bback, bfront, nmaj=28, nmin=12):
        """A 3D ring of fire (eruption cap, ground surge): fresnel-dense like the shells, rolling outward."""
        U = self.U
        ph = 6.2832 * np.arange(nmaj + 1) / nmaj
        ps = 6.2832 * np.arange(nmin + 1) / nmin
        PH, PS = np.meshgrid(ph, ps, indexing='ij')
        radial = np.cos(PH)[..., None] * self.right + np.sin(PH)[..., None] * self.fwd
        nrm = radial * np.cos(PS)[..., None] + UP * np.sin(PS)[..., None]
        P = centre + radial * R + nrm * r
        toE = fx.eye - P; toE /= np.linalg.norm(toE, axis=-1, keepdims=True)
        side = (nrm * toE).sum(-1)
        w = np.abs(side) ** .7
        edge = np.array([1.2, .28, .06]) * col0[:3] / np.maximum(col0[:3].max(), 1e-3)
        rgb = edge[None, None, :] + (col0[:3] - edge)[None, None, :] * w[..., None]
        col = np.concatenate([rgb, (alpha * (.2 + .8 * w))[..., None]], -1).reshape(-1, 4)
        uvs = np.stack([PS / 6.2832 * 2, PH / 6.2832 * 4 - roll], -1).reshape(-1, 2)
        verts = P.reshape(-1, 3)
        back = []; front = []
        for j in range(nmaj):
            for i in range(nmin):
                a0 = j * (nmin + 1) + i; a1 = a0 + 1; b0 = a0 + nmin + 1; b1 = b0 + 1
                quad = [a0, a1, b1, a0, b1, b0]
                (front if side[j, i] + side[j, i + 1] + side[j + 1, i] + side[j + 1, i + 1] > 0 else back).extend(quad)
        fx.raw(bback, verts, uvs, col, back)
        fx.raw(bfront, verts, uvs, col, front)

    def cap(self, fx, tau):
        """The head of the eruption: a rolling ring of fire at the top of the rising column, curling outward."""
        U = self.U
        if tau < .03 or tau > 1.8: return
        Hc = self.body_height(tau)
        yc = Hc * .9
        r = .16 * U * (1 + .6 * tau)
        R = max(.55 * r, self.body_width(yc, tau) * (.25 + .45 * ease_out(tau / 1.2)))
        a = .6 * smooth(tau / .1) * (1 - smooth((tau - .7) / .9))
        col = C4(2.3, 1.7, .8) * (1 - .3 * smooth(tau / 1.6))
        self.torus(fx, tau, self.body_axis(yc, tau), R, r, col, a, tau * .9, B_SH2B, B_SH2F)

    def surge(self, fx, tau):
        """The ground floods: a rolling ring of fire racing out over the floor from the base."""
        U = self.U
        if tau < .02 or tau > 2.2: return
        R = .7 * U * ease_out((tau - .02) / 1.3)
        r = .035 * U + .03 * U * tau
        a = .8 * smooth(tau / .1) * (1 - smooth((tau - .4) / 1.2))
        col = C4(2.4, 1.5, .6) * (1 - .35 * smooth(tau / 1.8))
        self.torus(fx, tau, self.epi + UP * (r * .55), R, r, col, a, tau * 1.2, B_SH2B, B_SH2F, 40, 10)

    def halo(self, fx, tau):
        """Light scattering round the column: a warm glow hugging its core."""
        vis = 1 - self.morph(tau)
        Hc = self.body_height(tau)
        if vis <= .005 or Hc < .05: return
        for i in range(5):
            y = Hc * (.08 + .16 * i)
            fx.billboard(B_HALO, self.body_axis(y, tau), 3.0 * self.body_width(y, tau), 0, C4(2.2, 1.35, .55, .20 * vis))

    def surface(self, y, th, tau, k):
        """A point on the outer shell's (turbulent) surface, and its outward direction."""
        U = self.U
        Hc = max(1e-3, self.body_height(tau))
        q = min(1.0, y / Hc)
        radial = self.right * math.cos(th) + self.fwd * math.sin(th)
        d = float(self.turbulence(np.array(th), np.array(y), tau, 0))
        r = self.body_width(y, tau) * k * (1 + (.6 + .8 * q) * d)
        return self.body_axis(y, tau) + radial * r, radial

    def split_strip(self, fx, pts, sides, hw, col, vs, bback, bfront):
        """One line drawn twice: the part behind the column into the back batch, the part in front into the front one."""
        cb = []; cf = []
        for c, sd in zip(col, sides):
            k = smooth((sd + .15) / .3)
            a = c.copy(); a[3] *= (1 - k); cb.append(a)
            b = c.copy(); b[3] *= k; cf.append(b)
        fx.strip(bback, pts, hw, cb, vs)
        fx.strip(bfront, pts, hw, cf, vs)

    def filaments(self, fx, tau):
        """Bright threads of flame spiralling up the column's surface."""
        U = self.U
        vis = 1 - self.morph(tau)
        Hc = self.body_height(tau)
        if vis <= .005 or Hc < .05 or tau < .5: return
        for k in range(10):
            h = [H(k, 420 + i) for i in range(6)]
            per = 1.6 + 1.2 * h[0]
            x = (tau / per + h[1]) % 1.0
            head = Hc * .85 * x; tail = max(0.0, head - (.35 + .25 * h[2]) * Hc)
            th0 = 6.2832 * h[3]; twist = 1.4 + .6 * h[4]
            pts = []; sides = []; hw = []; cols = []; vs = []
            n = 26
            for i in range(n):
                u = i / (n - 1)
                y = tail + (head - tail) * u
                th = th0 + twist * y / U + .10 * tau
                p, radial = self.surface(y, th, tau, 1.04)
                pts.append(p)
                sides.append(float(radial @ norm(fx.eye - p)))
                hw.append(.005 * U)
                env = u * u * (1 - smooth((u - .9) / .1)) * smooth(x / .1) * (1 - smooth((x - .85) / .15))
                cols.append(C4(2.4, 2.0, 1.1, .95 * env * vis))
                vs.append(.5)
            self.split_strip(fx, pts, sides, hw, cols, vs, B_FILB, B_FILF)

    def heat_rings(self, fx, tau):
        """Heat pulses: thin rings that climb the column and fade."""
        U = self.U
        vis = 1 - self.morph(tau)
        if vis <= .005 or tau < .6: return
        per = .9
        jmax = int((tau - .6) / per)
        for j in range(max(0, jmax - 3), jmax + 1):
            age = tau - (.6 + j * per)
            if age < 0 or age > 2.4: continue
            a = age / 2.4
            y = .04 * U + .45 * U * age
            pts = []; sides = []; hw = []; cols = []; vs = []
            n = 49
            for i in range(n):
                th = 6.2832 * i / (n - 1)
                p, radial = self.surface(y, th, tau, 1.10)
                pts.append(p); sides.append(float(radial @ norm(fx.eye - p)))
                hw.append(.007 * U)
                cols.append(C4(2.3, 1.6, .65, .85 * (1 - a) ** 1.3 * smooth(age / .15) * vis))
                vs.append(.5)
            self.split_strip(fx, pts, sides, hw, cols, vs, B_FILB, B_FILF)

    def overlay(self, t):
        """Head-locked screen tint (rgba): the impact flash, then a warm exposure lift while the pillar burns."""
        tau = t - self.flight
        if tau < 0: return C4(1, .9, .7, 0)
        flash = .88 * math.exp(-tau / .11)
        lift = .20 * win(tau, .3, 1.2, FOLD, FOLD + 1.6)
        c = C4(1.0, .93, .78, flash)
        if lift > flash:
            c = C4(2.0, 1.45, .8, lift)
        return c

    def light(self, t):
        tau = t - self.flight
        if tau < 0: return 0.0, C4(1, .7, .3)
        i = 10 * math.exp(-tau / .35) + 6 * win(tau, .1, .6, FOLD, FOLD + 1.8) * (.92 + .08 * math.sin(tau * 23))
        return i, C4(1, lerp(.85, .55, smooth(tau / 2)), lerp(.6, .2, smooth(tau / 2)))

    def trail_after(self, fx, tau):
        a = .7 * (1 - smooth(tau / .45))
        if a <= .01: return
        k = .6
        fx.axial(B_LINES, self.start, self.epi + UP * 1.0, .03 * k, .05 * k, C4(1.8, 1.0, .4, .2 * a), C4(2.2, 1.8, 1.2, a))

    # -------------------------------------------------------- big glows behind everything
    def sky(self, fx, tau):
        U = self.U; e = self.epi
        g = win(tau, 0, .5, FOLD + .3, FOLD + 2.3)
        if g <= .005: return
        breathe = 1 + .04 * math.sin(tau * 2.3)
        fx.billboard(B_SKY, e + UP * (.9 * U), 5.2 * U * breathe, 0, C4(1.05, .20, .06, .62 * g))
        fx.billboard(B_SKY, e + UP * (.55 * U), 2.6 * U, 0, C4(1.7, .62, .14, .55 * g))
        fx.billboard(B_SKY, e + UP * (.30 * U), 2.0 * U, 0, C4(2.4, 1.8, 1.0, .7 * g))

    # -------------------------------------------------------- red rays
    RAY_ANG = [8, -12, 22, -28, 172, 192, 158, 205, 58, 122, 40, 140]

    def rays(self, fx, tau):
        U = self.U
        root = self.epi + UP * (.45 * U)
        grow = ease_out((tau - .5) / 1.2)
        if grow <= .01: return
        fade = 1 - smooth((tau - FOLD - 1.3) / .6)
        if fade <= .005: return
        kf = smooth((tau - FOLD) / 1.2)
        for k, a0 in enumerate(self.RAY_ANG):
            h1, h2, h3 = H(k, 11), H(k, 12), H(k, 13)
            ang = math.radians(a0 + 2.5 * math.sin(.35 * tau + k * 1.7))
            target = math.radians(25 if (math.cos(math.radians(a0)) >= 0) == (math.sin(math.radians(a0)) >= 0) else -25)
            if math.cos(math.radians(a0)) < 0: target += math.pi
            ang = lerp(ang, target, kf * .85)
            d = self.right * math.cos(ang) + UP * math.sin(ang)
            L = (2.0 + 1.8 * h1) * U * grow * lerp(1, .55, kf) * (1 - smooth((tau - FOLD - 1.0) / .6))
            w1 = (.20 + .16 * h2) * U * lerp(1, .18, kf)
            pulse = .85 + .15 * math.sin(tau * 1.9 + k * 2.1)
            end = root + d * L
            fx.axial(B_RAY, root, end, .012 * U, w1, C4(1.35, .11, .05, .42 * pulse * fade), C4(1.0, .06, .03, .42 * pulse * fade))
            fx.axial(B_RAY, root, root + d * L * .8, .004 * U, w1 * .22, C4(1.9, .55, .14, .38 * fade), C4(1.6, .3, .08, .38 * fade))

    # -------------------------------------------------------- ground: shock rings, glow, lava veins
    def ground(self, fx, tau):
        U = self.U; e = self.epi + UP * .06
        r1 = 2.8 * U * ease_out(tau / 1.3)
        a1 = .85 * (1 - smooth(tau / 1.3)) ** 1.2
        if a1 > .01: fx.ground(B_RING, e, 2 * r1, C4(2.4, 1.4, .55, a1))
        r2 = 1.7 * U * ease_out(tau / 2.8)
        a2 = .5 * (1 - smooth((tau - .2) / 2.6))
        if a2 > .01: fx.ground(B_RING, e + UP * .02, 2 * r2, C4(.55, .2, .08, a2), 1.0)
        g = win(tau, 0, .25, FOLD, FOLD + 2.2)
        if g > .01: fx.ground(B_GGLOW, e + UP * .03, 2.4 * U, C4(2.2, .75, .16, .8 * g))
        # veins
        grow = ease_out(tau / 2.0)
        heat = 1 - smooth((tau - 1.6) / 4.0)
        alpha = 1 - smooth((tau - 5.5) / 2.5)
        if alpha <= .01: return
        for pts, wk, delay in self.veins:
            gl = clamp01((grow - delay) / max(.05, 1 - delay))
            if gl <= .001: continue
            n = len(pts); fp = gl * (n - 1); whole = min(int(fp), n - 2); fr = fp - whole
            path = [pts[i] for i in range(whole + 1)]
            if fr > .02: path.append(pts[whole] + (pts[whole + 1] - pts[whole]) * fr)
            if len(path) < 2: continue
            m = len(path)
            path = [p + UP * .09 for p in path]
            for core in (False, True):
                hw = []; cols = []; vs = []
                for i in range(m):
                    u = i / (m - 1)
                    w = wk * U * (.030 - .018 * u) * (.85 + .15 * math.sin(tau * 9 + i * 1.7))
                    hw.append(w * (.32 if core else 1.0))
                    if core:
                        c = C4(lerp(1.2, 2.4, heat), lerp(.25, 1.7, heat), lerp(.08, .6, heat), .95 * alpha)
                    else:
                        c = C4(lerp(.8, 1.7, heat), lerp(.08, .42, heat), .05, .7 * alpha * (1 - .4 * u))
                    cols.append(c); vs.append(u)
                fx.strip(B_VEIN, path, hw, cols, vs, UP)

    def heat_tint(self, a):
        keys = [(0, C4(1.7, 1.65, 1.45)), (.22, C4(1.55, 1.3, .85)), (.42, C4(1.35, .85, .35)), (.62, C4(1.1, .4, .14)), (.84, C4(.6, .12, .06)), (1, C4(.22, .04, .03))]
        for i in range(len(keys) - 1):
            if a <= keys[i + 1][0]:
                t = (a - keys[i][0]) / (keys[i + 1][0] - keys[i][0])
                return keys[i][1] + (keys[i + 1][1] - keys[i][1]) * t
        return keys[-1][1].copy()

    # -------------------------------------------------------- the pillar
    def tube(self, fx, pts, radii, centre, edge, alpha, amax, p, floor, rep, vs, bback, bfront, M=20):
        """R57: the same 3D layered look as the column's shells, round any path (pts) - no new shape: radius = the
        old half width. centre/edge rgb and alpha are per ring."""
        n = len(pts)
        verts = []; uvs = []; cols = []; sides = []
        for j in range(n):
            T = norm(pts[min(n - 1, j + 1)] - pts[max(0, j - 1)])
            a_ = self.right - T * float(T @ self.right)
            if a_ @ a_ < 1e-6: a_ = self.fwd - T * float(T @ self.fwd)
            a_ = norm(a_); b_ = np.cross(T, a_)
            for i in range(M + 1):
                th = 6.2832 * i / M
                radial = a_ * math.cos(th) + b_ * math.sin(th)
                P = pts[j] + radial * radii[j]
                toE = norm(fx.eye - P)
                sd = float(radial @ toE)
                w = abs(sd) ** p
                c = edge[j] + (centre[j] - edge[j]) * w
                verts.append(P); uvs.append((i / M * rep, vs[j])); sides.append(sd)
                cols.append(C4(c[0], c[1], c[2], amax * (floor + (1 - floor) * w) * alpha[j]))
        back = []; front = []
        for j in range(n - 1):
            for i in range(M):
                a0 = j * (M + 1) + i; a1 = a0 + 1; b0 = a0 + M + 1; b1 = b0 + 1
                (front if sides[a0] + sides[a1] + sides[b0] + sides[b1] > 0 else back).extend([a0, a1, b1, a0, b1, b0])
        fx.raw(bback, np.array(verts), np.array(uvs), cols, back)
        fx.raw(bfront, np.array(verts), np.array(uvs), cols, front)

    def pillar(self, fx, tau):
        U = self.U
        top = self.pillar_top(tau)
        if top < .05: return
        vis = (1 - smooth((tau - FOLD - 1.0) / .8)) * self.morph(tau)
        n = 48
        ys = [top * (i / (n - 1)) ** 1.15 for i in range(n)]
        pts = [self.axis_point(y, tau) for y in ys]
        hw = [self.half_width(y, tau) for y in ys]
        if vis > .005:
            us = [y / max(1e-3, top) for y in ys]
            fade = [1 - smooth((u - .78) / .22) for u in us]
            # outer layer (was the wide strip): red-orange edge, orange centre
            self.tube(fx, pts, hw,
                      [V(lerp(1.6, 1.2, u), lerp(.64, .26, u), lerp(.12, .05, u)) * 1.15 for u in us],
                      [V(1.1, .18, .05) for u in us],
                      [f * vis for f in fade], .85, .55, .22, 2, [y / (1.7 * U) - tau * .55 for y in ys], B_SH2B, B_SH2F)
            # middle layer (was the narrow strip)
            self.tube(fx, pts, [h * .62 for h in hw],
                      [V(2.0, lerp(1.6, 1.0, u), lerp(.65, .25, u)) * 1.1 for u in us],
                      [V(1.7, .66, .15) for u in us],
                      [f * vis for f in fade], .8, .7, .12, 2, [y / (1.3 * U) - tau * .95 + .37 for y in ys], B_SH1B, B_SH1F)
            # white-hot core (was the core line)
            self.tube(fx, pts, [h * .26 + .004 * U for h in hw],
                      [V(2.8, 2.6, 2.2) for u in us], [V(2.3, 1.6, .65) for u in us],
                      [(1 - smooth((u - .82) / .18)) * vis for u in us], 1.0, .8, .25, 1, [y / (1.0 * U) - tau * 1.15 for y in ys], B_SH0B, B_SH0F, 12)
        # legs: the column's root splits into three streams down to the ground
        legs = win(tau, .25, .8, FOLD, FOLD + .9) * self.morph(tau)
        if legs > .01:
            join = self.axis_point(.26 * U, tau)
            for k in range(3):
                az = math.atan2(self.right[2], self.right[0]) + (k * 2.094 + .35)
                foot = self.epi + V(math.cos(az), 0, math.sin(az)) * (.20 * U) + UP * .05
                ctrl = foot * .35 + join * .65 - UP * (.10 * U)
                m = 14; lp = []; lw = []; lv = []
                for i in range(m):
                    s_ = i / (m - 1)
                    lp.append(foot * (1 - s_) ** 2 + ctrl * 2 * s_ * (1 - s_) + join * s_ * s_)
                    lw.append(.045 * U * (1.3 - .5 * s_) * (.85 + .15 * math.sin(tau * 7 + k + s_ * 5)))
                    lv.append(s_ * 1.2 - tau * 1.3 + k * .3)
                self.tube(fx, lp, lw, [V(1.7, lerp(.7, 1.1, i / (m - 1)), .2) * 1.15 for i in range(m)],
                          [V(1.1, .18, .05)] * m, [legs] * m, .85, .6, .2, 2, lv, B_SH1B, B_SH1F, 12)
        # after the fold the column is left as a thin wavering red thread
        rem = win(tau, FOLD + .8, FOLD + 1.2, FOLD + 2.4, FOLD + 3.4)
        if rem > .01:
            rp = []; rw = []; rc = []; rv = []
            for i in range(32):
                s = i / 31; y = s * 1.1 * U
                p = self.epi + UP * y + self.right * (.035 * U * math.sin(s * 9 - tau * 4) * s)
                rp.append(p); rw.append(.005 * U); rc.append(C4(1.3, .1, .06, .85 * rem * (1 - s * .5))); rv.append(s)
            fx.strip(B_CORE, rp, rw, rc, rv)

    # -------------------------------------------------------- red streamers peeling off the pillar
    def streamers(self, fx, tau):
        U = self.U
        on = 1 - smooth((tau - FOLD - .9) / .5)
        if tau < .6 or on <= .01: return
        top = self.pillar_top(tau)
        for k in range(10):
            per = 2.8 + 1.6 * H(k, 41)
            x = tau - .6 + H(k, 42) * per
            g = int(x // per); a = (x - g * per) / per
            if x < 0: continue
            hk = k * 37 + g * 101
            side = -1 if H(hk, 43) < .5 else 1
            az = math.atan2(self.right[2] * side, self.right[0] * side) + (H(hk, 44) - .5) * 1.6
            rdir = V(math.cos(az), 0, math.sin(az))
            tdir = np.cross(UP, rdir)
            y0 = (.12 + .80 * H(hk, 45)) * min(lerp(self.body_height(tau), top, self.morph(tau)), 1.5 * U)
            L = (1.2 + 1.0 * H(hk, 46)) * U
            curl = (H(hk, 47) - .5) * 2
            W = .08 * U * (.75 + .5 * H(hk, 48))
            root = self.edge_point(y0, tau, rdir, .95)
            s1 = ease_out(a / .35); s0 = smooth((a - .55) / .45) * .95
            env = (1 - smooth((a - .75) / .25)) * on
            # in the fold the streamers are drawn back into the column
            pull = smooth((tau - FOLD) / .9)
            s1 = s1 * (1 - pull)
            env *= smooth((s1 - s0) / .2)
            if s1 - s0 < .03 or env <= .01: continue
            m = 18; pts = []; hw = []; cols = []; vs = []
            for i in range(m):
                s = s0 + (s1 - s0) * i / (m - 1)
                flut = .045 * U * s ** 1.2 * math.sin(7 * s - 6 * tau + k)
                p = root + rdir * (L * .7 * s ** .8) + UP * (L * (.05 * s + .8 * s ** 1.5)) + tdir * (L * (.35 * curl * s * s + .12 * math.sin(3.5 * s + k) * s) + flut)
                pts.append(p)
                hw.append(W * (1 - s) ** .65 * (.7 + .3 * math.sin(s * 11 - tau * 5 + k)))
                c = C4(lerp(1.9, 1.2, smooth(s / .4)), lerp(.6, .1, smooth(s / .4)), lerp(.12, .04, s), .9 * env * (1 - smooth((s - .7) / .3)))
                if s > .6: c[:3] = c[:3] * lerp(1, .55, (s - .6) / .4)
                cols.append(c); vs.append(s * 2.2 - tau * .8)
            # a twisting band: its face turns along its length, so it reads as a 3D ribbon from any side
            n_ = len(pts); verts = []; uvs = []; cl = []; tris = []
            for i in range(n_):
                tan = norm(pts[min(n_ - 1, i + 1)] - pts[max(0, i - 1)])
                a_ = np.cross(tan, UP)
                a_ = norm(a_) if a_ @ a_ > 1e-6 else self.right
                b_ = np.cross(tan, a_)
                ph = H(hk, 49) * 6.2832 + 2.6 * (s0 + (s1 - s0) * i / (n_ - 1)) + tau * 1.4
                sd = (a_ * math.cos(ph) + b_ * math.sin(ph)) * hw[i]
                verts += [pts[i] - sd, pts[i] + sd]; uvs += [(0, vs[i]), (1, vs[i])]; cl += [cols[i], cols[i]]
            for i in range(n_ - 1):
                a0 = i * 2; tris += [a0, a0 + 1, a0 + 3, a0, a0 + 3, a0 + 2]
            fx.raw(B_STREAM, np.array(verts), np.array(uvs), cl, tris)

    # -------------------------------------------------------- long thin lines across the sky
    def lines(self, fx, tau):
        U = self.U
        cf = self.fold_centre()
        kf = smooth((tau - FOLD - .1) / 1.3)
        kl = smooth((tau - FOLD - 1.15) / .7)
        gone = 1 - smooth((tau - FOLD - 1.75) / .35)
        fwdv = -self.fwd
        for k in range(14 if gone > .005 else 0):
            h = [H(k, 50 + i) for i in range(10)]
            start = .9 + .09 * k
            dp = ease_out((tau - start) / .7)
            if dp <= .01: continue
            # a long gentle arc lying across the view, passing through X along direction phi
            X = self.epi + UP * ((.3 + 1.1 * h[0]) * U) + self.right * ((h[1] - .5) * 1.4 * U)
            X = X + (X - (self.epi + UP * (.6 * U))) * (.035 * tau)
            phi = math.radians((h[2] - .5) * 130)
            beta = math.radians((h[3] - .5) * 30)
            e1 = norm(self.right * math.cos(beta) + fwdv * math.sin(beta))
            e2 = UP
            dirv = e1 * math.cos(phi) + e2 * math.sin(phi)
            perp = e2 * math.cos(phi) - e1 * math.sin(phi)
            if h[4] < .5: perp = -perp
            R0 = (1.2 + 2.0 * h[5]) * U
            arc = (1.3 + 1.6 * h[6]) * U
            sw0 = arc / R0
            c0 = X + perp * R0
            # angle of X seen from c0 in the (dirv, -perp) frame
            ex, ey = dirv, -perp
            centre = c0 + (cf - c0) * kf
            R = lerp(R0, (.16 + .1 * h[5]) * U, kf) * (1 - .88 * kl)
            sw = lerp(sw0, 5.6, smooth((kf - .35) / .65))
            spin = (1 if h[7] < .5 else -1) * (.04 + .9 * kf) * tau * kf
            yellow = h[8] < .78
            m = 44; pts = []; hw = []; cols = []; vs = []
            for i in range(m):
                s = i / (m - 1) * dp
                ang = (s - .5) * sw + spin
                # angle 0 = the point X (at -perp from the centre)
                pts.append(centre + (ey * math.cos(ang) + ex * math.sin(ang)) * R)
                env = math.sin(math.pi * min(1, i / (m - 1))) ** .5
                hw.append((.006 if yellow else .0035) * U * (1 + .5 * h[9]) * (.4 + .6 * env))
                glint = .75 + .25 * math.sin(s * 9 - tau * 3 + k)
                base = C4(2.1, 1.55, .45) if yellow else C4(2.2, 2.05, 1.85)
                c = base * glint; c[3] = .9 * env * gone
                cols.append(c); vs.append(.5)
            fx.strip(B_LINES, pts, hw, cols, vs)
        # the last instant: a few straight lines cross at the centre and fold into the point
        tx = tau - (FOLD + 1.65)
        if 0 <= tx <= .75:
            reach = ease_out(tx / .1) * (1 - smooth((tx - .12) / .5))
            for j, deg in enumerate([-9, -4, 0, 5, 11]):
                a = math.radians(deg + 4)
                d = self.right * math.cos(a) + UP * math.sin(a)
                l = (1.0 + .5 * H(j, 60)) * U * reach
                off = (H(j, 61) - .5) * .06 * U
                o = cf + UP * off
                fx.axial(B_LINES, o - d * l, o + d * l, .0035 * U, .0035 * U, C4(2.0, 1.7, .5, .9), C4(2.0, 1.7, .5, .9))
            pt = smooth((tx - .4) / .12) * (1 - smooth((tx - .55) / .2))
            if pt > .01:
                fx.billboard(B_FLASH, cf, .35 * U, 0, C4(2.4, 2.0, 1.3, .9 * pt))
                fx.billboard(B_FLARE, cf, 1.2 * U, 0, C4(2.4, 2.0, 1.3, .8 * pt))

    # -------------------------------------------------------- arcs thrown out of the fireball
    def fireworks(self, fx, tau):
        U = self.U
        if tau > 3.4: return
        src = self.epi + UP * (.06 * U)
        for k in range(28):
            d = .12 * H(k, 71); T = 1.0 + .7 * H(k, 72)
            x = (tau - d) / T
            if x <= 0: continue
            fade = 1 - smooth((x - .75) / .45)
            if fade <= .01: continue
            az = 6.2832 * (k + .6 * H(k, 73)) / 28
            R = (.55 + .8 * H(k, 74)) * U; Hh = (.3 + .7 * H(k, 75)) * U
            dh = V(math.sin(az), 0, math.cos(az))
            sh = ease_out(x); st = max(0, sh - .3)
            m = 16; pts = []; hw = []; cols = []; vs = []
            for i in range(m):
                s = st + (sh - st) * i / (m - 1)
                pts.append(src + dh * (R * s) + UP * (Hh * 4 * s * (1 - s) * (1 - .15 * s)))
                u = i / (m - 1)
                hw.append(.006 * U * (.3 + .7 * u))
                cols.append(C4(lerp(1.5, 2.4, u), lerp(.4, 2.0, u), lerp(.08, 1.0, u), u * u * fade))
                vs.append(.5)
            fx.strip(B_LINES, pts, hw, cols, vs)
            fx.billboard(B_FLASH, pts[-1], .05 * U, 0, C4(2.4, 2.0, 1.2, .9 * fade))

    # -------------------------------------------------------- sparks
    def sparks(self, fx, tau):
        U = self.U
        # burst
        for k in range(110):
            life = .9 + 1.1 * H(k, 81)
            a = tau / life
            if a >= 1: continue
            az = 6.2832 * H(k, 82); el = math.radians(5 + 80 * H(k, 83))
            d = V(math.cos(el) * math.sin(az), math.sin(el), math.cos(el) * math.cos(az))
            sp = (.6 + 1.2 * H(k, 84)) * U; lam = 1.6
            travel = (sp / lam) * (1 - math.exp(-lam * tau))
            p = self.epi + UP * (.08 * U) + d * travel - UP * (.18 * U * tau * tau)
            vel = d * sp * math.exp(-lam * tau) - UP * (.36 * U * tau)
            self.spark(fx, p, vel, a, U)
        # rising embers round the pillar
        t0, t1, per = .4, FOLD + 1.0, .022
        jmax = int((min(tau, t1) - t0) / per)
        for j in range(max(0, jmax - 130), jmax + 1):
            born = t0 + j * per
            life = 1.3 + 1.3 * H(j, 91)
            age = tau - born
            a = age / life
            if a < 0 or a >= 1: continue
            y0 = 1.3 * U * H(j, 92) ** 1.4
            az = 6.2832 * H(j, 93)
            out = V(math.cos(az), 0, math.sin(az))
            p0 = self.edge_point(y0, born, out, .5 + .7 * H(j, 94))
            vel = UP * ((.18 + .25 * H(j, 95)) * U) + out * (.08 * U)
            swirl = np.cross(UP, out) * (.05 * U * math.sin(age * 3 + j))
            p = p0 + vel * age + swirl
            self.spark(fx, p, vel + swirl * 2, a, U)

    def spark(self, fx, p, vel, a, U):
        sp = math.sqrt(float(vel @ vel))
        if sp < 1e-3: return
        d = vel / sp
        L = .012 * U + sp * .035
        col = self.heat_tint(.1 + .8 * a); col[:3] *= 1.4; col[3] = 1 - smooth((a - .6) / .4)
        fx.axial(B_SPARK, p - d * L, p, .0035 * U, .0035 * U, col, col)

    # -------------------------------------------------------- impact flash
    def flash(self, fx, tau):
        U = self.U
        p = self.epi + UP * (.15 * U)
        a = 1 - smooth((tau - .05) / .85)
        if a > .01:
            fx.billboard(B_FLASH, p, 2.4 * U * ease_out(tau / .2), 0, C4(3.0, 2.6, 2.0, .9 * a))
        f = 1 - smooth(tau / .7)
        if f > .01:
            fx.billboard(B_FLARE, p, 4.5 * U * (.6 + .4 * ease_out(tau / .15)), 0, C4(2.6, 2.3, 1.8, .95 * f))

    # -------------------------------------------------------- smoke
    def smoke(self, fx, tau):
        U = self.U
        s0 = FOLD + 1.5
        if tau < s0: return
        items = []
        for k in range(18):
            born = s0 + .9 * H(k, 101)
            age = tau - born
            if age < 0: continue
            life = 2.2 + 1.2 * H(k, 102)
            a = age / life
            if a >= 1: continue
            y = (.05 + .9 * H(k, 103)) * U
            p = self.epi + UP * (y + .12 * U * age) + self.right * ((H(k, 104) - .5) * .4 * U + .05 * U * age)
            size = (.25 + .25 * H(k, 105)) * U * (1 + .35 * age)
            col = C4(.22, .17, .15, .5 * smooth(a / .2) * (1 - smooth((a - .4) / .6)))
            items.append((float(np.linalg.norm(p - fx.eye)), p, size, 6.28 * H(k, 106) + .2 * age, col))
        items.sort(key=lambda x: -x[0])
        for _, p, size, rot, col in items:
            fx.billboard(B_SMOKE, p, size, rot, col)


# ---------------------------------------------------------------- preview harness
TEXDIR = os.path.join(os.path.dirname(__file__), "fx")
TEX_WRAP = {"flame": (0, 1), "ribbon": (0, 1), "body": (0, 1), "flow": (1, 1), "wisp": (0, 1)}


def load_textures():
    names = sorted(set(BATCH_TEX)); out = {}
    for n in names:
        a = np.array(Image.open(os.path.join(TEXDIR, "fuga_%s.png" % n)).convert("RGBA")).astype(np.float32) / 255.0
        a = a[::-1].copy()  # uv v=0 at the bottom, like Unity
        out[n] = a
    return names, out


class Camera:
    def __init__(self, pos, yaw, pitch, vfov, W, Hh):
        self.pos = pos; self.W = W; self.H = Hh
        cy, sy, cp, sp = math.cos(yaw), math.sin(yaw), math.cos(pitch), math.sin(pitch)
        self.f = V(sy * cp, sp, cy * cp); self.r = norm(np.cross(UP, self.f)); self.u = np.cross(self.f, self.r)
        self.ty = math.tan(math.radians(vfov) / 2); self.tx = self.ty * W / Hh

    def to_view(self, P):
        d = P - self.pos
        return np.stack([d @ self.r, d @ self.u, d @ self.f], -1)


def clip_project(cam, tris_view, attrs):
    """tris_view (N,3,3) view-space, attrs (N,3,k). Near-clips at z=.05 and projects. Returns list of (3,4+k)."""
    near = .05; out = []
    zs = tris_view[:, :, 2]
    allin = (zs > near).all(1)
    def proj(v, a):
        x = (v[..., 0] / v[..., 2] / cam.tx * .5 + .5) * cam.W
        y = (.5 - v[..., 1] / v[..., 2] / cam.ty * .5) * cam.H
        return np.concatenate([x[..., None], y[..., None], v[..., 2:3], (1 / v[..., 2])[..., None], a], -1)
    if allin.any():
        out.append(proj(tris_view[allin], attrs[allin]))
    for i in np.where(~allin & (zs > near).any(1))[0]:
        poly = [(tris_view[i, j], attrs[i, j]) for j in range(3)]
        res = []
        for j in range(3):
            (p, a), (q, b) = poly[j], poly[(j + 1) % 3]
            pin, qin = p[2] > near, q[2] > near
            if pin: res.append((p, a))
            if pin != qin:
                t = (near - p[2]) / (q[2] - p[2]); res.append((p + (q - p) * t, a + (b - a) * t))
        for j in range(1, len(res) - 1):
            v = np.stack([res[0][0], res[j][0], res[j + 1][0]])[None]
            a = np.stack([res[0][1], res[j][1], res[j + 1][1]])[None]
            out.append(proj(v, a))
    return np.concatenate(out, 0) if out else np.zeros((0, 3, 4 + attrs.shape[2]))


def world_scene(fuga):
    """Ground grid + ruined blocks round the arena, lit by the blast light."""
    tris = []; cols = []
    U = fuga.U
    def box(c, s, col):
        x, y, z = c; sx, sy, sz = s
        P = [V(x + dx * sx, y + dy * sy, z + dz * sz) for dx in (-.5, .5) for dy in (0, 1) for dz in (-.5, .5)]
        F = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        for f in F:
            q = [P[i] for i in f]
            tris.append([q[0], q[1], q[2]]); tris.append([q[0], q[2], q[3]]); cols.extend([col, col])
    G = 40
    for i in range(-G, G):
        for j in range(-G // 2, G * 2):
            a = V(i * 6, 0, j * 6); b = a + V(6, 0, 0); c = a + V(6, 0, 6); d = a + V(0, 0, 6)
            sh = .16 + .02 * ((i + j) % 2)
            tris.append([a, b, c]); tris.append([a, c, d]); cols.extend([V(sh, sh * .82, sh * .7)] * 2)
    rng = np.random.default_rng(3)
    for k in range(70):
        ang = rng.uniform(0, 6.28); r = rng.uniform(25, 160)
        c = V(math.sin(ang) * r, 0, math.cos(ang) * r)
        if abs(c[0]) < 8 and 0 < c[2] < 1.5 * U: continue
        hgt = rng.uniform(4, 26); w = rng.uniform(4, 12)
        box(c, (w, hgt, rng.uniform(4, 12)), V(.20, .18, .17))
    return np.array(tris), np.array(cols)


def shade_world(fuga, t, tris, cols):
    li, lc = fuga.light(t)
    lp = fuga.epi + UP * (.25 * fuga.U)
    cen = tris.mean(1)
    nrm = np.cross(tris[:, 1] - tris[:, 0], tris[:, 2] - tris[:, 0])
    nrm /= np.linalg.norm(nrm, axis=1, keepdims=True) + 1e-9
    L = lp - cen; dist = np.linalg.norm(L, axis=1, keepdims=True); L /= dist + 1e-9
    ndl = np.abs((nrm * L).sum(1, keepdims=True))
    att = 1 / (1 + (dist / (1.4 * fuga.U)) ** 2)
    lit = cols * (.5 + li * .10 * ndl * att * lc[None, :3] * 1.6)
    return np.clip(lit, 0, 1)


def render(fuga, t, cam, path, names, texs, world):
    W, Hh = cam.W, cam.H
    # sky
    ys = np.linspace(0, 1, Hh)[:, None]
    sky = np.zeros((Hh, W, 3), np.float32)
    top = np.array([.05, .05, .09]); hor = np.array([.20, .13, .14])
    sky[:] = (top * (1 - ys) + hor * ys)[:, None, :][..., :3] if False else (top[None, :] * (1 - ys) + hor[None, :] * ys)[:, None, :]
    fx = fuga.build(t, cam.pos)
    # world
    wt, wc = world
    lit = shade_world(fuga, t, wt, wc)
    wv = cam.to_view(wt.reshape(-1, 3)).reshape(-1, 3, 3)
    wattr = np.repeat(lit[:, None, :], 3, 1)
    wp = clip_project(cam, wv, wattr)
    # fx triangles in batch order
    tex_index = {n: i for i, n in enumerate(names)}
    fxt = []; fxid = []
    for b in ORDER:
        if not fx.t[b]: continue
        v = np.array(fx.v[b]); uv = np.array(fx.uv[b], dtype=np.float64); c = np.array(fx.c[b])
        idx = np.array(fx.t[b]).reshape(-1, 3)
        tv = cam.to_view(v[idx].reshape(-1, 3)).reshape(-1, 3, 3)
        attr = np.concatenate([uv[idx], c[idx]], -1)
        pr = clip_project(cam, tv, attr)
        fxt.append(pr); fxid += [tex_index[BATCH_TEX[b]]] * len(pr)
    fxt = np.concatenate(fxt, 0) if fxt else np.zeros((0, 3, 10))
    # overlay as a final pair of screen triangles
    ov = fuga.overlay(t)
    with open("/tmp/frame.bin", "wb") as f:
        f.write(struct.pack("ii", W, Hh)); f.write(sky.astype(np.float32).tobytes())
        f.write(struct.pack("i", len(names)))
        for n in names:
            a = texs[n]; wu, wv_ = TEX_WRAP.get(n, (0, 0))
            f.write(struct.pack("iiii", a.shape[1], a.shape[0], wu, wv_)); f.write(a.astype(np.float32).tobytes())
        f.write(struct.pack("i", len(wp))); f.write(wp.astype(np.float32).tobytes())
        extra = []
        if ov[3] > .003:
            z = .3; iw = 1 / z
            q = [(0, 0), (W, 0), (W, Hh), (0, Hh)]
            vtx = [[x, y, z, iw, .5, .5, ov[0], ov[1], ov[2], ov[3]] for x, y in q]
            extra = [[vtx[0], vtx[1], vtx[2]], [vtx[0], vtx[2], vtx[3]]]
        f.write(struct.pack("i", len(fxt) + len(extra)))
        for tri, tid in zip(fxt, fxid):
            f.write(struct.pack("i", tid)); f.write(tri.astype(np.float32).tobytes())
        for tri in extra:
            f.write(struct.pack("i", -1)); f.write(np.array(tri, np.float32).tobytes())
    subprocess.run([os.path.join(os.path.dirname(__file__), "raster"), "/tmp/frame.bin", "/tmp/frame.out"], check=True)
    img = np.fromfile("/tmp/frame.out", np.float32).reshape(Hh, W, 3)
    Image.fromarray((np.clip(img, 0, 1) ** (1 / 1.0) * 255).astype(np.uint8)).save(path)
    return sum(len(x) for x in fx.v)


if __name__ == "__main__":
    U = 40.0
    names, texs = load_textures()
    eye = V(0, 1.7, 0)
    fuga = Fuga(V(.25, 1.45, .5), V(0, 0, U), eye)
    world = world_scene(fuga)
    times = [float(x) for x in sys.argv[1].split(",")] if len(sys.argv) > 1 else [.2, .5, .8, 1.4, 2.5, 4.0, 6.0, 8.2, 9.0, 9.5, 10.2]
    pitch = float(sys.argv[2]) if len(sys.argv) > 2 else 22
    W, Hh = (int(sys.argv[3]), int(sys.argv[4])) if len(sys.argv) > 4 else (640, 480)
    cam = Camera(eye, 0.0, math.radians(pitch), 92, W, Hh)
    os.makedirs("out", exist_ok=True)
    for t in times:
        nv = render(fuga, t, cam, "out/f_%05.2f.png" % t, names, texs, world)
        print("t=%.2f verts=%d" % (t, nv))


# ---------------------------------------------------------------- the held arrow (domain Furnace)
def arrow_held(fx, front, nock, aim, now, charge, draw, tips=None):
    """front = the hand holding the head, nock = the drawing hand. Clean lance, flowing mantle, hot head."""
    grow = (.65 + .35 * clamp01(charge / 1.2)) * (.8 + .2 * clamp01(draw / .5))
    aim = norm(aim)
    up = UP - aim * float(UP @ aim)
    up = norm(up) if up @ up > 1e-4 else V(0, 0, 1)
    side = np.cross(aim, up)
    shake = (up * math.sin(now * 61) + side * math.sin(now * 73 + 1.7)) * .004 * grow
    tip = front + aim * .07 + shake
    tail = nock + shake
    mid = tail + (tip - tail) * .55
    # aura
    fx.billboard(B_SKY, mid, .95 * grow, 0, C4(1.8, .55, .14, .30))
    fx.billboard(B_SKY, tip, .35 * grow, 0, C4(2.4, 1.6, .7, .45))
    # flame mantle streaming back off the shaft
    for k in range(9):
        h1, h2, h3 = H(k, 131), H(k, 132), H(k, 133)
        u = .25 + .70 * k / 8
        root = tail + (tip - tail) * u
        th = (1 if k % 2 else -1) * (.25 + .55 * h1)
        n = up * math.cos(th) + side * math.sin(th)
        sk = np.cross(aim, n)
        L = (.32 + .40 * h2) * grow * (.55 + .6 * u)
        m = 14; pts = []; hw = []; cols = []; vs = []
        for i in range(m):
            s = i / (m - 1)
            fl = .028 * grow * s * math.sin(9 * s - 13 * now + k * 1.3)
            pts.append(root - aim * (L * s) + n * (L * (.22 * s + .42 * s * s)) + UP * (L * .25 * s * s) + sk * fl)
            hw.append((.030 + .02 * h3) * grow * (1 - s) ** .55 * (.8 + .2 * math.sin(s * 13 - now * 17 + k)))
            c = C4(lerp(2.0, 1.1, smooth(s / .7)), lerp(1.6, .2, smooth(s / .6)), lerp(.7, .05, smooth(s / .5)), .92 * (1 - smooth((s - .55) / .45)))
            cols.append(c); vs.append(s * 1.3 - now * 2.6 + k * .37)
        fx.strip(B_PILLAR, pts, hw, cols, vs)
    # the lance: orange sheath, yellow body, white-hot core, pointed head
    n = 16
    pts = [tail + (tip - tail) * (i / (n - 1)) for i in range(n)]
    for layer, (wk, col, spd) in enumerate([(.05, C4(1.6, .62, .12, .8), 1.8), (.026, C4(2.0, 1.6, .6, .95), 2.6)]):
        hw = []; cols = []; vs = []
        for i in range(n):
            u = i / (n - 1)
            env = (1 - u) ** .45 * smooth(u / .08) + .25 * smooth(u / .08)
            hw.append(wk * grow * env * (.9 + .1 * math.sin(u * 23 - now * 19 + layer)))
            cols.append(col); vs.append(-u * 1.1 + now * spd)
        fx.strip(B_PILLAR, pts, hw, cols, vs)
    hw = [(.010 * grow) * ((1 - i / (n - 1)) ** .3) + .002 for i in range(n)]
    fx.strip(B_CORE, pts, hw, [C4(2.6, 2.45, 2.1, 1.0)] * n, [.5] * n)
    # embers drifting back off the arrow
    per = .025; jn = int(now / per)
    for j in range(jn - 40, jn + 1):
        born = j * per; age = now - born
        life = .55 + .45 * H(j, 141)
        a = age / life
        if a < 0 or a >= 1: continue
        p0 = tail + (tip - tail) * H(j, 142)
        vel = -aim * (.5 + .5 * H(j, 143)) + up * (.25 + .35 * H(j, 144)) + side * (H(j, 145) - .5) * .4
        p = p0 + vel * age * grow
        col = C4(2.2, lerp(1.6, .5, a), lerp(.6, .1, a), 1 - smooth((a - .5) / .5))
        fx.axial(B_SPARK, p - norm(vel) * .025 * grow, p, .0035 * grow, .0035 * grow, col, col)
    # hot head and its glint
    fx.billboard(B_FLASH, tip, .16 * grow, 0, C4(2.6, 2.3, 1.8, .95))
    fx.billboard(B_FLARE, tip, .55 * grow, now * .6, C4(2.4, 2.1, 1.6, .55))
    if tips:
        for p in tips:
            fx.billboard(B_SMOKE, p, .035, 0, C4(0, 0, 0, .9))


def render_held(path, now, names, texs, side_view=False):
    W, Hh = 480, 360
    eye = V(0, 1.7, 0)
    cam = Camera(eye, 0.0, math.radians(-28), 92, W, Hh)
    if side_view:
        eye = V(-1.1, 1.45, .35); cam = Camera(eye, math.radians(90), math.radians(-5), 70, W, Hh)
    front = V(-.04, 1.36, .55); nock = V(.06, 1.30, .13)
    fx = Fx(eye)
    arrow_held(fx, front, nock, front - nock, now, 1.5, .45)
    sky = np.zeros((Hh, W, 3), np.float32) + np.array([.12, .07, .08], np.float32)
    tex_index = {n: i for i, n in enumerate(names)}
    fxt = []; fxid = []
    for b in ORDER:
        if not fx.t[b]: continue
        v = np.array(fx.v[b]); uv = np.array(fx.uv[b], dtype=np.float64); c = np.array(fx.c[b])
        idx = np.array(fx.t[b]).reshape(-1, 3)
        tv = cam.to_view(v[idx].reshape(-1, 3)).reshape(-1, 3, 3)
        pr = clip_project(cam, tv, np.concatenate([uv[idx], c[idx]], -1))
        fxt.append(pr); fxid += [tex_index[BATCH_TEX[b]]] * len(pr)
    fxt = np.concatenate(fxt, 0)
    with open("/tmp/frame.bin", "wb") as f:
        f.write(struct.pack("ii", W, Hh)); f.write(sky.tobytes())
        f.write(struct.pack("i", len(names)))
        for n in names:
            a = texs[n]; wu, wv_ = TEX_WRAP.get(n, (0, 0))
            f.write(struct.pack("iiii", a.shape[1], a.shape[0], wu, wv_)); f.write(a.astype(np.float32).tobytes())
        f.write(struct.pack("i", 0))
        f.write(struct.pack("i", len(fxt)))
        for tri, tid in zip(fxt, fxid):
            f.write(struct.pack("i", tid)); f.write(tri.astype(np.float32).tobytes())
    subprocess.run([os.path.join(os.path.dirname(__file__), "raster"), "/tmp/frame.bin", "/tmp/frame.out"], check=True)
    img = np.fromfile("/tmp/frame.out", np.float32).reshape(Hh, W, 3)
    Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)).save(path)

using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using UnityEngine.VFX;

namespace InfinityNomad
{
    /// <summary>
    /// Every particle in the world that isn't yours (spell effects, sparks, smoke, fire, rain, dust, embers) obeys
    /// Infinity too. A particle that crosses the shell stops there, time slows for it (it fades and spins as slowly as
    /// it moves), and it creeps toward your skin by half its remaining distance each second; walking into it pushes it.
    /// Particles that appear inside the shell, like a fire you're standing in, are moved out of it, so flames part
    /// around you and close back up after you pass. Out of your way again, a particle carries on as it arrived.
    ///
    /// Unity moves particles and works out what they hit in its own step, before this code runs each frame, so a
    /// particle is caught by where it will be next frame, not only where it is now: anything that would cross the shell
    /// before the next step is stopped at the point where it crosses. Without that, a spark faster than
    /// range x frame rate (3.6 m/s for 5 cm at 72 fps) jumps the whole shell between two frames and touches you.
    /// </summary>
    internal static class InfinityParticles
    {
        private const int FrameBudget = 9000;
        private const int MaxTracked = 3000;
        private const float LookAheadFrames = 2.2f;   // how far ahead (in frames) fast particles are caught
        private const float LookAheadReach = 0.9f;    // how far outside the shell a fast particle can be when caught
        private const int PredictPerFrame = 400;      // most look-ahead checks per frame (they cost more than the rest)
        private static int predictBudget;

        private sealed class Track
        {
            public Vector3 pos;          // world position while held
            public Vector3 storedVel;    // world velocity it arrived with
            public Vector3 storedSpin;   // its own rotation speed (degrees per second, per axis)
            public Halving zeno;
            public bool push;            // born inside the shell: eased out instead of held
            public int frame;
        }

        private sealed class Sys
        {
            public ParticleSystem ps;
            public Renderer renderer;
            public bool own;
            public float ownCheckedAt = -10f;
            public readonly Dictionary<uint, Track> tracks = new Dictionary<uint, Track>();
        }

        private static readonly Dictionary<ParticleSystem, Sys> map = new Dictionary<ParticleSystem, Sys>();
        private static readonly List<Sys> systems = new List<Sys>();
        private static ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[2048];
        private static float nextScan;
        private static int cursor;
        private static int tracked;
        private static bool failed;
        private static readonly List<uint> stale = new List<uint>();

        private sealed class Vfx { public VisualEffect fx; public float stored; public bool slowed; public bool own; }
        private static readonly Dictionary<VisualEffect, Vfx> vfx = new Dictionary<VisualEffect, Vfx>();
        private static bool vfxFailed;

        internal static int Tracked { get { return tracked; } }

        internal static void Tick()
        {
            if (failed) return;
            try { Run(); }
            catch (Exception e)
            {
                failed = true;
                Debug.LogWarning("[Infinity] Particle handling switched off after an error: " + e);
            }
        }

        private static void Run()
        {
            bool up = InfinityState.Active && InfinityShell.Ready;
            if (!up)
            {
                if (tracked > 0) ReleaseAll();
                RestoreVfx();
                return;
            }
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 0.5f;
                Scan();
            }
            float range = InfinitySettings.Range;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Bounds body = InfinityShell.BodyBounds;
            Bounds box = body;
            box.Expand((range + 0.12f) * 2f);
            Bounds reach = body;
            reach.Expand((range + LookAheadReach) * 2f);
            int budget = FrameBudget;
            predictBudget = PredictPerFrame;
            int count = systems.Count;
            for (int step = 0; step < count && budget > 0; step++)
            {
                if (cursor >= systems.Count) cursor = 0;
                Sys s = systems[cursor++];
                if (!s.ps) continue;
                if (s.tracks.Count == 0)
                {
                    if (!s.renderer || !s.renderer.enabled) continue;
                    if (!s.renderer.bounds.Intersects(reach)) continue;
                }
                // Whose effect is it? Checked when it comes near you (effects are pooled and reused).
                if (Time.unscaledTime - s.ownCheckedAt > 0.5f)
                {
                    s.ownCheckedAt = Time.unscaledTime;
                    bool own = Owned(s.ps.transform);
                    if (own && s.tracks.Count > 0) { tracked -= s.tracks.Count; s.tracks.Clear(); }
                    s.own = own;
                }
                if (s.own) continue;
                int n = s.ps.particleCount;
                if (n <= 0) { if (s.tracks.Count > 0) { tracked -= s.tracks.Count; s.tracks.Clear(); } continue; }
                budget -= n;
                Process(s, n, box, body, range, dt);
            }
            TickVfx(range);
        }

        private static void Process(Sys s, int n, Bounds box, Bounds body, float range, float dt)
        {
            if (buffer.Length < n) buffer = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(n)];
            n = s.ps.GetParticles(buffer, n);
            ParticleSystem.MainModule main = s.ps.main;
            ParticleSystemSimulationSpace space = main.simulationSpace;
            Transform tf = space == ParticleSystemSimulationSpace.Local ? s.ps.transform :
                space == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null;
            // The system's own clock (it may itself be slowed, as part of something caught in Infinity).
            float simDt = dt * Mathf.Max(main.simulationSpeed, 0f);
            int frame = Time.frameCount;
            bool changed = false;
            for (int i = 0; i < n; i++)
            {
                ParticleSystem.Particle p = buffer[i];
                Vector3 pos = tf ? tf.TransformPoint(p.position) : p.position;
                uint seed = p.randomSeed;
                Track tr;
                bool known = s.tracks.TryGetValue(seed, out tr);
                Vector3 fast = Vector3.zero;   // its speed if it could reach the shell before the next step
                float look = 0f;
                if (!known && !box.Contains(pos))
                {
                    // Not near you yet: only a fast particle could get to you before the next step.
                    fast = tf ? tf.TransformVector(p.totalVelocity) : p.totalVelocity;
                    look = fast.magnitude * simDt * LookAheadFrames;
                    if (look < 0.01f) continue;
                    Vector3 cp = body.ClosestPoint(pos);
                    float lim = range + 0.12f + Mathf.Min(look, LookAheadReach);
                    if ((cp - pos).sqrMagnitude > lim * lim) continue;
                }
                Vector3 check = known && !tr.push ? tr.pos : pos;
                Vector3 nrm, bodyVel;
                float d = InfinityShell.Distance(check, range + (known ? 0.3f : 0.3f + LookAheadReach), out nrm, out bodyVel);
                if (d > range + 0.004f && !known)
                {
                    // Will it cross the shell before Unity's next step? Then stop it where it crosses, now.
                    if (look <= 0f)
                    {
                        fast = tf ? tf.TransformVector(p.totalVelocity) : p.totalVelocity;
                        look = fast.magnitude * simDt * LookAheadFrames;
                    }
                    float speed = fast.magnitude;
                    // (your hitbox can sit a little outside your mesh, hence the small allowance)
                    if (speed < 1e-3f || look < d - range - 0.06f) continue;
                    Vector3 dir = fast / speed;
                    // Only what is actually heading for you (rain falling past you isn't), and only so many a frame.
                    if (-Vector3.Dot(dir, nrm) < 0.15f || predictBudget <= 0) continue;
                    predictBudget--;
                    float enter = InfinityShell.RayEnterWithHitbox(pos, dir, look + 0.02f, range);
                    if (enter < 0f) continue;
                    if (tracked >= MaxTracked)
                    {
                        // Too many held already: never let it through, just stop it short of you.
                        p.position = tf ? tf.InverseTransformPoint(pos + dir * enter) : pos + dir * enter;
                        p.velocity = Vector3.zero;
                        buffer[i] = p; changed = true;
                        continue;
                    }
                    Vector3 own = tf ? tf.TransformVector(p.velocity) : p.velocity;
                    tr = new Track { pos = pos + dir * enter, storedVel = own, storedSpin = p.angularVelocity3D, push = false };
                    tr.zeno = new Halving(range);
                    s.tracks[seed] = tr; tracked++;
                    known = true;
                    d = range;
                    InfinityShell.Distance(tr.pos, range + 0.3f, out nrm, out bodyVel);
                }
                else if (d > range + 0.004f)
                {
                    if (known)
                    {
                        // Out of your way: it carries on as it came.
                        if (!tr.push)
                        {
                            p.position = tf ? tf.InverseTransformPoint(tr.pos) : tr.pos;
                            p.velocity = tf ? tf.InverseTransformVector(tr.storedVel) : tr.storedVel;
                            p.angularVelocity3D = tr.storedSpin;
                            buffer[i] = p; changed = true;
                        }
                        s.tracks.Remove(seed); tracked--;
                    }
                    continue;
                }
                Vector3 vel = tf ? tf.TransformVector(p.velocity) : p.velocity;
                if (!known && tracked >= MaxTracked)
                {
                    // Too many held already: still never let it through, just move it back out.
                    if (d < range) pos += nrm * (range - d);
                    float inward0 = Vector3.Dot(vel, nrm);
                    if (inward0 < 0f) vel -= nrm * inward0;
                    p.position = tf ? tf.InverseTransformPoint(pos) : pos;
                    p.velocity = tf ? tf.InverseTransformVector(vel) : vel;
                    buffer[i] = p; changed = true;
                    continue;
                }
                if (!known)
                {
                    float age = p.startLifetime - p.remainingLifetime;
                    bool born = age < Mathf.Max(simDt, 1e-4f) * 2.5f;
                    tr = new Track { pos = pos, storedVel = vel, storedSpin = p.angularVelocity3D, push = born };
                    if (!born && d < range && vel.sqrMagnitude > 1e-6f)
                    {
                        // It crossed between frames: put it back where it crossed.
                        Vector3 back = vel.normalized;
                        float cos = Mathf.Max(0.2f, -Vector3.Dot(back, nrm));
                        tr.pos = pos - back * ((range - d) / cos);
                        float d2 = InfinityShell.Distance(tr.pos, range + 0.3f, out nrm, out bodyVel);
                        d = Mathf.Clamp(d2, 0f, range);
                    }
                    tr.zeno = new Halving(Mathf.Max(d, 0f));
                    s.tracks[seed] = tr; tracked++;
                }
                tr.frame = frame;
                if (tr.push)
                {
                    if (d < range) pos += nrm * ((range - d) * Mathf.Min(1f, simDt * 14f));
                    float inward = Vector3.Dot(vel, nrm);
                    if (inward < 0f) vel -= nrm * inward;
                    tr.pos = pos;
                    p.position = tf ? tf.InverseTransformPoint(pos) : pos;
                    p.velocity = tf ? tf.InverseTransformVector(vel) : vel;
                }
                else
                {
                    float next = tr.zeno.Step(dt, d);
                    tr.pos -= nrm * (d - next);                          // creeps in, or is pushed out if you walk into it
                    float arrived = Mathf.Max(-Vector3.Dot(tr.storedVel, nrm), 0.3f);
                    float f = Mathf.Clamp(tr.zeno.Speed / arrived, 0.002f, 1f);
                    // Time slows for it as much as it has: it ages, fades and spins at that same rate.
                    p.remainingLifetime += simDt * (1f - f);
                    p.angularVelocity3D = tr.storedSpin * f;
                    p.position = tf ? tf.InverseTransformPoint(tr.pos) : tr.pos;
                    p.velocity = Vector3.zero;
                }
                buffer[i] = p;
                changed = true;
            }
            if (changed) s.ps.SetParticles(buffer, n);
            // Forget particles that died.
            if (s.tracks.Count > 0)
            {
                stale.Clear();
                foreach (KeyValuePair<uint, Track> pair in s.tracks) if (pair.Value.frame != frame) stale.Add(pair.Key);
                for (int i = 0; i < stale.Count; i++) { s.tracks.Remove(stale[i]); tracked--; }
            }
        }

        private static void Scan()
        {
            ParticleSystem[] all = UnityEngine.Object.FindObjectsOfType<ParticleSystem>();
            for (int i = systems.Count - 1; i >= 0; i--)
            {
                Sys s = systems[i];
                if (!s.ps) { tracked -= s.tracks.Count; map.Remove(s.ps); systems.RemoveAt(i); }
            }
            for (int i = 0; i < all.Length; i++)
            {
                ParticleSystem ps = all[i];
                if (!ps) continue;
                Sys s;
                if (!map.TryGetValue(ps, out s))
                {
                    s = new Sys { ps = ps, renderer = ps.GetComponent<Renderer>() };
                    map.Add(ps, s);
                    systems.Add(s);
                }
            }
            if (tracked < 0) tracked = 0;
            if (vfxFailed) return;
            try
            {
                VisualEffect[] effects = UnityEngine.Object.FindObjectsOfType<VisualEffect>();
                for (int i = 0; i < effects.Length; i++)
                {
                    VisualEffect fx = effects[i];
                    if (!fx) continue;
                    Vfx v;
                    if (!vfx.TryGetValue(fx, out v)) { v = new Vfx { fx = fx }; vfx.Add(fx, v); }
                    v.own = Owned(fx.transform);
                }
            }
            catch (Exception) { vfxFailed = true; }
        }

        /// <summary>Your own effects (spells in your hands, your items, things you cast) are never touched.</summary>
        private static bool Owned(Transform t)
        {
            if (!t) return true;
            Transform root = t.root;
            string rn = root ? root.name : "";
            if (rn.StartsWith("SHRINE", StringComparison.OrdinalIgnoreCase) || rn.StartsWith("Infinity_", StringComparison.Ordinal)) return true;
            if (InfinityPlayer.OwnsTransform(t)) return true;
            try
            {
                Effect effect = t.GetComponentInParent<Effect>();
                if (effect != null && effect.containingInstance != null)
                {
                    EffectInstance inst = effect.containingInstance;
                    if (inst.fromPlayer) return true;
                    Transform src = inst.sourceTransform;
                    if (src && InfinityPlayer.OwnsTransform(src)) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        private static void TickVfx(float range)
        {
            if (vfxFailed || vfx.Count == 0) return;
            try
            {
                foreach (Vfx v in vfx.Values)
                {
                    if (!v.fx || v.own) continue;
                    if (TimeGroup.Manages(v.fx))
                    {
                        // Part of something caught in Infinity: it runs on that thing's clock instead.
                        v.slowed = false;
                        continue;
                    }
                    float d = InfinityShell.Distance(v.fx.transform.position, range + 0.5f);
                    if (d < range)
                    {
                        if (!v.slowed) { v.stored = v.fx.playRate; v.slowed = true; }
                        v.fx.playRate = v.stored * Mathf.Clamp(d / range, 0.02f, 1f);
                    }
                    else if (v.slowed) { v.fx.playRate = v.stored; v.slowed = false; }
                }
            }
            catch (Exception) { vfxFailed = true; }
        }

        /// <summary>Something caught in Infinity is taking this effect over: hand back any slowing done here first.</summary>
        internal static void HandOver(VisualEffect fx)
        {
            Vfx v;
            if (!fx || !vfx.TryGetValue(fx, out v) || !v.slowed) return;
            try { fx.playRate = v.stored; } catch (Exception) { }
            v.slowed = false;
        }

        private static void RestoreVfx()
        {
            if (vfx.Count == 0) return;
            try
            {
                foreach (Vfx v in vfx.Values)
                    if (v.slowed && v.fx) { v.fx.playRate = v.stored; v.slowed = false; }
            }
            catch (Exception) { }
        }

        /// <summary>Infinity is down: every held particle carries on at the speed it arrived with.</summary>
        private static void ReleaseAll()
        {
            for (int k = 0; k < systems.Count; k++)
            {
                Sys s = systems[k];
                if (s.tracks.Count == 0) continue;
                if (!s.ps) { s.tracks.Clear(); continue; }
                int n = s.ps.particleCount;
                if (n > 0)
                {
                    if (buffer.Length < n) buffer = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(n)];
                    n = s.ps.GetParticles(buffer, n);
                    ParticleSystem.MainModule main = s.ps.main;
                    Transform tf = main.simulationSpace == ParticleSystemSimulationSpace.Local ? s.ps.transform :
                        main.simulationSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null;
                    bool changed = false;
                    for (int i = 0; i < n; i++)
                    {
                        Track tr;
                        if (!s.tracks.TryGetValue(buffer[i].randomSeed, out tr) || tr.push) continue;
                        ParticleSystem.Particle p = buffer[i];
                        p.velocity = tf ? tf.InverseTransformVector(tr.storedVel) : tr.storedVel;
                        p.angularVelocity3D = tr.storedSpin;
                        buffer[i] = p; changed = true;
                    }
                    if (changed) s.ps.SetParticles(buffer, n);
                }
                s.tracks.Clear();
            }
            tracked = 0;
        }
    }
}

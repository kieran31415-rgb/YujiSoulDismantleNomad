using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// Every particle in the world that isn't yours (spell effects, sparks, embers, smoke, fire, rain, dust) obeys
    /// Infinity on its own, by where it is, not by what it came from. A particle coming at you is stopped where it would
    /// cross the shell; from there it may only creep closer by Infinity's halving, but it is free to slide along the
    /// shell, so flames and sparks spread around you as if over glass. Nothing about it is slowed but its approach: it
    /// flickers, fades and dies on its own time, and a fireball carried away from you takes its fire with it. Walking
    /// into particles pushes them; particles that appear inside the shell, like a fire you're standing in, are eased out
    /// of it, so flames part around you and close back up after you pass. Out of your way again, a particle carries on as
    /// it arrived.
    ///
    /// Unity moves particles and works out what they hit in its own step, before this code runs each frame, so a
    /// particle is caught by where it will be next frame, not only where it is now. The sparks and embers of anything
    /// coming at you (an arrow, a fireball, a burning blade) are watched from the moment it comes near, not at the next
    /// sweep of the scene, so the embers flying ahead of a fire arrow are stopped as surely as the arrow. And while
    /// Infinity is up no enemy particle can touch your body at all: their contact with your body is switched off (and
    /// given back when Infinity goes down), so a spark that is never seen still can't burn you.
    /// </summary>
    internal static class InfinityParticles
    {
        private const int FrameBudget = 9000;
        private const int MaxTracked = 3000;
        private const float LookAheadFrames = 2.2f;   // how far ahead (in frames) fast particles are caught
        private const float LookAheadReach = 0.9f;    // how far outside the shell a fast particle can be when caught
        private const int PredictPerFrame = 400;      // most look-ahead checks per frame (they cost more than the rest)
        private const float UrgentFor = 0.6f;         // a watched thing's effects are handled first for this long (s)
        private static int predictBudget;

        private sealed class Track
        {
            public Vector3 storedVel;    // world velocity it arrived with
            public Vector3 pos;          // where it is held, in the world (not carried by whatever emitted it)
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
            public float urgentUntil = -10f;
            public bool urgent;          // in the list of systems handled first
            public int doneFrame = -1;
            public bool shielded;        // its particles' contact with your body is switched off
            public int storedMask;
            public Vector3 lastOrigin;
            public int originFrame = -10;
            public Vector3 originVel;    // how fast whatever emitted it is moving (sparks riding a flying arrow)
            public readonly Dictionary<uint, Track> tracks = new Dictionary<uint, Track>();
        }

        private sealed class Watched
        {
            public float nextRefresh;
            public float lastSeen;
            public readonly List<Sys> systems = new List<Sys>();
        }

        private static readonly Dictionary<ParticleSystem, Sys> map = new Dictionary<ParticleSystem, Sys>();
        private static readonly List<Sys> systems = new List<Sys>();
        private static readonly List<Sys> urgent = new List<Sys>();
        private static readonly Dictionary<object, Watched> watched = new Dictionary<object, Watched>();
        private static readonly List<object> watchScratch = new List<object>();
        private static readonly List<ParticleSystem> psBuffer = new List<ParticleSystem>();
        private static ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[2048];
        private static float nextScan;
        private static int cursor;
        private static int tracked;
        private static int shieldedCount;
        private static bool failed;
        private static int bodyMask = -1;
        private static Creature bodyMaskFor;
        private static readonly List<uint> stale = new List<uint>();

        internal static int Tracked { get { return tracked; } }

        internal static void Tick()
        {
            if (failed) return;
            try { Run(); }
            catch (Exception e)
            {
                failed = true;
                Debug.LogWarning("[Infinity] Particle handling switched off after an error: " + e);
                try { UnshieldAll(); } catch (Exception) { }
            }
        }

        private static void Run()
        {
            bool up = InfinityState.Active && InfinityShell.Ready;
            if (!up)
            {
                if (tracked > 0) ReleaseAll();
                if (shieldedCount > 0) UnshieldAll();
                return;
            }
            RefreshBodyMask();
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 0.5f;
                Scan();
            }
            // Particles are caught at least 15cm out: a spark covers a few cm in one frame, so at small ranges it
            // could cross the whole shell between two looks.
            float range = Mathf.Max(InfinitySettings.Range, 0.15f);
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Bounds body = InfinityShell.BodyBounds;
            Bounds box = body;
            box.Expand((range + 0.12f) * 2f);
            Bounds reach = body;
            reach.Expand((range + LookAheadReach) * 2f);
            int budget = FrameBudget;
            predictBudget = PredictPerFrame;
            int frame = Time.frameCount;
            float now = Time.unscaledTime;
            // Whatever is coming at you right now first: these are never left for a later frame.
            for (int i = urgent.Count - 1; i >= 0; i--)
            {
                Sys s = urgent[i];
                if (!s.ps || now > s.urgentUntil) { s.urgent = false; urgent.RemoveAt(i); continue; }
                Handle(s, box, body, reach, range, dt, frame, ref budget);
            }
            int count = systems.Count;
            for (int step = 0; step < count && budget > 0; step++)
            {
                if (cursor >= systems.Count) cursor = 0;
                Sys s = systems[cursor++];
                if (s.doneFrame == frame) continue;
                Handle(s, box, body, reach, range, dt, frame, ref budget);
            }
        }

        private static void Handle(Sys s, Bounds box, Bounds body, Bounds reach, float range, float dt, int frame, ref int budget)
        {
            if (!s.ps) return;
            s.doneFrame = frame;
            if (s.tracks.Count == 0)
            {
                if (!s.renderer || !s.renderer.enabled) return;
                if (!s.renderer.bounds.Intersects(reach)) return;
            }
            // Whose effect is it? Checked again when it comes near you (effects are pooled and reused).
            if (Time.unscaledTime - s.ownCheckedAt > 0.5f)
            {
                s.ownCheckedAt = Time.unscaledTime;
                bool own = Owned(s.ps.transform);
                if (own && s.tracks.Count > 0) { tracked -= s.tracks.Count; s.tracks.Clear(); }
                s.own = own;
            }
            if (s.own) { Unshield(s); return; }
            Shield(s);
            int n = s.ps.particleCount;
            if (n <= 0) { if (s.tracks.Count > 0) { tracked -= s.tracks.Count; s.tracks.Clear(); } return; }
            budget -= n;
            Process(s, n, box, body, range, dt, frame);
        }

        private static Vector3 ToWorld(Transform tf, Vector3 v) { return tf ? tf.TransformVector(v) : v; }
        private static Vector3 ToWorldPoint(Transform tf, Vector3 p) { return tf ? tf.TransformPoint(p) : p; }
        private static Vector3 ToLocal(Transform tf, Vector3 v) { return tf ? tf.InverseTransformVector(v) : v; }
        private static Vector3 ToLocalPoint(Transform tf, Vector3 p) { return tf ? tf.InverseTransformPoint(p) : p; }

        private static void Process(Sys s, int n, Bounds box, Bounds body, float range, float dt, int frame)
        {
            if (buffer.Length < n) buffer = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(n)];
            n = s.ps.GetParticles(buffer, n);
            ParticleSystem.MainModule main = s.ps.main;
            ParticleSystemSimulationSpace space = main.simulationSpace;
            Transform tf = space == ParticleSystemSimulationSpace.Local ? s.ps.transform :
                space == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null;
            float simDt = dt * Mathf.Max(main.simulationSpeed, 0f);
            // Particles that ride their emitter (a fire arrow's sparks) move with it: count its speed as theirs.
            if (tf)
            {
                Vector3 o = tf.position;
                s.originVel = s.originFrame == frame - 1 ? (o - s.lastOrigin) / dt : Vector3.zero;
                if (s.originVel.sqrMagnitude > 10000f) s.originVel = Vector3.zero;
                s.lastOrigin = o; s.originFrame = frame;
            }
            else s.originVel = Vector3.zero;
            bool changed = false;
            for (int i = 0; i < n; i++)
            {
                ParticleSystem.Particle p = buffer[i];
                Vector3 pos = ToWorldPoint(tf, p.position);
                uint seed = p.randomSeed;
                Track tr;
                bool known = s.tracks.TryGetValue(seed, out tr);
                Vector3 fast = Vector3.zero;   // its speed if it could reach the shell before the next step
                float look = 0f;
                if (!known && !box.Contains(pos))
                {
                    // Not near you yet: only a fast particle could get to you before the next step.
                    fast = ToWorld(tf, p.totalVelocity) + s.originVel;
                    look = fast.magnitude * simDt * LookAheadFrames;
                    if (look < 0.01f) continue;
                    Vector3 cp = body.ClosestPoint(pos);
                    float lim = range + 0.12f + Mathf.Min(look, LookAheadReach);
                    if ((cp - pos).sqrMagnitude > lim * lim) continue;
                }
                if (known && !tr.push) pos = tr.pos;   // held where Infinity caught it, wherever its emitter has gone
                Vector3 nrm, bodyVel;
                float d = InfinityShell.Distance(pos, range + (known ? 0.3f : 0.3f + LookAheadReach), out nrm, out bodyVel);
                if (!known)
                {
                    if (d > range + 0.004f)
                    {
                        // Will it cross the shell before Unity's next step? Then stop it where it crosses, now.
                        if (look <= 0f)
                        {
                            fast = ToWorld(tf, p.totalVelocity) + s.originVel;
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
                        Vector3 at = pos + dir * enter;
                        if (tracked >= MaxTracked)
                        {
                            // Too many held already: never let it through, just stop it short of you.
                            p.position = ToLocalPoint(tf, at);
                            p.velocity = Vector3.zero;
                            buffer[i] = p; changed = true;
                            continue;
                        }
                        tr = new Track { storedVel = ToWorld(tf, p.velocity), zeno = new Halving(range), push = false };
                        s.tracks[seed] = tr; tracked++;
                        pos = at;
                        d = InfinityShell.Distance(pos, range + 0.3f, out nrm, out bodyVel);
                        if (d > range) d = range;
                    }
                    else
                    {
                        Vector3 vel = ToWorld(tf, p.velocity);
                        if (tracked >= MaxTracked)
                        {
                            // Too many held already: still never let it through, just move it back out.
                            if (d < range) pos += nrm * (range - d);
                            float inward0 = -Vector3.Dot(ToWorld(tf, p.totalVelocity), nrm);
                            if (inward0 > 0f) vel += nrm * inward0;
                            p.position = ToLocalPoint(tf, pos);
                            p.velocity = ToLocal(tf, vel);
                            buffer[i] = p; changed = true;
                            continue;
                        }
                        float age = p.startLifetime - p.remainingLifetime;
                        bool born = age < Mathf.Max(simDt, 1e-4f) * 2.5f;
                        tr = new Track { storedVel = vel, push = born };
                        Vector3 total = ToWorld(tf, p.totalVelocity) + s.originVel;
                        if (!born && d < range && total.sqrMagnitude > 1e-6f)
                        {
                            // It crossed between frames: put it back where it crossed.
                            Vector3 back = total.normalized;
                            float cos = Mathf.Max(0.2f, -Vector3.Dot(back, nrm));
                            pos -= back * ((range - d) / cos);
                            d = Mathf.Clamp(InfinityShell.Distance(pos, range + 0.3f, out nrm, out bodyVel), 0f, range);
                        }
                        tr.zeno = new Halving(Mathf.Max(d, 0f));
                        s.tracks[seed] = tr; tracked++;
                    }
                }
                else if (d > range + 0.004f)
                {
                    // Out of your way: it carries on as it came.
                    if (!tr.push)
                    {
                        p.velocity = ToLocal(tf, tr.storedVel);
                        buffer[i] = p; changed = true;
                    }
                    s.tracks.Remove(seed); tracked--;
                    continue;
                }
                tr.frame = frame;
                Vector3 v = ToWorld(tf, p.velocity);
                float inward = -Vector3.Dot(ToWorld(tf, p.totalVelocity), nrm);
                if (tr.push)
                {
                    // Born inside the shell (a fire you're standing in): eased out, then free to drift out and along.
                    if (d < range) pos += nrm * ((range - d) * Mathf.Min(1f, simDt * 14f));
                    if (inward > 0f) v += nrm * inward;
                }
                else
                {
                    // Held: no closer than Infinity's halving allows (pushed back if you walked into it), its approach
                    // slowed to Infinity's creep; along the shell it moves on as it was.
                    float next = tr.zeno.Step(dt, Mathf.Max(d, 0f));
                    if (d < next) pos += nrm * (next - d);
                    float creep = tr.zeno.Speed;
                    if (inward > creep) v += nrm * (inward - creep);
                    // It slides along the shell by its own motion (not its emitter's); the anchor moves with it.
                    Vector3 own = tr.storedVel;
                    float inOwn = -Vector3.Dot(own, nrm);
                    if (inOwn > creep) own += nrm * (inOwn - creep);
                    pos += own * dt;
                    tr.pos = pos;
                }
                if (!tr.push) { tr.pos = pos; v = Vector3.zero; }   // held: placed by Infinity each frame
                p.position = ToLocalPoint(tf, pos);
                p.velocity = ToLocal(tf, v);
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

        private static Sys Register(ParticleSystem ps)
        {
            Sys s;
            if (!map.TryGetValue(ps, out s))
            {
                s = new Sys { ps = ps, renderer = ps.GetComponent<Renderer>() };
                map.Add(ps, s);
                systems.Add(s);
            }
            return s;
        }

        private static void Scan()
        {
            ParticleSystem[] all = UnityEngine.Object.FindObjectsOfType<ParticleSystem>();
            for (int i = systems.Count - 1; i >= 0; i--)
            {
                Sys s = systems[i];
                if (s.ps) continue;
                tracked -= s.tracks.Count;
                if (s.shielded) { s.shielded = false; shieldedCount--; }
                map.Remove(s.ps);
                systems.RemoveAt(i);
            }
            float now = Time.unscaledTime;
            for (int i = 0; i < all.Length; i++)
            {
                ParticleSystem ps = all[i];
                if (!ps) continue;
                bool fresh = !map.ContainsKey(ps);
                Sys s = Register(ps);
                if (fresh)
                {
                    s.own = Owned(ps.transform);
                    s.ownCheckedAt = now;
                }
                if (!s.own) Shield(s);
            }
            if (tracked < 0) tracked = 0;
            if (shieldedCount < 0) shieldedCount = 0;
            // Forget watched things that have gone.
            if (watched.Count > 0)
            {
                watchScratch.Clear();
                foreach (KeyValuePair<object, Watched> pair in watched)
                    if (now - pair.Value.lastSeen > 2f) watchScratch.Add(pair.Key);
                for (int i = 0; i < watchScratch.Count; i++) watched.Remove(watchScratch[i]);
                watchScratch.Clear();
            }
        }

        // ---------------------------------------------------------------------------------------------
        // Watching what comes at you.

        /// <summary>Something not yours is near you or coming at you: its effects are handled first, from now on.</summary>
        internal static void Watch(Item item)
        {
            if (failed || !item) return;
            Watched w = Entry(item);
            if (w == null) return;
            psBuffer.Clear();
            try { item.GetComponentsInChildren(false, psBuffer); } catch (Exception) { }
            Mark(w, psBuffer);
            try
            {
                // Its flames may live outside it: a projectile's own effect, and the fire or sparks it is charged with.
                ItemMagicProjectile proj = item.GetComponentInChildren<ItemMagicProjectile>();
                if (proj && proj.effectInstance != null) Collect(proj.effectInstance, w);
                List<Imbue> imbues = item.imbues;
                if (imbues != null)
                    for (int i = 0; i < imbues.Count; i++)
                    {
                        Imbue im = imbues[i];
                        if (im && im.spellCastBase != null && im.spellCastBase.imbueEffect != null) Collect(im.spellCastBase.imbueEffect, w);
                    }
            }
            catch (Exception) { }
        }

        /// <summary>The same for an effect (a projectile's flames when they aren't part of the item itself).</summary>
        internal static void Watch(EffectInstance fx)
        {
            if (failed || fx == null) return;
            Watched w = Entry(fx);
            if (w == null) return;
            Collect(fx, w);
        }

        private static void Collect(EffectInstance fx, Watched w)
        {
            List<Effect> list = fx.effects;
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                Effect e = list[i];
                if (!e) continue;
                psBuffer.Clear();
                try { e.GetComponentsInChildren(false, psBuffer); } catch (Exception) { }
                Mark(w, psBuffer);
            }
        }

        /// <summary>
        /// Keeps a watched thing's effects first in line; returns its entry when its list of effects should be looked
        /// up again (effects come and go), or null when the list is still fresh.
        /// </summary>
        private static Watched Entry(object key)
        {
            float now = Time.unscaledTime;
            Watched w;
            if (!watched.TryGetValue(key, out w)) { w = new Watched(); watched.Add(key, w); }
            w.lastSeen = now;
            for (int i = 0; i < w.systems.Count; i++)
            {
                Sys s = w.systems[i];
                if (s.ps) Urgent(s, now);
            }
            if (now < w.nextRefresh) return null;
            w.nextRefresh = now + 0.3f;
            w.systems.Clear();
            return w;
        }

        private static void Mark(Watched w, List<ParticleSystem> list)
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < list.Count; i++)
            {
                ParticleSystem ps = list[i];
                if (!ps) continue;
                Sys s = Register(ps);
                // Whatever an enemy's weapon or spell carries is theirs, not yours.
                s.own = false;
                s.ownCheckedAt = now;
                if (!w.systems.Contains(s)) w.systems.Add(s);
                Urgent(s, now);
                if (InfinityState.Active) Shield(s);
            }
        }

        private static void Urgent(Sys s, float now)
        {
            s.urgentUntil = now + UrgentFor;
            if (s.urgent) return;
            s.urgent = true;
            urgent.Add(s);
        }

        // ---------------------------------------------------------------------------------------------
        // No enemy particle touches your body: their contact with your body's layers is switched off while Infinity
        // is up, and given back exactly as it was.

        private static void RefreshBodyMask()
        {
            Creature player = InfinityPlayer.Creature;
            if (bodyMask >= 0 && bodyMaskFor == player) return;
            bodyMaskFor = player;
            // The layers only your body is on (your body, your hands and feet, your footing).
            bodyMask = LayerMask.GetMask(new[] { "Avatar", "PlayerHandAndFoot", "PlayerLocomotion" });
        }

        private static void Shield(Sys s)
        {
            if (s.shielded || bodyMask <= 0 || !s.ps) return;
            try
            {
                ParticleSystem.CollisionModule col = s.ps.collision;
                if (!col.enabled || col.type != ParticleSystemCollisionType.World) return;
                int mask = col.collidesWith;
                if ((mask & bodyMask) == 0) return;
                s.storedMask = mask;
                col.collidesWith = mask & ~bodyMask;
                s.shielded = true;
                shieldedCount++;
            }
            catch (Exception) { }
        }

        private static void Unshield(Sys s)
        {
            if (!s.shielded) return;
            s.shielded = false;
            shieldedCount--;
            if (!s.ps) return;
            try
            {
                ParticleSystem.CollisionModule col = s.ps.collision;
                if ((int)col.collidesWith == (s.storedMask & ~bodyMask)) col.collidesWith = s.storedMask;   // unless something else changed it since
            }
            catch (Exception) { }
        }

        private static void UnshieldAll()
        {
            for (int i = 0; i < systems.Count; i++) Unshield(systems[i]);
            shieldedCount = 0;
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
                        p.velocity = ToLocal(tf, tr.storedVel);
                        buffer[i] = p; changed = true;
                    }
                    if (changed) s.ps.SetParticles(buffer, n);
                }
                s.tracks.Clear();
            }
            tracked = 0;
        }

        /// <summary>The level is going away: let everything go and give every particle's contact back.</summary>
        internal static void Reset()
        {
            try
            {
                if (tracked > 0) ReleaseAll();
                UnshieldAll();
            }
            catch (Exception) { }
            for (int i = 0; i < urgent.Count; i++) urgent[i].urgent = false;
            urgent.Clear();
            watched.Clear();
            bodyMaskFor = null;
            bodyMask = -1;
        }
    }
}

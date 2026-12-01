using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using UnityEngine.VFX;

namespace InfinityNomad
{
    /// <summary>
    /// One clock for everything that belongs to something caught in Infinity: its particle systems, VFX graphs,
    /// trails and animators all run at the same slowed rate, so no part of it (the spin, the glow, the flames, the
    /// sparks) keeps going at full speed while the rest has slowed. Each component's own speed is remembered and given
    /// back when the thing leaves Infinity: effects are pooled and reused elsewhere, so they must always get it back.
    /// </summary>
    internal sealed class TimeGroup
    {
        private sealed class Slot<T> where T : Component
        {
            public readonly T target;
            public readonly float stored;
            public bool seen;
            public Slot(T target, float stored) { this.target = target; this.stored = stored; seen = true; }
        }

        private readonly List<Slot<ParticleSystem>> systems = new List<Slot<ParticleSystem>>();
        private readonly List<Slot<VisualEffect>> graphs = new List<Slot<VisualEffect>>();
        private readonly List<Slot<TrailRenderer>> trails = new List<Slot<TrailRenderer>>();
        private readonly List<Slot<Animator>> animators = new List<Slot<Animator>>();
        private readonly List<Component> roots = new List<Component>();
        private EffectInstance effect;
        private float scale = 1f;
        private float nextRefresh;

        // Components some group is driving right now (the distance-based slowing elsewhere leaves these alone).
        private static readonly HashSet<VisualEffect> managedGraphs = new HashSet<VisualEffect>();
        private static readonly HashSet<ParticleSystem> managedSystems = new HashSet<ParticleSystem>();

        internal static bool Manages(VisualEffect fx) { return fx && managedGraphs.Contains(fx); }

        internal float Scale { get { return scale; } }

        internal void AddRoot(Component root)
        {
            if (root && !roots.Contains(root)) roots.Add(root);
        }

        internal void AddEffect(EffectInstance fx) { effect = fx; }

        /// <summary>Find everything under the roots again (pooled effects come and go) and give back what left.</summary>
        internal void Refresh()
        {
            nextRefresh = Time.unscaledTime + 0.2f;
            for (int i = 0; i < systems.Count; i++) systems[i].seen = false;
            for (int i = 0; i < graphs.Count; i++) graphs[i].seen = false;
            for (int i = 0; i < trails.Count; i++) trails[i].seen = false;
            for (int i = 0; i < animators.Count; i++) animators[i].seen = false;
            for (int i = roots.Count - 1; i >= 0; i--)
            {
                if (!roots[i]) { roots.RemoveAt(i); continue; }
                Collect(roots[i]);
            }
            if (effect != null)
            {
                List<Effect> list = effect.effects;
                if (list != null)
                    for (int i = 0; i < list.Count; i++)
                        if (list[i]) Collect(list[i]);
            }
            for (int i = systems.Count - 1; i >= 0; i--)
            {
                if (systems[i].seen) continue;
                GiveBack(systems[i]);
                systems.RemoveAt(i);
            }
            for (int i = graphs.Count - 1; i >= 0; i--)
            {
                if (graphs[i].seen) continue;
                GiveBack(graphs[i]);
                graphs.RemoveAt(i);
            }
            for (int i = trails.Count - 1; i >= 0; i--)
            {
                if (trails[i].seen) continue;
                GiveBack(trails[i]);
                trails.RemoveAt(i);
            }
            for (int i = animators.Count - 1; i >= 0; i--)
            {
                if (animators[i].seen) continue;
                GiveBack(animators[i]);
                animators.RemoveAt(i);
            }
        }

        /// <summary>Run everything in the group at this fraction of normal speed (1 = normal).</summary>
        internal void Apply(float s)
        {
            scale = Mathf.Clamp(s, 0f, 1f);
            if (Time.unscaledTime >= nextRefresh) Refresh();
            for (int i = 0; i < systems.Count; i++)
            {
                ParticleSystem ps = systems[i].target;
                if (!ps) continue;
                try { ParticleSystem.MainModule main = ps.main; main.simulationSpeed = systems[i].stored * scale; } catch (Exception) { }
            }
            for (int i = 0; i < graphs.Count; i++)
            {
                VisualEffect fx = graphs[i].target;
                if (!fx) continue;
                try { fx.playRate = graphs[i].stored * scale; } catch (Exception) { }
            }
            for (int i = 0; i < trails.Count; i++)
            {
                TrailRenderer tr = trails[i].target;
                if (!tr) continue;
                // A trail fades with time: slowed time, slower fade.
                tr.time = Mathf.Min(trails[i].stored / Mathf.Max(scale, 0.02f), 60f);
            }
            for (int i = 0; i < animators.Count; i++)
            {
                Animator a = animators[i].target;
                if (!a) continue;
                a.speed = animators[i].stored * scale;
            }
        }

        /// <summary>Everything goes back to its own speed and the group lets go of it.</summary>
        internal void Restore()
        {
            for (int i = 0; i < systems.Count; i++) GiveBack(systems[i]);
            for (int i = 0; i < graphs.Count; i++) GiveBack(graphs[i]);
            for (int i = 0; i < trails.Count; i++) GiveBack(trails[i]);
            for (int i = 0; i < animators.Count; i++) GiveBack(animators[i]);
            systems.Clear(); graphs.Clear(); trails.Clear(); animators.Clear();
            roots.Clear();
            effect = null;
            scale = 1f;
            if (managedGraphs.Count > 64) managedGraphs.RemoveWhere(g => !g);
            if (managedSystems.Count > 256) managedSystems.RemoveWhere(p => !p);
        }

        private void Collect(Component c)
        {
            ParticleSystem[] ps = c.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < ps.Length; i++) SeeSystem(ps[i]);
            VisualEffect[] fx = c.GetComponentsInChildren<VisualEffect>(true);
            for (int i = 0; i < fx.Length; i++) SeeGraph(fx[i]);
            TrailRenderer[] tr = c.GetComponentsInChildren<TrailRenderer>(true);
            for (int i = 0; i < tr.Length; i++) SeeTrail(tr[i]);
            Animator[] an = c.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < an.Length; i++) SeeAnimator(an[i]);
        }

        private void SeeSystem(ParticleSystem ps)
        {
            if (!ps) return;
            for (int i = 0; i < systems.Count; i++) if (systems[i].target == ps) { systems[i].seen = true; return; }
            if (managedSystems.Contains(ps)) return;   // another group already has it
            float stored;
            try { stored = ps.main.simulationSpeed; } catch (Exception) { return; }
            systems.Add(new Slot<ParticleSystem>(ps, stored));
            managedSystems.Add(ps);
        }

        private void SeeGraph(VisualEffect fx)
        {
            if (!fx) return;
            for (int i = 0; i < graphs.Count; i++) if (graphs[i].target == fx) { graphs[i].seen = true; return; }
            if (managedGraphs.Contains(fx)) return;
            InfinityParticles.HandOver(fx);
            float stored = fx.playRate;
            if (stored <= 0f) stored = 1f;
            graphs.Add(new Slot<VisualEffect>(fx, stored));
            managedGraphs.Add(fx);
        }

        private void SeeTrail(TrailRenderer tr)
        {
            if (!tr) return;
            for (int i = 0; i < trails.Count; i++) if (trails[i].target == tr) { trails[i].seen = true; return; }
            trails.Add(new Slot<TrailRenderer>(tr, tr.time));
        }

        private void SeeAnimator(Animator a)
        {
            if (!a) return;
            for (int i = 0; i < animators.Count; i++) if (animators[i].target == a) { animators[i].seen = true; return; }
            float stored = a.speed;
            if (stored <= 0f) stored = 1f;
            animators.Add(new Slot<Animator>(a, stored));
        }

        private static void GiveBack(Slot<ParticleSystem> s)
        {
            managedSystems.Remove(s.target);
            if (!s.target) return;
            try { ParticleSystem.MainModule main = s.target.main; main.simulationSpeed = s.stored; } catch (Exception) { }
        }

        private static void GiveBack(Slot<VisualEffect> s)
        {
            managedGraphs.Remove(s.target);
            if (!s.target) return;
            try { s.target.playRate = s.stored; } catch (Exception) { }
        }

        private static void GiveBack(Slot<TrailRenderer> s)
        {
            if (s.target) s.target.time = s.stored;
        }

        private static void GiveBack(Slot<Animator> s)
        {
            if (s.target) s.target.speed = s.stored;
        }
    }

    /// <summary>One-shot effects played in Infinity's time (a discharge dying at the shell): slowed, and kept alive
    /// for as much longer as they were slowed, so they linger and fade instead of blinking out.</summary>
    internal static class InfinityTime
    {
        private sealed class Shot
        {
            public TimeGroup group;
            public float until;
        }

        private static readonly List<Shot> shots = new List<Shot>();

        internal static void Slow(EffectInstance fx, float factor, float lifeScale)
        {
            if (fx == null) return;
            var group = new TimeGroup();
            group.AddEffect(fx);
            group.Refresh();
            group.Apply(factor);
            float longest = 0.5f;
            List<Effect> list = fx.effects;
            if (list != null)
                for (int i = 0; i < list.Count; i++)
                {
                    EffectVfx vfx = list[i] as EffectVfx;
                    if (!vfx) continue;
                    float life = Mathf.Clamp(vfx.lifeTime, 0.1f, 5f) * lifeScale;
                    try { vfx.CancelInvoke("Despawn"); vfx.Invoke("Despawn", life); } catch (Exception) { }
                    if (life > longest) longest = life;
                }
            shots.Add(new Shot { group = group, until = Time.time + longest + 1.5f });
            fx.onEffectFinished += finished => group.Restore();
        }

        /// <summary>Safety net: anything whose finish was never reported gets its speed back anyway.</summary>
        internal static void Tick()
        {
            if (shots.Count == 0) return;
            float now = Time.time;
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                if (now < shots[i].until) continue;
                shots[i].group.Restore();
                shots.RemoveAt(i);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Cleave 1.8: flesh bleeding emitted exclusively by Blade & Sorcery's
    /// built-in SliceFleshChild particle (Bas.Particle.Bleeding.Flesh).
    ///
    /// This is NOT a simulated red ribbon/drop system. One successful Minor
    /// slash may spawn one native blood emitter at the actual slash point,
    /// parented to the touched ragdoll part. Emitters time out and are
    /// explicitly ended; capped for Quest. Strong Cleave keeps Zandatsu's
    /// existing blood effect unchanged.
    /// </summary>
    public sealed class CleaveNativeBleeding : ThunderScript
    {
        private sealed class Emitter
        {
            public EffectInstance effect;
            public Creature creature;
            public float stopAt;
        }

        private static CleaveNativeBleeding current;
        private readonly List<Emitter> emitters = new List<Emitter>(8);
        private EffectData bloodEffect;
        private bool lookedUp;
        private bool warned;
        private const int MaximumEmitters = 8;

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            ShrineNomad.ShrineLoopGuard.Register(this);
            current = this;
            CacheEffect();
        }

        private void CacheEffect()
        {
            if (lookedUp) return;
            lookedUp = true;
            try
            {
                // Standard game effect used on sliced flesh; it contains
                // Bas.Particle.Bleeding.Flesh on both PC and Android.
                bloodEffect = Catalog.GetData<EffectData>("SliceFleshChild");
                if (bloodEffect == null)
                {
                    // Another built-in slice effect, never a custom blood
                    // mesh/particle. Both refer to the native flesh emitter.
                    bloodEffect = Catalog.GetData<EffectData>("SliceFleshParent");
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.8] Native bleeding lookup: " +
                    error.Message);
            }
        }


        private bool SpawnNose(Creature creature, float seconds, float intensity)
        {
            CacheEffect();
            if (bloodEffect == null) return false;
            try
            {
                Transform eyes = creature.centerEyes;
                Transform anchor = creature.ragdoll != null && creature.ragdoll.headPart
                    ? creature.ragdoll.headPart.transform : eyes;
                if (!eyes || !anchor) return false;
                // Just under the eyes, in front of the face, dripping downward.
                Vector3 position = eyes.position + eyes.forward * .08f - eyes.up * .085f;
                Quaternion rotation = Quaternion.LookRotation(
                    (eyes.forward * .35f - eyes.up).normalized, eyes.right);
                while (emitters.Count >= MaximumEmitters)
                {
                    Stop(emitters[0]);
                    emitters.RemoveAt(0);
                }
                EffectInstance effect = bloodEffect.Spawn(position, rotation, anchor,
                    null, true, null, false, 0.65f, 0.55f);
                if (effect == null) return false;
                effect.source = creature;
                effect.SetIntensity(Mathf.Clamp(intensity, .05f, 1f));
                effect.Play();
                ShrineNomad.ShrineFocusEffect.Track(effect);
                emitters.Add(new Emitter
                {
                    effect = effect,
                    creature = creature,
                    stopAt = ShrineNomad.ShrineFocusTime.Now + seconds
                });
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[SHRINE] Nose bleed unavailable: " + error.Message);
                return false;
            }
        }

        public static bool TryBleed(CleaveHitInfo hit, float duration)
        {
            // A lethal sword slash should still bleed after the creature
            // enters its killed/ragdoll state. Valid checks active ownership
            // and the emitter cleanup handles despawn or expiration.
            if (current == null || !hit.Valid)
                return false;
            return current.Spawn(hit, duration);
        }

        private bool Spawn(CleaveHitInfo hit, float duration)
        {
            CacheEffect();
            if (bloodEffect == null || !hit.part)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("[Cleave 1.8] Native SliceFlesh blood effect " +
                        "missing; no synthetic blood will be substituted.");
                }
                return false;
            }

            try
            {
                while (emitters.Count >= MaximumEmitters)
                {
                    Stop(emitters[0]);
                    emitters.RemoveAt(0);
                }
                Vector3 outward = hit.outward.normalized;
                Vector3 axis = Vector3.ProjectOnPlane(hit.surfaceLine, outward);
                if (axis.sqrMagnitude < 0.01f)
                    axis = Vector3.Cross(outward, Vector3.up);
                if (axis.sqrMagnitude < 0.01f)
                    axis = Vector3.Cross(outward, Vector3.right);
                axis.Normalize();

                // Surface-bound: the bleeding emitter follows the limb even
                // as the NPC staggers or turns. The effect is genuine game
                // bleeding rather than a locally generated red drop.
                Transform anchor = hit.part.transform;
                EffectInstance effect = bloodEffect.Spawn(
                    hit.position + outward * 0.003f,
                    Quaternion.LookRotation(outward, axis),
                    anchor, null, true, null, false, 0.65f, 0.55f);
                if (effect == null) return false;
                effect.source = hit.creature;
                effect.SetIntensity(0.55f);
                effect.Play();
                ShrineNomad.ShrineFocusEffect.Track(effect);
                emitters.Add(new Emitter
                {
                    effect = effect,
                    creature = hit.creature,
                    stopAt = ShrineNomad.ShrineFocusTime.Now + Mathf.Clamp(duration, 0.35f, 2.5f)
                });
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.8] Native flesh bleed unavailable: " +
                    error.Message);
                return false;
            }
        }

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            if (!ShrineNomad.ShrineLoopGuard.Enter(this)) return;
            for (int i = emitters.Count - 1; i >= 0; i--)
            {
                Emitter e = emitters[i];
                // Keep bleeding on a killed ragdoll until the emitter's
                // normal timeout. Stop early only when the target despawns.
                if (e.creature && e.creature.gameObject.activeInHierarchy &&
                    ShrineNomad.ShrineFocusTime.Now < e.stopAt)
                    continue;
                Stop(e);
                emitters.RemoveAt(i);
            }
        }

        private static void Stop(Emitter emitter)
        {
            if (emitter == null || emitter.effect == null) return;
            try { emitter.effect.End(false, -1f); }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.8] Native bleed cleanup: " +
                    error.Message);
            }
        }

        public override void ScriptUnload()
        {
            if (current == this) current = null;
            foreach (Emitter e in emitters) Stop(e);
            emitters.Clear();
            bloodEffect = null;
            base.ScriptUnload();
        }
    }
}

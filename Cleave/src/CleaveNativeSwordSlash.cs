using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Minor Cleave's ordinary sword-hit adapter. A real sword hit includes
    /// a target ragdoll part, contact point, normal, blade-aligned damager,
    /// and material-driven effect. Creature.Damage(float) alone cannot
    /// provide that full context and does not produce a reliable wound.
    ///
    /// This has NO physics collider and NEVER asks Unity to hit anything
    /// with an invisible sword. Only the selected contact part is damaged.
    /// </summary>
    public sealed class CleaveNativeSwordSlash : ThunderScript
    {
        private static CleaveNativeSwordSlash current;
        private Damager nativeDamager;
        private GameObject damagerObject;
        private MaterialData bladeMaterial;
        private int nativeEffectsPlayed;
        private int nativeEffectsFailed;
        private bool initializationWarned;
        // Adjust only the pooled instances of the game's EffectReveal.
        // Native FleshSlash already draws the sword injury; we enlarge
        // that SAME wound rather than painting a fake scar over the NPC.
        private struct RevealSize
        {
            public EffectReveal reveal;
            public float min;
            public float max;
        }

        public override void ScriptLoaded(ModManager.ModData modData)
        {
            base.ScriptLoaded(modData);
            current = this;
        }

        private bool EnsureDamager()
        {
            if (nativeDamager && bladeMaterial != null) return true;
            try
            {
                bladeMaterial = Catalog.GetData<MaterialData>("Blade");
                DamagerData damageData =
                    Catalog.GetData<DamagerData>("AxeSlashMassive");
                if (bladeMaterial == null || damageData == null)
                {
                    if (!initializationWarned)
                    {
                        initializationWarned = true;
                        Debug.LogWarning("[Cleave 1.5.2] Native Blade material or " +
                            "AxeSlashMassive damager unavailable; Minor Cleave is " +
                            "disabled rather than painting an artificial wound.");
                    }
                    return false;
                }
                if (!damagerObject)
                {
                    damagerObject = new GameObject("CleaveMinorSwordHitContext");
                    UnityEngine.Object.DontDestroyOnLoad(damagerObject);
                }
                if (!nativeDamager)
                    nativeDamager = damagerObject.AddComponent<Damager>();
                nativeDamager.data = damageData;
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.5] Native sword hit init: " +
                    error.Message);
                return false;
            }
        }

        public static bool TrySlash(ref CleaveHitInfo hit, float damage,
            float woundLengthMultiplier, float bleedingSeconds)
        {
            if (current == null || !hit.Valid) return false;
            return current.Apply(ref hit, damage, woundLengthMultiplier,
                bleedingSeconds);
        }

        private bool Apply(ref CleaveHitInfo hit, float damage,
            float woundLengthMultiplier, float bleedingSeconds)
        {
            if (!hit.Valid || hit.creature.isKilled) return false;

            // The actual surface was fixed upstream before this call.
            // This normal/axis works when the palm points up, down, sideways,
            // or the controller is rotated upside down. It depends ONLY on
            // the wrist-defined cut axis and observed NPC contact.
            Vector3 normal = hit.outward.normalized;
            Vector3 tangent = Vector3.ProjectOnPlane(hit.surfaceLine, normal);
            if (tangent.sqrMagnitude < 0.05f) return false;
            tangent.Normalize();

            // A real sword hit requires the game's own material and damager.
            // No generic HP-only or fake red-mark fallback is permitted.
            if (!EnsureDamager()) return false;
            ColliderGroup group = hit.collider.GetComponentInParent<ColliderGroup>();
            if (!group) return false;
            MaterialData npcMaterial = null;
            try { npcMaterial = MaterialData.GetMaterial(hit.collider); }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.5] NPC material lookup: " + error.Message);
            }

            if (npcMaterial == null) return false;
            if (nativeDamager)
            {
                nativeDamager.transform.position = hit.position +
                    normal * 0.015f;
                nativeDamager.transform.rotation =
                    Quaternion.LookRotation(-normal, tangent);
            }

            // Damage is fully contextual and tied to the touched part.
            // pushLevel=0: no extra NPC physics shove or forced limb sever.
            DamageStruct wound = new DamageStruct(
                DamageType.Slash, Mathf.Max(0.15f, damage))
            {
                hitRagdollPart = hit.part,
                damager = nativeDamager,
                pushLevel = 0
            };
            CollisionInstance strike = new CollisionInstance(wound)
            {
                contactPoint = hit.position,
                contactNormal = normal,
                impactVelocity = tangent * 1.8f,
                intensity = 0.70f,
                targetCollider = hit.collider,
                targetColliderGroup = group,
                sourceMaterial = bladeMaterial,
                targetMaterial = npcMaterial
            };

            try
            {
                hit.creature.Damage(strike);
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.5] Contextual slash damage failed: " +
                    error.Message);
                return false;
            }

            // Native wound reveal, extended to at least 2.5 times the
            // game's usual slash size. The game still owns the actual
            // FleshSlash wound, skin placement, texture, and gore settings.
            // We restore every pooled EffectReveal size after Play() to
            // avoid making other weapons produce huge wounds.
            bool revealed = false;
            try
            {
                EffectInstance effect;
                if (strike.SpawnEffect(bladeMaterial, npcMaterial,
                    false, out effect) && effect != null)
                {
                    var previous = new List<RevealSize>(4);
                    try
                    {
                        if (effect.effects != null)
                        {
                            foreach (Effect component in effect.effects)
                            {
                                EffectReveal reveal = component as EffectReveal;
                                if (!reveal ||
                                    reveal.applyOn != EffectReveal.Direction.Target)
                                    continue;
                                previous.Add(new RevealSize
                                {
                                    reveal = reveal,
                                    min = reveal.minSize,
                                    max = reveal.maxSize
                                });
                                float multiplier = Mathf.Clamp(
                                    woundLengthMultiplier, 2.5f, 4f);
                                reveal.minSize = reveal.minSize * multiplier;
                                reveal.maxSize = reveal.maxSize * multiplier;
                                revealed = true;
                            }
                        }
                        effect.source = hit.creature;
                        effect.Play();
                        nativeEffectsPlayed++;
                    }
                    finally
                    {
                        // EffectReveal.Play has already sampled its native
                        // size. Do not leak modified values into the pool.
                        foreach (RevealSize original in previous)
                        {
                            if (!original.reveal) continue;
                            original.reveal.minSize = original.min;
                            original.reveal.maxSize = original.max;
                        }
                    }
                }
                else
                {
                    nativeEffectsFailed++;
                    Debug.LogWarning("[Cleave 1.8] Native sword hit damage " +
                        "succeeded but no native wound/impact was found.");
                }
            }
            catch (Exception error)
            {
                nativeEffectsFailed++;
                Debug.LogWarning("[Cleave 1.8] Native long wound unavailable: " +
                    error.Message);
            }

            // The original slash collision is the ONLY damage event.
            // Blade & Sorcery's own slice blood particle is a separate
            // effect; no red ribbon, decal, or custom droplets are created.
            CleaveNativeBleeding.TryBleed(hit, bleedingSeconds);
            if (!revealed && !initializationWarned)
            {
                initializationWarned = true;
                Debug.LogWarning("[Cleave 1.8] No native EffectReveal on the " +
                    "selected material; damage and native bleeding still apply.");
            }
            return true;
        }

        public override void ScriptUnload()
        {
            if (current == this) current = null;
            if (damagerObject) UnityEngine.Object.Destroy(damagerObject);
            damagerObject = null;
            nativeDamager = null;
            bladeMaterial = null;
            Debug.Log("[Cleave 1.5] Sword effects played=" + nativeEffectsPlayed +
                ", unavailable=" + nativeEffectsFailed);
            base.ScriptUnload();
        }
    }
}

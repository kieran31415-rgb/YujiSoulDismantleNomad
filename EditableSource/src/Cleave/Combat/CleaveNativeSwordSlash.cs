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
        // The dedicated CleaveLongFleshSlash catalog effect uses the game's
        // actual FleshSlash reveal mask. Its RevealData expands only the
        // cut axis to 2.5x (not the width); unlike 1.8 there is no transient
        // edit/restore race against the pooled game effect.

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
            float woundLengthMultiplier, float bleedingSeconds,
            bool shortWound = false)
        {
            bool revealed;
            return TrySlashWithReveal(ref hit,damage,woundLengthMultiplier,
                bleedingSeconds,out revealed,shortWound);
        }

        internal static bool TrySlashWithReveal(ref CleaveHitInfo hit,float damage,
            float woundLengthMultiplier,float bleedingSeconds,out bool revealed,
            bool shortWound=false)
        {
            revealed=false;
            if (current==null || !hit.Valid)return false;
            return current.Apply(ref hit,damage,woundLengthMultiplier,
                bleedingSeconds,out revealed,shortWound);
        }

        private bool Apply(ref CleaveHitInfo hit, float damage,
            float woundLengthMultiplier, float bleedingSeconds,
            out bool revealed,bool shortWound)
        {
            revealed=false;
            // Corpses take the same black native cut as the living.
            if (!hit.Valid) return false;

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

            // Keep the ordinary native collision effects intact. The damage
            // event above happens exactly once; effects below are visual only.
            try
            {
                EffectInstance materialEffect;
                if (strike.SpawnEffect(bladeMaterial, npcMaterial, false,
                    out materialEffect) && materialEffect != null)
                {
                    materialEffect.source = hit.creature;
                    materialEffect.Play();
                    ShrineNomad.ShrineFocusEffect.Track(materialEffect);
                    nativeEffectsPlayed++;
                }
                else
                {
                    nativeEffectsFailed++;
                }
            }
            catch (Exception error)
            {
                nativeEffectsFailed++;
                Debug.LogWarning("[Cleave 1.9] Native impact unavailable: " +
                    error.Message);
            }

            // v1.8 modified EffectReveal.minSize/maxSize and restored them
            // immediately; Quest displayed only the usual small wound.
            // v1.9 loads a separate, stable catalog configuration with
            // RevealData.heightMultiplier=2.5 and widthMultiplier=1.
            // Passing the original collision is essential: it identifies
            // the actual target's skinned ragdoll surface.
            try
            {
                string revealId=woundLengthMultiplier >= 4f
                    ? "DismantleDeepFleshSlash"
                    : "CleaveLongFleshSlash";
                EffectData longer = Catalog.GetData<EffectData>(revealId);
                if (longer != null && !shortWound)
                {
                    EffectInstance elongated = longer.Spawn(
                        hit.position, Quaternion.LookRotation(normal, tangent),
                        hit.part.transform, strike, true, null, false, 1f, 1f);
                    if (elongated != null)
                    {
                        elongated.source = hit.creature;
                        elongated.Play();
                        ShrineNomad.ShrineFocusEffect.Track(elongated);
                        revealed = true;
                    }
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.9] Long native wound unavailable: " +
                    error.Message);
            }

            // The original slash collision is the ONLY damage event.
            // Blade & Sorcery's own slice blood particle is a separate
            // effect; no red ribbon, decal, or custom droplets are created.
            CleaveNativeBleeding.TryBleed(hit, bleedingSeconds);
            if (!revealed && !shortWound && !initializationWarned)
            {
                initializationWarned = true;
                Debug.LogWarning("[Cleave 1.9] Native long wound effect unavailable for " +
                    "this target; damage and native bleeding still apply.");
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

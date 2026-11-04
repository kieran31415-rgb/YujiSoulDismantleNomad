using System;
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

        public static bool TrySlash(ref CleaveHitInfo hit, float damage)
        {
            if (current == null || !hit.Valid) return false;
            return current.Apply(ref hit, damage);
        }

        private bool Apply(ref CleaveHitInfo hit, float damage)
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

            // Spawn only the game's native collision effects. They may
            // include EffectReveal (native sword wound/bleeding), or may be
            // absent on a Quest outfit/material. Never simulate a wound.
            try
            {
                EffectInstance effect;
                if (strike.SpawnEffect(bladeMaterial, npcMaterial,
                    false, out effect) && effect != null)
                {
                    effect.source = hit.creature;
                    effect.Play();
                    nativeEffectsPlayed++;
                }
                else
                {
                    nativeEffectsFailed++;
                    Debug.LogWarning("[Cleave 1.5.2] Native sword hit did damage " +
                        "but no native impact effect was available on this material.");
                }
            }
            catch (Exception error)
            {
                nativeEffectsFailed++;
                Debug.LogWarning("[Cleave 1.5.2] Native sword effect unavailable: " +
                    error.Message);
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

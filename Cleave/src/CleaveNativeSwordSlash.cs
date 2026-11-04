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
                        Debug.LogWarning("[Cleave 1.5] Sword hit materials unavailable. " +
                            "Native wound effect disabled; basic Slash damage still possible.");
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

            bool hasDamager = EnsureDamager();
            ColliderGroup group = hit.collider.GetComponentInParent<ColliderGroup>();
            MaterialData npcMaterial = null;
            try { npcMaterial = MaterialData.GetMaterial(hit.collider); }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.5] NPC material lookup: " + error.Message);
            }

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
                damager = hasDamager ? nativeDamager : null,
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
                sourceMaterial = hasDamager ? bladeMaterial : null,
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

            // Spawn the actual collision-driven sword impact effect. This
            // is responsible for whatever native slash reveal/blood is
            // supported by this NPC's material and the Quest game build.
            // It must not be confused with guaranteed bleeding.
            hit.nativeWoundEffect = false;
            if (hasDamager && npcMaterial != null)
            {
                try
                {
                    EffectInstance effect;
                    if (strike.SpawnEffect(bladeMaterial, npcMaterial,
                        false, out effect) && effect != null)
                    {
                        effect.source = hit.creature;
                        bool includesNativeReveal = false;
                        // A native hit can produce ONLY a sound or sparks.
                        // Suppress our red wound fallback exclusively when
                        // the game's real wound/reveal effect was spawned.
                        if (effect.effects != null)
                            foreach (Effect component in effect.effects)
                                if (component is EffectReveal)
                                {
                                    includesNativeReveal = true;
                                    break;
                                }
                        effect.Play();
                        hit.nativeWoundEffect = includesNativeReveal;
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
                    Debug.LogWarning("[Cleave 1.5] Native slash reveal unavailable: " +
                        error.Message);
                }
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

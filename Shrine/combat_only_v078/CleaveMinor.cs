using System;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Applies one genuine native sword hit at the surface selected by CleaveSpell.
    /// CleaveWeakCadence owns timing; this class has no independent rate limiter.
    /// </summary>
    public sealed class CleaveMinor
    {
        public float damagePerHit = 3f;
        public float staggerSeconds = 0.36f;
        public float nativeWoundLengthMultiplier = 2.5f;
        public float nativeBleedingSeconds = 1.5f;

        public bool TryStrike(Creature creature, RagdollPart part, Collider collider,
            Vector3 position, Vector3 outward, Vector3 wristAxis,
            bool scattered = false, bool playIndividualAudio = true)
        {
            if (!creature || !part || !collider ||
                !creature.gameObject.activeInHierarchy ||
                creature.isPlayer || creature.isKilled)
                return false;

            CleaveHitInfo hit = CleaveHitBus.Create(creature, part, collider,
                position, outward, wristAxis, false, scattered);
            if (!hit.Valid) return false;

            // No generic HP damage or synthetic wound fallback: unsuccessful
            // native collisions do not masquerade as successfully landed hits.
            try
            {
                if (!CleaveNativeSwordSlash.TrySlash(ref hit, damagePerHit,
                    nativeWoundLengthMultiplier, nativeBleedingSeconds))
                    return false;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SHRINE] Weak Cleave native hit: " + exception.Message);
                return false;
            }

            try
            {
                if (!creature.isKilled && creature.brain != null &&
                    creature.brain.instance != null)
                {
                    BrainModuleHitReaction reaction =
                        creature.brain.instance.GetModule<BrainModuleHitReaction>(false);
                    if (reaction != null)
                        reaction.SetStagger(Mathf.Clamp(staggerSeconds, 0.20f, 0.8f));
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SHRINE] Weak Cleave stagger: " + exception.Message);
            }

            CleaveHitBus.Minor(hit);
            if (playIndividualAudio) CleaveV1Cosmetics.PlayMinorCut(hit.position);
            return true;
        }
    }
}

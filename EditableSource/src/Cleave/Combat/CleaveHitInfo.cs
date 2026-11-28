using System;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Carries the exact native hit position, ragdoll part and wrist-aligned
    /// straight slash direction to independent cosmetic subscribers. All coordinates are
    /// sampled on the Unity main thread.
    /// </summary>
    public struct CleaveHitInfo
    {
        public Creature creature;
        public RagdollPart part;
        public Collider collider;
        public Vector3 position;
        public Vector3 outward;
        public Vector3 surfaceLine;
        public float time;
        public bool strong;
        public bool scattered;
        // Cosmetic only: tiny differences between attack variants.
        // Never used for native damage, wound depth or collision.
        public float visualLengthMultiplier;
        public float visualThicknessMultiplier;

        public bool Valid
        {
            get
            {
                // A loose piece has no creature/ragdoll part; only its collider.
                if(!creature && !part)
                    return collider && surfaceLine.sqrMagnitude > 0.5f && outward.sqrMagnitude > 0.5f;
                return creature && part && collider &&
                    creature.gameObject.activeInHierarchy &&
                    surfaceLine.sqrMagnitude > 0.5f &&
                    outward.sqrMagnitude > 0.5f;
            }
        }
    }
}

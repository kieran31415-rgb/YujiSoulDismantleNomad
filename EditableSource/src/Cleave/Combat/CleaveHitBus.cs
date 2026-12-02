using System;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Narrow pub/sub boundary: a cosmetic failure must NEVER interrupt the
    /// original Zandatsu slice or magnetic hand release.
    /// </summary>
    public static class CleaveHitBus
    {
        public static event Action<CleaveHitInfo> MinorLanded;
        public static event Action<CleaveHitInfo> StrongQueued;

        /// <summary>While true, hits announce nothing (no slash line, no burst): SHRINE uses it for a Dismantle
        /// with "Connected Dismantle Visual" off, and for the World Cutting Slash.</summary>
        public static bool Muted;

        public static void Minor(CleaveHitInfo hit)
        {
            if (Muted) return;
            // The cosmetic renderer now constructs one straight line from
            // the ORIGINAL touch point and wrist axis. No expensive
            // per-hit skin baking or collider-ribbon tracing is necessary.
            Dispatch(MinorLanded, hit);
        }

        public static void Strong(CleaveHitInfo hit)
        {
            if (Muted) return;
            Dispatch(StrongQueued, hit);
        }

        private static void Dispatch(Action<CleaveHitInfo> listeners, CleaveHitInfo hit)
        {
            if (listeners == null || !hit.Valid) return;
            foreach (Delegate listener in listeners.GetInvocationList())
            {
                try { ((Action<CleaveHitInfo>)listener)(hit); }
                catch (Exception error)
                {
                    Debug.LogWarning("[Cleave] Optional hit listener failed: " +
                        error.Message);
                }
            }
        }

        public static CleaveHitInfo Create(Creature creature, RagdollPart part,
            Collider collider, Vector3 point, Vector3 normal, Vector3 wristAxis,
            bool strong, bool scattered = false)
        {
            Vector3 outward = normal.sqrMagnitude > 1e-6f
                ? normal.normalized : Vector3.up;
            Vector3 surfaceLine = Vector3.ProjectOnPlane(wristAxis, outward);
            // A palm-up or sideways brush can point the fingers almost
            // directly into the surface. The slash still needs a valid
            // tangent; never reject a real contact solely on hand facing.
            if (surfaceLine.sqrMagnitude < 1e-6f)
                surfaceLine = Vector3.Cross(outward, Vector3.up);
            if (surfaceLine.sqrMagnitude < 1e-6f)
                surfaceLine = Vector3.Cross(outward, Vector3.right);
            surfaceLine.Normalize();

            return new CleaveHitInfo
            {
                creature = creature,
                part = part,
                collider = collider,
                position = point,
                outward = outward,
                surfaceLine = surfaceLine,
                time = ShrineNomad.ShrineFocusTime.Now,
                strong = strong,
                scattered = scattered,
                visualLengthMultiplier = 1f,
                visualThicknessMultiplier = 1f
            };
        }
    }
}

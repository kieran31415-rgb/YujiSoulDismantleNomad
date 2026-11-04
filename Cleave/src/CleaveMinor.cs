using System;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Carries the exact selected ragdoll surface and wrist-driven slash line
    /// to optional, independent wound and visual modules. All coordinates are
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
        // True when native sword impact effects were successfully spawned.
        // A false result keeps the 1.4 surface-wound fallback.
        public bool nativeWoundEffect;
        // Constructed just once per actual strike. Both visible scar and
        // transient flash use this SAME resolved surface.
        public CleaveSkinTrace skinTrace;
        public CleaveSurfaceStroke colliderTrace;

        public bool Valid
        {
            get
            {
                return creature && part && collider &&
                    creature.gameObject.activeInHierarchy &&
                    surfaceLine.sqrMagnitude > 0.5f &&
                    outward.sqrMagnitude > 0.5f;
            }
        }
    }

    /// <summary>
    /// Narrow pub/sub boundary: a cosmetic failure must NEVER interrupt the
    /// original Zandatsu slice or magnetic hand release.
    /// </summary>
    public static class CleaveHitBus
    {
        public static event Action<CleaveHitInfo> MinorLanded;
        public static event Action<CleaveHitInfo> StrongQueued;

        /// <summary>
        /// The authoritative location is resolved BEFORE damage is applied.
        /// Every accepted Minor Cleave then has one path for damage origin,
        /// visible lesion, blood and instant black/white flash.
        /// </summary>
        public static bool TryPrepareMinor(ref CleaveHitInfo hit)
        {
            if (!hit.Valid) return false;
            try
            {
                CleaveSkinTrace skin;
                if (CleaveSkinProjector.TryBuild(hit, 0.28f, out skin) &&
                    skin != null && skin.Valid)
                {
                    hit.skinTrace = skin;
                    hit.position = skin.ContactWorldPosition;
                    hit.outward = skin.ContactNormal;
                    return true;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.4] Skinned wound unavailable: " +
                    error.Message);
            }

            // One shared rigid-part approximation, ONLY if skinning is
            // unsupported by the current NPC outfit/mesh.
            try
            {
                CleaveSurfaceStroke fallback;
                if (CleaveStrokeProjector.TryBuild(hit, 0.28f, out fallback))
                {
                    hit.colliderTrace = fallback;
                    return true;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.4] Fallback wound unavailable: " +
                    error.Message);
            }
            return false;
        }

        public static void Minor(CleaveHitInfo hit)
        {
            // Geometry was already accepted before health damage. Cosmetic
            // handlers cannot alter the hit, no projection can be repeated.
            if (hit.Valid && (hit.skinTrace != null || hit.colliderTrace != null))
                Dispatch(MinorLanded, hit);
        }

        public static void Strong(CleaveHitInfo hit)
        {
            if (!hit.Valid) return;
            // The Zandatsu worker may replace the skinned mesh before the
            // queued Strong slash has finished drawing. Its surface remains
            // a single shared snapshot in the original collider space.
            try
            {
                CleaveSurfaceStroke fallback;
                if (CleaveStrokeProjector.TryBuild(hit, 0.70f, out fallback))
                    hit.colliderTrace = fallback;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.4] Strong slash geometry failed: " +
                    error.Message);
            }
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
            bool strong)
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
                time = Time.time,
                strong = strong
            };
        }
    }

    /// <summary>
    /// Version 1.1: pressure-driven Minor Cleave.
    /// 20%-97.9% = repeated weak slashes (~3.5 per second).
    /// >=98% = one Strong Cleave request via the existing spell bridge.
    /// A full squeeze suppresses minor slashes until a genuine full release,
    /// preventing noisy hits after the user backs off the strong threshold.
    /// Native brain stagger is animation/AI based: no ragdoll force impulse.
    /// </summary>
    public sealed class CleaveMinor
    {
        public float minorPressureThreshold = 0.20f;
        public float strongPressureThreshold = 0.98f;
        public float reenablePressure = 0.12f;
        public float slashIntervalSeconds = 0.285f;
        public float damagePerHit = 3.0f;
        public float staggerSeconds = 0.36f;

        private bool suppressedAfterStrong;
        private float nextHitAt;

        public void Reset()
        {
            nextHitAt = 0f;
            suppressedAfterStrong = false;
        }

        public void ObservePressure(float pressure)
        {
            if (pressure >= strongPressureThreshold)
                suppressedAfterStrong = true;
            if (pressure <= reenablePressure)
            {
                suppressedAfterStrong = false;
                nextHitAt = 0f;
            }
        }

        public bool CanStrike(float pressure)
        {
            return !suppressedAfterStrong &&
                pressure >= minorPressureThreshold &&
                pressure < strongPressureThreshold &&
                Time.time >= nextHitAt;
        }

        public bool TryStrike(Creature creature, RagdollPart part, Collider collider,
            Vector3 position, Vector3 outward, Vector3 wristAxis)
        {
            if (!creature || !part || !collider ||
                !creature.gameObject.activeInHierarchy ||
                creature.isPlayer || creature.isKilled ||
                Time.time < nextHitAt)
                return false;

            CleaveHitInfo hit = CleaveHitBus.Create(creature, part, collider,
                position, outward, wristAxis, false);
            if (!hit.Valid) return false;
            // Reject a hit without a resolvable wound. Previously this would
            // damage the NPC with no corresponding injury or bleeding.
            if (!CleaveHitBus.TryPrepareMinor(ref hit)) return false;

            // Claim the interval before damage/event callbacks. One timer
            // belongs to the spell hand, not to each target or body part.
            nextHitAt = Time.time + Mathf.Clamp(slashIntervalSeconds, 0.18f, 0.75f);

            // Real sword-type hits carry the touched ragdoll part, collider
            // normal, damager direction and material context. The previous
            // simple Damage(float) path never instructed the game to make
            // a natural sword injury. Keep it as a safe fallback.
            try
            {
                if (!CleaveNativeSwordSlash.TrySlash(ref hit, damagePerHit))
                    creature.Damage(Mathf.Max(0.15f, damagePerHit), DamageType.Slash);
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave Minor] Slash damage failed: " +
                    error.Message);
                return false;
            }

            try
            {
                // This existing game module handles genuine stagger/recovery.
                // Repeated hits renew its window without throwing the NPC.
                if (!creature.isKilled && creature.brain != null &&
                    creature.brain.instance != null)
                {
                    BrainModuleHitReaction reaction =
                        creature.brain.instance.GetModule<BrainModuleHitReaction>(false);
                    if (reaction != null)
                        reaction.SetStagger(Mathf.Clamp(staggerSeconds, 0.20f, 0.8f));
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave Minor] Hit-stun unavailable: " +
                    error.Message);
            }

            CleaveHitBus.Minor(hit);
            return true;
        }
    }
}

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

        public static void Minor(CleaveHitInfo hit)
        {
            // The cosmetic renderer now constructs one straight line from
            // the ORIGINAL touch point and wrist axis. No expensive
            // per-hit skin baking or collider-ribbon tracing is necessary.
            Dispatch(MinorLanded, hit);
        }

        public static void Strong(CleaveHitInfo hit)
        {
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
                time = Time.time,
                strong = strong,
                scattered = scattered
            };
        }
    }

    /// <summary>
    /// Version 1.1: pressure-driven Minor Cleave.
    /// 5%-97.9% = repeated weak slashes (4 per second while held on a target).
    /// >=98% = one Strong Cleave request via the existing spell bridge.
    /// A full squeeze suppresses minor slashes until a genuine full release,
    /// preventing noisy hits after the user backs off the strong threshold.
    /// Native brain stagger is animation/AI based: no ragdoll force impulse.
    /// </summary>
    public sealed class CleaveMinor
    {
        public float minorPressureThreshold = 0.05f;
        public float strongPressureThreshold = 0.98f;
        public float reenablePressure = 0.12f;
        public float slashIntervalSeconds = 0.25f;
        public float damagePerHit = 3.0f;
        public float staggerSeconds = 0.36f;
        public float nativeWoundLengthMultiplier = 2.5f;
        public float nativeBleedingSeconds = 1.50f;

        private bool suppressedAfterStrong;
        private bool belowRearmPreviousFrame;
        private float nextHitAt;

        public void Reset()
        {
            nextHitAt = 0f;
            suppressedAfterStrong = false;
            belowRearmPreviousFrame = false;
        }

        public void ObservePressure(float pressure)
        {
            if (pressure >= strongPressureThreshold)
                suppressedAfterStrong = true;
            // IMPORTANT: low-pressure Light Cleave lives at 5%-12%.
            // Rearm only on the downward crossing, otherwise holding at 8%
            // resets nextHitAt each frame and bypasses the 4Hz rate limit.
            bool belowRearm = pressure <= reenablePressure;
            if (belowRearm && !belowRearmPreviousFrame)
            {
                suppressedAfterStrong = false;
                nextHitAt = 0f;
            }
            belowRearmPreviousFrame = belowRearm;
        }

        public bool IsHeld(float pressure)
        {
            return !suppressedAfterStrong &&
                pressure >= minorPressureThreshold &&
                pressure < strongPressureThreshold;
        }

        public bool CanStrike(float pressure)
        {
            return IsHeld(pressure) && Time.time >= nextHitAt;
        }

        public bool TryStrike(Creature creature, RagdollPart part, Collider collider,
            Vector3 position, Vector3 outward, Vector3 wristAxis,
            bool scattered = false)
        {
            if (!creature || !part || !collider ||
                !creature.gameObject.activeInHierarchy ||
                creature.isPlayer || creature.isKilled ||
                Time.time < nextHitAt)
                return false;

            CleaveHitInfo hit = CleaveHitBus.Create(creature, part, collider,
                position, outward, wristAxis, false, scattered);
            if (!hit.Valid) return false;
            // Claim the interval before the native hit attempt. If Quest has
            // no suitable sword material/effect, do NOT fabricate damage or
            // a red wound instead. Avoid retrying failures every frame.
            nextHitAt = Time.time + Mathf.Clamp(slashIntervalSeconds, 0.18f, 0.75f);

            // No generic-health-damage fallback, no drawn red scar, no
            // artificial bleeding. Only the game's actual sword-type hit.
            try
            {
                if (!CleaveNativeSwordSlash.TrySlash(ref hit, damagePerHit,
                    nativeWoundLengthMultiplier, nativeBleedingSeconds))
                    return false;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave Minor] Native slash failed: " +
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
            CleaveV1Cosmetics.PlayMinorCut(hit.position);
            return true;
        }
    }
}

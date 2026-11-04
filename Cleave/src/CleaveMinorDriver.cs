using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    // v1.1: independently switchable minor-cut damage and refreshing hit-stun.
    // No mesh severing, no ragdoll impulses, no changes to the magnetic follower.
    public sealed class CleaveMinorDriver : MonoBehaviour
    {
        public float startPressure = 0.20f;
        public float strongPressure = 0.98f;
        public float cutsPerSecond = 3.5f;
        public float damagePerCut = 4f;
        public float staggerDuration = 0.30f;
        public float staggerAnimationSpeed = 0.32f;

        private float nextCutTime;
        private bool needsRelease;
        private readonly Dictionary<Animator, StunState> stunned =
            new Dictionary<Animator, StunState>();
        private readonly List<Animator> expired = new List<Animator>();
        private bool loggedDamageFailure;

        private struct StunState
        {
            public float originalSpeed;
            public float expiresAt;
        }

        // The spell owns contact validity; this component owns only minor cuts.
        public void Tick(Creature target, RagdollPart part, Collider collider,
            Vector3 contactPoint, Vector3 outward, Vector3 wristAxis,
            float pressure, bool strongWasAttempted)
        {
            RestoreExpired();
            if (strongWasAttempted || pressure >= strongPressure)
            {
                needsRelease = true;
                return;
            }
            if (pressure < startPressure)
            {
                needsRelease = false;
                nextCutTime = 0f;
                return;
            }
            if (needsRelease || !target || !part || !collider ||
                target.isPlayer || !target.gameObject.activeInHierarchy)
                return;
            if (Time.time < nextCutTime) return;

            nextCutTime = Time.time + 1f / Mathf.Clamp(cutsPerSecond, 1f, 8f);
            if (!ApplySlashDamage(target, damagePerCut)) return;
            ApplyStun(target);
            CleaveMinorEvents.Raise(target, part, collider, contactPoint,
                outward, wristAxis);
        }

        // Damage is applied via the game's actual CollisionInstance/DamageStruct
        // API, not by setting health or spawning a decorative fake wound.
        // Reflection permits API variants across PC compile refs and Nomad.
        private bool ApplySlashDamage(Creature creature, float amount)
        {
            try
            {
                Type damageType = typeof(Creature).Assembly.GetType(
                    "ThunderRoad.DamageStruct", false);
                Type collisionType = typeof(Creature).Assembly.GetType(
                    "ThunderRoad.CollisionInstance", false);
                Type damageEnum = typeof(Creature).Assembly.GetType(
                    "ThunderRoad.DamageType", false);
                if (damageType == null || collisionType == null ||
                    damageEnum == null) return Fail("Damage API types missing");

                object slash = Enum.Parse(damageEnum, "Slash", true);
                object damage = null;
                foreach (ConstructorInfo ctor in damageType.GetConstructors())
                {
                    ParameterInfo[] ps = ctor.GetParameters();
                    if (ps.Length < 2 || ps[0].ParameterType != damageEnum ||
                        ps[1].ParameterType != typeof(float)) continue;
                    object[] args = Defaults(ps);
                    args[0] = slash;
                    args[1] = amount;
                    damage = ctor.Invoke(args);
                    break;
                }
                if (damage == null) return Fail("DamageStruct constructor missing");

                object collision = null;
                foreach (ConstructorInfo ctor in collisionType.GetConstructors())
                {
                    ParameterInfo[] ps = ctor.GetParameters();
                    if (ps.Length == 0 || ps[0].ParameterType != damageType) continue;
                    object[] args = Defaults(ps);
                    args[0] = damage;
                    collision = ctor.Invoke(args);
                    break;
                }
                if (collision == null) return Fail("CollisionInstance constructor missing");

                MethodInfo apply = typeof(Creature).GetMethod("Damage",
                    BindingFlags.Public | BindingFlags.Instance, null,
                    new Type[] { collisionType }, null);
                if (apply == null) return Fail("Creature.Damage(CollisionInstance) missing");
                apply.Invoke(creature, new object[] { collision });
                return true;
            }
            catch (Exception e) { return Fail(e.GetBaseException().Message); }
        }

        private static object[] Defaults(ParameterInfo[] ps)
        {
            object[] result = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++)
                result[i] = ps[i].HasDefaultValue ? ps[i].DefaultValue :
                    (ps[i].ParameterType.IsValueType ?
                        Activator.CreateInstance(ps[i].ParameterType) : null);
            return result;
        }

        private bool Fail(string message)
        {
            if (!loggedDamageFailure)
            {
                loggedDamageFailure = true;
                Debug.LogWarning("[Cleave v1.1] Minor damage unavailable: " + message);
            }
            return false;
        }

        private void ApplyStun(Creature creature)
        {
            // A reversible animation slowdown, not a physics force or a
            // permanent ragdoll. Refreshes with every successful minor hit.
            Animator animator = creature.GetComponentInChildren<Animator>();
            if (!animator) return;
            StunState state;
            if (!stunned.TryGetValue(animator, out state))
                state.originalSpeed = animator.speed;
            state.expiresAt = Time.time + Mathf.Clamp(staggerDuration, 0.10f, 0.60f);
            stunned[animator] = state;
            animator.speed = Mathf.Min(animator.speed,
                Mathf.Clamp(staggerAnimationSpeed, 0.10f, 0.95f));
        }

        private void RestoreExpired()
        {
            expired.Clear();
            foreach (KeyValuePair<Animator, StunState> entry in stunned)
            {
                if (!entry.Key || Time.time >= entry.Value.expiresAt)
                {
                    if (entry.Key) entry.Key.speed = entry.Value.originalSpeed;
                    expired.Add(entry.Key);
                }
            }
            foreach (Animator key in expired) stunned.Remove(key);
        }

        private void OnDisable() { RestoreAll(); }
        private void OnDestroy() { RestoreAll(); }
        private void RestoreAll()
        {
            foreach (KeyValuePair<Animator, StunState> entry in stunned)
                if (entry.Key) entry.Key.speed = entry.Value.originalSpeed;
            stunned.Clear();
        }
    }

    // Separate, optional consumers (blood and visual effects) can subscribe
    // without modifying the damage/trigger implementation.
    public static class CleaveMinorEvents
    {
        public static event Action<Creature, RagdollPart, Collider,
            Vector3, Vector3, Vector3> OnMinorCut;

        public static void Raise(Creature creature, RagdollPart part,
            Collider collider, Vector3 point, Vector3 normal, Vector3 axis)
        {
            var handlers = OnMinorCut;
            if (handlers == null) return;
            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<Creature, RagdollPart, Collider,
                        Vector3, Vector3, Vector3>)callback)(
                        creature, part, collider, point, normal, axis);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Cleave v1.1] Cosmetic callback: " + e.Message);
                }
            }
        }
    }
}

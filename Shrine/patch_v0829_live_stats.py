from pathlib import Path
root=Path('Shrine/src/src')
def change(path,old,new):
    p=root/path; s=p.read_text()
    assert s.count(old)==1,(path,old[:65],s.count(old))
    p.write_text(s.replace(old,new,1))

# Restore original light swing values; retain body-relative hand-only detector.
change('Dismantle/Combat/ShrineDismantleSpell.cs',
       'private const float StrongSwingSpeed = 1.55f;',
       'private const float StrongSwingSpeed = 0.90f;')
change('Dismantle/Combat/ShrineDismantleSpell.cs',
       'private const float StrongSwingTravel = 0.13f;',
       'private const float StrongSwingTravel = 0.085f;')
# World hand movement gate cannot be higher than requested threshold.
change('Dismantle/Combat/ShrineDismantleSpell.cs',
       'bool coherentHandSwing = physicalSpeed >= 1.15f &&',
       'bool coherentHandSwing = physicalSpeed >= 0.90f &&')

# Changing CreatureData alone (v0.8.28) does not refresh the live locomotion.
change('Shared/ShrineFallenStats.cs',
       '        private bool applied;\n',
       '''        private bool applied;
        private Locomotion liveLocomotion;
        private float liveForward, liveBackward, liveStrafe, liveRun, liveCrouch, liveAir;
        private ShrineFallenPunchImpulse leftImpulse, rightImpulse;
''')
change('Shared/ShrineFallenStats.cs',
       '            if (applied && creature == owner && creature.data == data) return;',
       '''            if (applied && creature == owner && creature.data == data)
            {
                EnsureLiveComponents(creature);
                return;
            }''')
change('Shared/ShrineFallenStats.cs',
       '''                    if (result.tiers[i] != null)
                        result.tiers[i].damageMultiplier *= StrikeScale;''',
       '''                    // Keep punch health damage vanilla. Strike strength
                    // is delivered as physical knockback by the live fist hook.''')
change('Shared/ShrineFallenStats.cs',
       '''            applied = true;
            Debug.Log("[SHRINE] Fallen 20-finger power: movement x1.75, physics-force ceiling x200, punch descriptor x7.5");''',
       '''            applied = true;
            EnsureLiveComponents(creature);
            Debug.Log("[SHRINE] Fallen x1.75 live movement, x200 lift, x7.5 punch knockback target");''')
change('Shared/ShrineFallenStats.cs',
       '''        internal void Reset()
        {
            if (!applied || data == null)''',
       '''        private void EnsureLiveComponents(Creature creature)
        {
            if (!creature || !applied) return;
            Locomotion current = creature.locomotion;
            if (current && current != liveLocomotion)
            {
                RestoreLive();
                liveLocomotion = current;
                liveForward = current.forwardSpeed;
                liveBackward = current.backwardSpeed;
                liveStrafe = current.strafeSpeed;
                liveRun = current.runSpeedAdd;
                liveCrouch = current.crouchSpeed;
                liveAir = current.horizontalAirSpeed;
                current.forwardSpeed = liveForward * MoveScale;
                current.backwardSpeed = liveBackward * MoveScale;
                current.strafeSpeed = liveStrafe * MoveScale;
                current.runSpeedAdd = liveRun * MoveScale;
                current.crouchSpeed = liveCrouch * MoveScale;
                current.horizontalAirSpeed = liveAir * MoveScale;
                Debug.Log("[SHRINE] Scaled live Locomotion on Fallen activation.");
            }
            if (!leftImpulse && creature.handLeft)
            {
                leftImpulse = creature.handLeft.gameObject.AddComponent<ShrineFallenPunchImpulse>();
                leftImpulse.Bind(creature, creature.handLeft);
            }
            if (!rightImpulse && creature.handRight)
            {
                rightImpulse = creature.handRight.gameObject.AddComponent<ShrineFallenPunchImpulse>();
                rightImpulse.Bind(creature, creature.handRight);
            }
        }

        private void RestoreLive()
        {
            if (leftImpulse) { leftImpulse.Disable(); UnityEngine.Object.Destroy(leftImpulse); }
            if (rightImpulse) { rightImpulse.Disable(); UnityEngine.Object.Destroy(rightImpulse); }
            leftImpulse = null;
            rightImpulse = null;
            if (liveLocomotion)
            {
                liveLocomotion.forwardSpeed = liveForward;
                liveLocomotion.backwardSpeed = liveBackward;
                liveLocomotion.strafeSpeed = liveStrafe;
                liveLocomotion.runSpeedAdd = liveRun;
                liveLocomotion.crouchSpeed = liveCrouch;
                liveLocomotion.horizontalAirSpeed = liveAir;
            }
            liveLocomotion = null;
        }

        internal void Reset()
        {
            RestoreLive();
            if (!applied || data == null)''')

(root/'Shared/ShrineFallenPunchImpulse.cs').write_text(r'''using System;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>Physical knockback instead of damage amplification.
    /// A punch event arms a short window. Only real fist/NPC proximity
    /// during that window permits one 7.5x-target launch.</summary>
    internal sealed class ShrineFallenPunchImpulse : MonoBehaviour
    {
        private const float LaunchSpeed = 15f; // approximate 2m/s normal * 7.5
        private const float MinimumPunch = 0.95f;
        private readonly Collider[] hits = new Collider[24];
        private Creature player;
        private RagdollHand hand;
        private Vector3 swing;
        private float windowEnd, cooldownEnd;
        private bool alreadyHit;
        private Creature pending;
        private Vector3 impulse;
        private int retry;

        internal void Bind(Creature creature, RagdollHand ragdollHand)
        {
            Disable();
            player = creature;
            hand = ragdollHand;
            if (hand) hand.OnPunchStartEvent += OnPunch;
            enabled = true;
        }

        internal void Disable()
        {
            if (hand) hand.OnPunchStartEvent -= OnPunch;
            player = null;
            hand = null;
            windowEnd = 0f;
            pending = null;
            retry = 0;
            enabled = false;
        }
        private void OnDestroy() { Disable(); }

        private void OnPunch(RagdollHand source, Vector3 velocity)
        {
            if (!player || !hand || source != hand || hand.grabbedHandle ||
                velocity.sqrMagnitude < MinimumPunch * MinimumPunch) return;
            swing = velocity;
            windowEnd = Time.time + 0.23f;
            alreadyHit = false;
        }

        private void FixedUpdate()
        {
            if (pending && retry > 0)
            {
                if (ApplyImpulse(pending, impulse)) retry = 0;
                else retry--;
                if (retry <= 0) pending = null;
            }
            if (!player || !hand || alreadyHit || Time.time > windowEnd ||
                Time.time < cooldownEnd || hand.grabbedHandle) return;

            int count = Physics.OverlapSphereNonAlloc(hand.transform.position,
                0.18f, hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = hits[i];
                if (!col) continue;
                RagdollPart part = col.GetComponentInParent<RagdollPart>();
                if (part && TryPunch(part)) return;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision == null || !collision.collider || !player || !hand ||
                alreadyHit || Time.time > windowEnd || Time.time < cooldownEnd) return;
            RagdollPart part = collision.collider.GetComponentInParent<RagdollPart>();
            if (part) TryPunch(part);
        }

        private bool TryPunch(RagdollPart part)
        {
            if (!part || !part.ragdoll || !part.ragdoll.creature ||
                alreadyHit || !player || !hand || hand.grabbedHandle) return false;
            Creature enemy = part.ragdoll.creature;
            if (!enemy || enemy == player || enemy.isPlayer || enemy.isKilled ||
                !enemy.gameObject.activeInHierarchy) return false;

            Vector3 towards = enemy.transform.position - hand.transform.position;
            Vector3 direction = swing;
            towards.y = 0f;
            direction.y = 0f;
            if (towards.sqrMagnitude < .01f || direction.sqrMagnitude < .01f)
                return false;
            towards.Normalize();
            direction.Normalize();
            if (Vector3.Dot(direction, towards) < .10f) return false;
            alreadyHit = true;
            cooldownEnd = Time.time + 0.20f;
            impulse = (direction + towards * .4f + Vector3.up * .27f).normalized * LaunchSpeed;
            pending = enemy;
            retry = 3; // wait up to three FixedUpdates for ragdoll transition
            TryDestabilize(enemy.ragdoll);
            return true;
        }

        private static void TryDestabilize(Ragdoll ragdoll)
        {
            if (!ragdoll || ragdoll.state == Ragdoll.State.Destabilized ||
                ragdoll.state == Ragdoll.State.Inert) return;
            try
            {
                foreach (MethodInfo method in ragdoll.GetType().GetMethods(
                    BindingFlags.Public | BindingFlags.Instance))
                {
                    if (method.Name != "SetState") continue;
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length < 1 || parameters.Length > 3 ||
                        parameters[0].ParameterType != typeof(Ragdoll.State)) continue;
                    object[] args = new object[parameters.Length];
                    args[0] = Ragdoll.State.Destabilized;
                    bool supported = true;
                    for (int i = 1; i < parameters.Length; i++)
                    {
                        if (parameters[i].ParameterType == typeof(bool))
                            args[i] = parameters[i].HasDefaultValue ? parameters[i].DefaultValue : (object)true;
                        else { supported = false; break; }
                    }
                    if (!supported) continue;
                    method.Invoke(ragdoll, args);
                    break;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[SHRINE] Destabilize unavailable: " + error.Message);
            }
        }

        private static bool ApplyImpulse(Creature enemy, Vector3 change)
        {
            if (!enemy || enemy.isKilled) return true;
            Rigidbody rigidbody = null;
            if (enemy.ragdoll && enemy.ragdoll.rootPart &&
                enemy.ragdoll.rootPart.physicBody != null)
            {
                Rigidbody r = enemy.ragdoll.rootPart.physicBody.rigidBody;
                if (r && !r.isKinematic) rigidbody = r;
            }
            if (!rigidbody && enemy.locomotion)
            {
                Rigidbody r = enemy.locomotion.GetComponent<Rigidbody>();
                if (r && !r.isKinematic) rigidbody = r;
            }
            if (!rigidbody) return false;
            rigidbody.AddForce(change, ForceMode.VelocityChange);
            return true;
        }
    }
}
''')
print("v0.8.29 patch complete")

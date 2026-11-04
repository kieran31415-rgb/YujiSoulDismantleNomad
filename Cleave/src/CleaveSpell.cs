using System;
using ThunderRoad;
using UnityEngine;
using Zandatsu;

namespace CleaveNomad
{
    /// <summary>
    /// v0.4: spell selection enables soft contact adhesion (never charge-to-adhere).
    /// Full pressure may cut ONLY with settled adhesion or an actual NPC grab.
    /// Keeps the proven v0.3 arbitrary-mesh cutting path and wrist-cut orientation.
    /// </summary>
    public sealed class CleaveSpell : SpellCastCharge
    {
        public float fullPressureThreshold = 0.90f;
        public float rearmPressureThreshold = 0.65f;
        public float minFullCutInterval = 0.45f;

        // The palm can be a few centimetres outside the capsule collider while
        // visually touching skinned flesh/armour. All values are in metres.
        public float searchRadius = 0.19f;
        public float attachDistance = 0.11f;
        public float releaseDistance = 0.18f;
        public float surfaceGap = 0.018f;
        public float surfaceScanInterval = 0.025f;
        public float maximumContactAge = 0.11f;
        public float minimumFacing = 0.28f;
        public float adhesionSealDistance = 0.072f;
        public float adhesionSettleSeconds = 0.075f;

        // Stronger than the unnoticeable v0.3 force, but positional correction
        // is explicitly clamped and can NEVER outpull an escaping controller.
        public float adhesionNormalSpring = 340f;
        public float adhesionTangentSpring = 65f;
        public float adhesionDamping = 14f;
        public float adhesionMaximumForce = 85f;
        public float palmFlattenTorque = 4.0f;
        public float maximumPositionNudge = 0.005f;
        public float maxControllerPalmOffset = 0.09f;

        // Blends the built-in GrappleLimb pose (without creating a grab).
        public string adhesiveHandPoseId = "GrappleLimb";
        public float limbCurl = 0.50f;
        public float flatCurl = 0.26f;
        public float maximumCurl = 0.68f;

        private struct SurfaceContact
        {
            public Creature creature;
            public RagdollPart part;
            public Collider collider;
            public Rigidbody body;
            public Vector3 position;
            public Vector3 outward;
            public float distance;
            public float score;
        }

        private readonly Collider[] candidates = new Collider[96];
        private SurfaceContact contact;
        private bool hasContact;
        private bool armed = true;
        private float lastSeen;
        private float nextScan;
        private float nextFullCut;
        private float blockedUntil;

        private RagdollHand activeHand;
        private CleavePalmFollower follower;
        private bool axesCalibrated;
        private Vector3 localPalmOffset;
        private Vector3 localPalmInward;
        private Vector3 localWristToFingers;

        // Spell selection is sufficient for contact and adhesion.
        // Deliberately do not invoke SpellCastCharge.Fire/UpdateCaster:
        // those launch charge VFX, hand poses, haptics and charge state.
        // Trigger pressure is read directly from useAxis exclusively for cuts.
        public override void Fire(bool active) { }
        public override void FireAxis(float axis) { }

        public override void UpdateCaster()
        {
            try { Tick(); }
            catch (Exception exception)
            {
                DropContact();
                blockedUntil = Time.time + 2f;
                Debug.LogError("[Cleave v0.4] Contact logic paused after error: " + exception);
            }
        }

        private void Tick()
        {
            if (Time.time < blockedUntil || spellCaster == null) return;
            RagdollHand hand = spellCaster.ragdollHand;
            if (hand == null || hand.palmCollider == null || hand.playerHand == null ||
                hand.playerHand.controlHand == null)
            {
                DropContact();
                return;
            }

            if (activeHand != hand)
            {
                DropContact();
                if (follower) UnityEngine.Object.Destroy(follower);
                follower = null;
                activeHand = hand;
                axesCalibrated = false;
            }

            // Learn the rigid-body-to-tracked-controller orientation when free.
            // During adhesion the tracked controller, not the visually adjusted
            // ragdoll hand, determines wrist rotation and cutting orientation.
            if (!hasContact || !axesCalibrated)
            {
                Quaternion inverse = Quaternion.Inverse(hand.playerHand.transform.rotation);
                localPalmOffset = hand.playerHand.transform.InverseTransformPoint(hand.palmCollider.bounds.center);
                localPalmInward = inverse * hand.PalmDir;
                localWristToFingers = inverse * hand.PointDir;
                axesCalibrated = localPalmInward.sqrMagnitude > 0.5f &&
                                 localWristToFingers.sqrMagnitude > 0.5f;
            }

            Vector3 palm = axesCalibrated
                ? hand.playerHand.transform.TransformPoint(localPalmOffset)
                : hand.palmCollider.bounds.center;
            Vector3 inward = axesCalibrated
                ? hand.playerHand.transform.TransformDirection(localPalmInward)
                : hand.PalmDir;
            Vector3 fingerAxis = axesCalibrated
                ? hand.playerHand.transform.TransformDirection(localWristToFingers)
                : hand.PointDir;
            if (inward.sqrMagnitude < 0.5f || fingerAxis.sqrMagnitude < 0.5f) return;
            inward.Normalize();
            fingerAxis.Normalize();

            if (Time.time >= nextScan)
            {
                nextScan = Time.time + Mathf.Max(0.015f, surfaceScanInterval);
                SurfaceContact found;
                if (FindSurface(palm, inward, out found))
                {
                    bool different = !hasContact || contact.creature != found.creature;
                    contact = found;
                    hasContact = true;
                    lastSeen = Time.time;
                    EnsureFollower(hand);
                    if (follower != null)
                    {
                        if (hand.grabbedHandle)
                            follower.Release(); // existing native grabbing owns pose/physics
                        else
                            follower.SetSurface(hand, found.creature, found.collider,
                                found.body, found.position, found.outward, localPalmOffset,
                                releaseDistance, surfaceGap, adhesionNormalSpring,
                                adhesionTangentSpring, adhesionDamping,
                                adhesionMaximumForce, palmFlattenTorque,
                                maximumPositionNudge, maxControllerPalmOffset,
                                adhesionSettleSeconds, adhesiveHandPoseId,
                                limbCurl, flatCurl, maximumCurl);
                    }
                    if (different)
                        Debug.Log("[Cleave v0.4] Open palm on NPC collider: " + found.part.name);
                }
                else if (hasContact && Time.time - lastSeen > Mathf.Max(0.06f, maximumContactAge))
                {
                    DropContact();
                }
            }

            float pressure = Mathf.Clamp01(hand.playerHand.controlHand.useAxis);
            if (pressure <= rearmPressureThreshold) armed = true;
            if (!armed || pressure < fullPressureThreshold) return;
            armed = false;  // Every squeeze is one attempt, including a miss.
            if (Time.time < nextFullCut) return;

            RagdollPart grabbedPart = GrabbedNpcPart(hand);
            bool actualGrab = grabbedPart != null;
            bool adhered = !actualGrab && hasContact && follower != null &&
                follower.IsAdhered &&
                contact.distance <= Mathf.Max(0.025f, adhesionSealDistance) &&
                Time.time - lastSeen <= Mathf.Max(0.06f, maximumContactAge);
            if (!actualGrab && !adhered) return;  // no hover-to-cut

            SurfaceContact cut = contact;
            if (actualGrab && (!hasContact || cut.creature != grabbedPart.ragdoll.creature))
            {
                if (!GrabContact(grabbedPart, palm, inward, out cut)) return;
            }
            if (!cut.creature || !cut.creature.gameObject.activeInHierarchy ||
                !cut.part || !cut.collider) return;
            if (!actualGrab && Vector3.Distance(palm, cut.position) > adhesionSealDistance + 0.02f)
                return;

            // The exact Zandatsu bridge and tracked wrist orientation that
            // the user confirmed in v0.3 are unchanged.
            bool queued = ZandatsuScript.TryCleave(cut.creature, cut.part,
                cut.position, fingerAxis, cut.outward);
            if (queued)
            {
                nextFullCut = Time.time + Mathf.Max(0.25f, minFullCutInterval);
                Debug.Log("[Cleave v0.4] Mesh cut queued via " +
                    (actualGrab ? "native NPC grab: " : "adhesion: ") + cut.part.name);
                // Slicing may replace the target's rigidbodies/colliders.
                // Never keep pulling a body that is being divided.
                DropContact();
                nextScan = Time.time + 0.25f;
            }
        }

        /// <summary>
        /// Find a body surface, not a grab handle. ClosestPoint works with the
        /// limb/torso/head physics colliders and does not depend on raycast
        /// intersections from a guessed start point (the v0.2 neck-only bug).
        /// </summary>
        private bool FindSurface(Vector3 palm, Vector3 inward, out SurfaceContact best)
        {
            best = default(SurfaceContact);
            float bestScore = float.MaxValue;
            int count = Physics.OverlapSphereNonAlloc(palm, Mathf.Max(0.12f, searchRadius),
                candidates, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = candidates[i];
                candidates[i] = null;
                if (!collider || !collider.enabled || collider.isTrigger ||
                    (activeHand && collider == activeHand.palmCollider)) continue;

                RagdollPart part = collider.GetComponentInParent<RagdollPart>();
                if (!part || !part.ragdoll) continue;
                Creature creature = part.ragdoll.creature;
                if (!creature || creature.isPlayer || !creature.gameObject.activeInHierarchy)
                    continue;

                Vector3 point = collider.ClosestPoint(palm);
                Vector3 outward = palm - point;
                float distance = outward.magnitude;
                if (distance < 0.003f)
                {
                    // Palm is just inside a capsule, often while close to
                    // skinned clothing. Raycast is a fallback, never mandatory.
                    RaycastHit hit;
                    Ray fromOutside = new Ray(palm - inward * 0.22f, inward);
                    if (collider.Raycast(fromOutside, out hit, 0.46f))
                    {
                        point = hit.point;
                        outward = hit.normal;
                        distance = Vector3.Distance(palm, point);
                    }
                    else
                    {
                        outward = palm - collider.bounds.center;
                        if (outward.sqrMagnitude < 0.0001f) outward = -inward;
                        outward.Normalize();
                        point = palm - outward * 0.009f;
                        distance = 0.009f;
                    }
                }
                else outward /= distance;

                if (distance > Mathf.Max(0.045f, attachDistance)) continue;
                if (outward.sqrMagnitude < 0.5f) continue;
                outward.Normalize();
                float facing = Vector3.Dot(inward, -outward);
                if (facing < minimumFacing) continue;

                // Prefer an existing contact by a very small margin to reduce
                // neck/torso collider flicker as the palm slides over the skin.
                float score = distance + (1f - facing) * 0.023f;
                if (hasContact && creature == contact.creature)
                    score -= 0.008f;
                if (score >= bestScore) continue;

                Rigidbody body = collider.attachedRigidbody;
                if (!body && part.physicBody != null)
                    body = part.physicBody.rigidBody;

                best = new SurfaceContact
                {
                    creature = creature,
                    part = part,
                    collider = collider,
                    body = body,
                    position = point,
                    outward = outward,
                    distance = distance,
                    score = score
                };
                bestScore = score;
            }
            return bestScore < float.MaxValue;
        }

        private static RagdollPart GrabbedNpcPart(RagdollHand hand)
        {
            if (!hand || !hand.grabbedHandle) return null;
            Handle handle = hand.grabbedHandle;
            HandleRagdoll ragdollHandle = handle as HandleRagdoll;
            if (!ragdollHandle) ragdollHandle = handle.GetComponentInParent<HandleRagdoll>();
            RagdollPart part = ragdollHandle ? ragdollHandle.ragdollPart
                : handle.GetComponentInParent<RagdollPart>();
            if (!part || !part.ragdoll || !part.ragdoll.creature ||
                part.ragdoll.creature.isPlayer ||
                !part.ragdoll.creature.gameObject.activeInHierarchy) return null;
            return part;
        }

        // The hand may be inside a grab collider that fails FindSurface's
        // open-palm-facing test. A confirmed native NPC grab is a separate
        // legitimate contact, not a free-distance cut.
        private static bool GrabContact(RagdollPart part, Vector3 palm,
            Vector3 inward, out SurfaceContact result)
        {
            result = default(SurfaceContact);
            if (!part || !part.ragdoll || !part.ragdoll.creature) return false;
            Collider[] colliders = part.GetComponentsInChildren<Collider>();
            float shortest = 0.24f;
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                if (!collider || !collider.enabled || collider.isTrigger) continue;
                Vector3 surface = collider.ClosestPoint(palm);
                Vector3 outward = palm - surface;
                float distance = outward.magnitude;
                if (distance > shortest) continue;
                if (distance < 0.005f) outward = -inward;
                else outward /= distance;
                if (outward.sqrMagnitude < 0.5f) outward = -inward;
                result = new SurfaceContact
                {
                    creature = part.ragdoll.creature,
                    part = part,
                    collider = collider,
                    body = collider.attachedRigidbody,
                    position = surface,
                    outward = outward.normalized,
                    distance = distance
                };
                shortest = distance;
            }
            return result.creature != null;
        }

        private void EnsureFollower(RagdollHand hand)
        {
            if (follower != null) return;
            // One lightweight fixed-timestep component, never a hard joint.
            follower = hand.gameObject.AddComponent<CleavePalmFollower>();
        }

        private void DropContact()
        {
            if (follower) follower.Release();
            hasContact = false;
            contact = default(SurfaceContact);
            lastSeen = 0f;
        }

        public override void Unload()
        {
            DropContact();
            if (follower) UnityEngine.Object.Destroy(follower);
            follower = null;
            activeHand = null;
            axesCalibrated = false;
            armed = true;
            nextScan = 0f;
            nextFullCut = 0f;
            blockedUntil = 0f;
            base.Unload();
        }
    }

    /// <summary>
    /// A low-force, position-only palm follower. It biases the PHYSICAL game
    /// hand towards the local NPC contact patch; it never changes the tracked
    /// controller position, teleports a hand, creates a grab or locks rotation.
    /// A tiny normal-alignment torque encourages flatness while leaving the
    /// wrist's roll (the cutting angle) entirely unconstrained.
    /// </summary>
    public sealed class CleavePalmFollower : MonoBehaviour
    {
        private RagdollHand hand;
        private Creature target;
        private Rigidbody targetBody;
        private Rigidbody handBody;
        private Vector3 bodyLocalPoint;
        private Vector3 bodyLocalNormal;
        private Vector3 trackedPalmOffset;
        private float releaseDistance, surfaceGap;
        private float normalSpring, tangentSpring, damping, maximumForce, flattenTorque;
        private float lastContactRefresh;
        private bool active;

        public void SetSurface(RagdollHand sourceHand, Creature creature, Rigidbody body,
            Vector3 point, Vector3 normal, Vector3 controllerPalmLocalOffset,
            float release, float gap, float normalK, float tangentK, float damper,
            float maxForce, float alignTorque)
        {
            if (!sourceHand || !creature || !body)
            {
                Release();
                return;
            }

            Rigidbody physical = sourceHand.physicBody != null
                ? sourceHand.physicBody.rigidBody : null;
            if (!physical || physical.isKinematic || body == physical)
            {
                Release();
                return;
            }

            hand = sourceHand;
            target = creature;
            handBody = physical;
            targetBody = body;
            bodyLocalPoint = body.transform.InverseTransformPoint(point);
            bodyLocalNormal = body.transform.InverseTransformDirection(normal).normalized;
            trackedPalmOffset = controllerPalmLocalOffset;
            releaseDistance = Mathf.Max(0.10f, release);
            surfaceGap = Mathf.Max(0.006f, gap);
            normalSpring = Mathf.Max(0f, normalK);
            tangentSpring = Mathf.Max(0f, tangentK);
            damping = Mathf.Max(0f, damper);
            maximumForce = Mathf.Clamp(maxForce, 0f, 40f);
            flattenTorque = Mathf.Clamp(alignTorque, 0f, 5f);
            lastContactRefresh = Time.time;
            active = true;
        }

        private void FixedUpdate()
        {
            if (!active) return;
            if (!hand || !hand.playerHand || !hand.palmCollider ||
                !handBody || handBody.isKinematic || !targetBody ||
                !target || !target.gameObject.activeInHierarchy ||
                Time.time - lastContactRefresh > 0.15f)
            {
                Release();
                return;
            }

            Vector3 surface = targetBody.transform.TransformPoint(bodyLocalPoint);
            Vector3 outward = targetBody.transform.TransformDirection(bodyLocalNormal).normalized;
            Vector3 trackedPalm = hand.playerHand.transform.TransformPoint(trackedPalmOffset);
            Vector3 physicalPalm = hand.palmCollider.bounds.center;
            // Pulling the physical controller away wins immediately. An
            // attracted virtual hand cannot keep itself stuck to an NPC.
            if (Vector3.Distance(trackedPalm, surface) > releaseDistance ||
                Vector3.Distance(physicalPalm, surface) > releaseDistance)
            {
                Release();
                return;
            }

            Vector3 delta = surface + outward * surfaceGap - physicalPalm;
            Vector3 normalDelta = Vector3.Project(delta, outward);
            Vector3 tangentDelta = delta - normalDelta;
            Vector3 relativeVelocity = targetBody.GetPointVelocity(surface) -
                                       handBody.GetPointVelocity(physicalPalm);

            // Most adhesion is perpendicular to the skin. Weak tangent motion
            // lets the hand travel with the NPC without pinning it in place.
            Vector3 force = normalDelta * normalSpring +
                            tangentDelta * tangentSpring +
                            relativeVelocity * damping;
            force = Vector3.ClampMagnitude(force, maximumForce);
            handBody.AddForce(force, ForceMode.Force);

            if (flattenTorque > 0f)
            {
                Vector3 actual = hand.PalmDir;
                if (actual.sqrMagnitude > 0.5f)
                {
                    actual.Normalize();
                    float facing = Vector3.Dot(actual, -outward);
                    if (facing > 0.2f)
                    {
                        // Cross product has zero component around the palm
                        // normal: wrist twist remains entirely free.
                        Vector3 correction = Vector3.Cross(actual, -outward);
                        handBody.AddTorque(Vector3.ClampMagnitude(
                            correction * flattenTorque, 1.5f), ForceMode.Acceleration);
                    }
                }
            }
        }

        public void Release()
        {
            active = false;
            hand = null;
            target = null;
            handBody = null;
            targetBody = null;
        }

        private void OnDisable() { Release(); }
        private void OnDestroy() { Release(); }
    }
}

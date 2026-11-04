using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using Zandatsu;

namespace CleaveNomad
{
    /// <summary>
    /// v0.5: selected-spell, contact-only adhesion without NPC push impulses.
    /// Collisionless hand-to-target contact runs separately from native grabs.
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
        public float searchRadius = 0.23f;
        public float attachDistance = 0.11f;
        // Pre-arm ignore-collision before the physical palm impacts an NPC.
        // Hovering inside this radius does NOT enable cutting.
        public float collisionArmDistance = 0.155f;
        public float releaseDistance = 0.21f;
        public float surfaceGap = 0.014f;
        public float surfaceScanInterval = 0.025f;
        public float maximumContactAge = 0.11f;
        public float minimumFacing = 0.28f;
        public float adhesionSealDistance = 0.072f;
        public float adhesionSettleSeconds = 0.075f;

        // v0.5: no hand force or torque against the NPC. A tiny controller-
        // bounded MovePosition/MoveRotation only follows the moving surface.
        public float maximumPositionNudge = 0.0032f;
        public float maxControllerPalmOffset = 0.07f;
        public float maximumPalmAlignDegrees = 1.45f;
        public float adhesionApproachFade = 0.095f;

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
        private CleaveSelectionDriver selectionDriver;
        private int lastTickFrame = -1;
        private Vector3 localPalmOffset;
        private Vector3 localPalmInward;
        private Vector3 localWristToFingers;

        // This lightweight driver is attached when the spell is SELECTED.
        // It continues to evaluate adhesion even if the base game only invokes
        // UpdateCaster while the trigger is held on a particular Nomad build.
        public override void Load(SpellCaster caster)
        {
            base.Load(caster);
            if (caster)
            {
                if (selectionDriver) UnityEngine.Object.Destroy(selectionDriver);
                selectionDriver = caster.gameObject.AddComponent<CleaveSelectionDriver>();
                selectionDriver.Bind(this, caster);
            }
        }

        internal void SelectedTick()
        {
            if (spellCaster == null ||
                !object.ReferenceEquals(spellCaster.spellInstance, this))
            {
                DropContact();
                return;
            }
            if (Time.frameCount == lastTickFrame) return;
            lastTickFrame = Time.frameCount;
            try { Tick(); }
            catch (Exception exception)
            {
                DropContact();
                blockedUntil = Time.time + 2f;
                Debug.LogError("[Cleave v0.5] Selected-tick failure: " + exception);
            }
        }

        // Spell selection is sufficient for contact and adhesion.
        // Deliberately do not invoke SpellCastCharge.Fire/UpdateCaster:
        // those launch charge VFX, hand poses, haptics and charge state.
        // Trigger pressure is read directly from useAxis exclusively for cuts.
        public override void Fire(bool active) { }
        public override void FireAxis(float axis) { }

        public override void UpdateCaster() { SelectedTick(); }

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
                                releaseDistance, surfaceGap, maximumPositionNudge,
                                maxControllerPalmOffset, maximumPalmAlignDegrees,
                                collisionArmDistance, adhesionApproachFade,
                                adhesionSettleSeconds, adhesiveHandPoseId,
                                limbCurl, flatCurl, maximumCurl);
                    }
                    if (different)
                        Debug.Log("[Cleave v0.5] Palm approach (collision-suppressed): " + found.part.name);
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
                Debug.Log("[Cleave v0.5] Mesh cut queued via " +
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

                if (distance > Mathf.Max(attachDistance, collisionArmDistance)) continue;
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
            if (selectionDriver) UnityEngine.Object.Destroy(selectionDriver);
            selectionDriver = null;
            lastTickFrame = -1;
            armed = true;
            nextScan = 0f;
            nextFullCut = 0f;
            blockedUntil = 0f;
            base.Unload();
        }
    }

    /// <summary>
    /// Selection-owned update; never requires the cast button.
    /// </summary>
    public sealed class CleaveSelectionDriver : MonoBehaviour
    {
        private CleaveSpell spell;
        private SpellCaster caster;

        public void Bind(CleaveSpell selectedSpell, SpellCaster selectedCaster)
        {
            spell = selectedSpell;
            caster = selectedCaster;
        }

        private void Update()
        {
            if (spell == null || !caster) return;
            if (object.ReferenceEquals(caster.spellInstance, spell))
                spell.SelectedTick();
        }
    }

    /// <summary>
    /// Owns ONLY hand-to-one-NPC nontrigger collision ignores. Native grab
    /// handles/triggers and collisions with other creatures/the world remain
    /// untouched. Tracks only pairs we changed so existing engine ignores are
    /// not accidentally re-enabled. Release is deferred until separation
    /// when possible to prevent an overlap-restoration push impulse.
    /// </summary>
    public sealed class CleavePalmCollisionGuard : MonoBehaviour
    {
        private struct CollisionPair
        {
            public Collider player;
            public Collider npc;
        }

        private readonly List<CollisionPair> changedPairs = new List<CollisionPair>(128);
        private RagdollHand hand;
        private Creature target;
        private float nextPairRefresh;
        private float restoreDeadline;
        private bool pendingRelease;
        private bool protectionActive;

        public bool Protecting(RagdollHand source, Creature candidate)
        {
            return protectionActive && !pendingRelease && hand == source &&
                target == candidate && target && hand && !hand.grabbedHandle;
        }

        public void Protect(RagdollHand source, Creature creature)
        {
            if (!source || !creature || !source.palmCollider ||
                source.grabbedHandle) { RequestRelease(); return; }

            if (target != creature || hand != source)
            {
                RestoreNow();
                hand = source;
                target = creature;
                nextPairRefresh = -1f;
            }

            pendingRelease = false;
            protectionActive = true;
            if (Time.time >= nextPairRefresh)
            {
                nextPairRefresh = Time.time + 0.30f;
                RefreshPairs();
            }
        }

        private void RefreshPairs()
        {
            if (!hand || !target) return;
            // The ragdoll hand and its fingers, NOT the player's torso, arm
            // or held item. Trigger colliders are left untouched to retain
            // the game's native grab-handle detection.
            Collider[] from = hand.GetComponentsInChildren<Collider>(true);
            Collider[] to = target.GetComponentsInChildren<Collider>(true);
            Rigidbody handBody = hand.physicBody != null
                ? hand.physicBody.rigidBody : null;
            for (int i = 0; i < from.Length; i++)
            {
                Collider h = from[i];
                if (!h || !h.enabled || h.isTrigger) continue;
                if (h != hand.palmCollider && handBody &&
                    h.attachedRigidbody != handBody &&
                    !h.transform.IsChildOf(hand.transform)) continue;
                for (int j = 0; j < to.Length; j++)
                {
                    Collider n = to[j];
                    if (!n || !n.enabled || n.isTrigger || h == n) continue;
                    RagdollPart part = n.GetComponentInParent<RagdollPart>();
                    if (!part || !part.ragdoll ||
                        part.ragdoll.creature != target) continue;
                    if (Physics.GetIgnoreCollision(h, n)) continue;
                    Physics.IgnoreCollision(h, n, true);
                    changedPairs.Add(new CollisionPair { player = h, npc = n });
                }
            }
        }

        public void RequestRelease()
        {
            if (!protectionActive || pendingRelease) return;
            pendingRelease = true;
            // The hand might still overlap the flesh when the user lets go.
            // Restore as soon as all hand/NPC bounds clear, or after a short
            // failsafe so missing unload/destroy callbacks cannot leak ignores.
            restoreDeadline = Time.time + 0.85f;
        }

        private bool PairBoundsClear()
        {
            for (int i = 0; i < changedPairs.Count; i++)
            {
                Collider h = changedPairs[i].player;
                Collider n = changedPairs[i].npc;
                if (h && n && h.enabled && n.enabled &&
                    h.bounds.Intersects(n.bounds)) return false;
            }
            return true;
        }

        private void Update()
        {
            if (!protectionActive) return;
            if (!hand || !target || hand.grabbedHandle)
            {
                RestoreNow();
                return;
            }
            if (pendingRelease &&
                (PairBoundsClear() || Time.time >= restoreDeadline))
                RestoreNow();
        }

        public void RestoreNow()
        {
            for (int i = changedPairs.Count - 1; i >= 0; i--)
            {
                Collider h = changedPairs[i].player;
                Collider n = changedPairs[i].npc;
                if (h && n) Physics.IgnoreCollision(h, n, false);
            }
            changedPairs.Clear();
            protectionActive = false;
            pendingRelease = false;
            hand = null;
            target = null;
            nextPairRefresh = -1f;
        }

        private void OnDisable() { RestoreNow(); }
        private void OnDestroy() { RestoreNow(); }
    }

    /// <summary>
    /// Soft no-grab attachment: a tracked-controller-controlled hand is
    /// encouraged to follow the moving body surface without making a game
    /// Handle grab, constraining the wrist's roll, or moving the NPC.
    /// A gentle positional assist supplements forces when the game's own
    /// player-hand controller outcompetes the spring (the v0.3 problem).
    /// The game's GrappleLimb hand pose is blended partially and per-finger.
    /// </summary>
    public sealed class CleavePalmFollower : MonoBehaviour
    {
        private RagdollHand hand;
        private Creature target;
        private Collider targetCollider;
        private Rigidbody targetBody;
        private Rigidbody handBody;
        private Transform surfaceTransform;
        private Vector3 localPoint;
        private Vector3 localNormal;
        private Vector3 controllerPalmOffset;
        private float releaseDistance, surfaceGap;
        private float normalSpring, tangentSpring, damping, maximumForce, flattenTorque;
        private float positionNudge, maxPalmDeviation, settleTime;
        private float limbCurl, flatCurl, maximumCurl;
        private float contactStarted, lastContactRefresh, lastTrackedGap, lastPhysicalGap;
        private bool active, ownsPose, poseAvailable, poseMissingLogged;
        private HandPoseData grapplePose;
        private string currentPoseId;

        public bool IsAdhered
        {
            get
            {
                return active && poseAvailable && hand && hand.playerHand &&
                    !hand.grabbedHandle && target && targetCollider &&
                    Time.time - lastContactRefresh < 0.14f &&
                    Time.time - contactStarted >= settleTime &&
                    lastTrackedGap < 0.084f &&
                    lastPhysicalGap < 0.095f;
            }
        }

        public void SetSurface(RagdollHand sourceHand, Creature creature,
            Collider collider, Rigidbody body, Vector3 point, Vector3 normal,
            Vector3 controllerPalmLocalOffset, float release, float gap,
            float normalK, float tangentK, float damper, float maxForce,
            float alignTorque, float maxNudge, float maxDeviation, float settle,
            string poseId, float limbPose, float flatPose, float curlLimit)
        {
            if (!sourceHand || !creature || !collider || sourceHand.grabbedHandle)
            {
                Release();
                return;
            }
            // Sliding onto another collider of the SAME NPC must not reset
            // the adhesion timer or drop the partial finger pose.
            bool changed = !active || creature != target || hand != sourceHand;
            if (changed)
            {
                Release();
                contactStarted = Time.time;
            }

            hand = sourceHand;
            target = creature;
            targetCollider = collider;
            targetBody = body;
            handBody = sourceHand.physicBody != null
                ? sourceHand.physicBody.rigidBody : null;
            surfaceTransform = body ? body.transform : collider.transform;
            localPoint = surfaceTransform.InverseTransformPoint(point);
            localNormal = surfaceTransform.InverseTransformDirection(normal).normalized;
            controllerPalmOffset = controllerPalmLocalOffset;
            releaseDistance = Mathf.Max(0.10f, release);
            surfaceGap = Mathf.Max(0.006f, gap);
            normalSpring = Mathf.Clamp(normalK, 0f, 550f);
            tangentSpring = Mathf.Clamp(tangentK, 0f, 140f);
            damping = Mathf.Clamp(damper, 0f, 32f);
            maximumForce = Mathf.Clamp(maxForce, 0f, 90f);
            flattenTorque = Mathf.Clamp(alignTorque, 0f, 10f);
            positionNudge = Mathf.Clamp(maxNudge, 0f, 0.008f);
            maxPalmDeviation = Mathf.Clamp(maxDeviation, 0.04f, 0.11f);
            settleTime = Mathf.Clamp(settle, 0.03f, 0.3f);
            limbCurl = Mathf.Clamp01(limbPose);
            flatCurl = Mathf.Clamp01(flatPose);
            maximumCurl = Mathf.Clamp(curlLimit, 0.15f, 0.85f);
            lastContactRefresh = Time.time;
            active = true;

            if (changed || currentPoseId != poseId)
                BeginFingerPose(poseId);
        }

        private void BeginFingerPose(string poseId)
        {
            poseAvailable = false;
            if (!hand || !hand.poser || string.IsNullOrEmpty(poseId)) return;

            try
            {
                if (grapplePose == null || currentPoseId != poseId)
                    grapplePose = Catalog.GetData<HandPoseData>(poseId);
                currentPoseId = poseId;
                if (grapplePose == null)
                {
                    if (!poseMissingLogged)
                    {
                        Debug.LogWarning("[Cleave v0.4] Missing hand pose: " + poseId);
                        poseMissingLogged = true;
                    }
                    return;
                }
                // A pose blend only. No hand.grabbedHandle, grip constraint,
                // or game grab API is ever invoked.
                hand.poser.SetTargetPose(grapplePose, true, true, true, true, true);
                hand.poser.SetTargetWeight(0f, true);
                ownsPose = true;
                poseAvailable = true;
                Debug.Log("[Cleave v0.4] Soft adhesion + adaptive finger pose enabled");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Cleave v0.4] Finger pose unavailable: " + exception.Message);
                poseAvailable = false;
                ownsPose = false;
            }
        }

        private void FixedUpdate()
        {
            if (!active) return;
            if (!hand || !hand.playerHand || !hand.palmCollider ||
                !targetCollider || !target || !target.gameObject.activeInHierarchy ||
                !surfaceTransform || hand.grabbedHandle ||
                Time.time - lastContactRefresh > 0.14f)
            {
                Release();
                return;
            }

            Vector3 surface = surfaceTransform.TransformPoint(localPoint);
            Vector3 outward = surfaceTransform.TransformDirection(localNormal).normalized;
            Vector3 trackedPalm = hand.playerHand.transform.TransformPoint(controllerPalmOffset);
            Vector3 physicalPalm = hand.palmCollider.bounds.center;

            lastTrackedGap = Vector3.Distance(trackedPalm, surface);
            lastPhysicalGap = Vector3.Distance(physicalPalm, surface);
            if (lastTrackedGap > releaseDistance ||
                lastPhysicalGap > releaseDistance + 0.025f)
            {
                Release();
                return;
            }

            Vector3 delta = surface + outward * surfaceGap - physicalPalm;
            Vector3 normalDelta = Vector3.Project(delta, outward);
            Vector3 tangentDelta = delta - normalDelta;
            Vector3 targetVelocity = targetBody
                ? targetBody.GetPointVelocity(surface) : Vector3.zero;
            Vector3 handVelocity = handBody
                ? handBody.GetPointVelocity(physicalPalm) : Vector3.zero;

            if (handBody && !handBody.isKinematic)
            {
                // Acceleration is mass-independent, unlike v0.3's modest
                // ForceMode.Force. This acts only on the player's hand.
                Vector3 acceleration = normalDelta * normalSpring +
                    tangentDelta * tangentSpring +
                    (targetVelocity - handVelocity) * damping;
                handBody.AddForce(Vector3.ClampMagnitude(acceleration,
                    maximumForce), ForceMode.Acceleration);
            }

            // The native player tracking spring can still cancel added forces.
            // A tiny, distance-limited MovePosition assist makes the adhesion
            // visible without ever fixing the hand to the NPC or dragging
            // the controller farther than 9 cm away from its real palm.
            if (handBody && positionNudge > 0f &&
                lastTrackedGap < releaseDistance * 0.85f)
            {
                Vector3 nudge = Vector3.ClampMagnitude(delta, positionNudge);
                if (Vector3.Distance(physicalPalm + nudge, trackedPalm) <
                    maxPalmDeviation)
                {
                    handBody.MovePosition(handBody.position + nudge);
                }
            }

            if (handBody && flattenTorque > 0f)
            {
                Vector3 actual = hand.PalmDir;
                if (actual.sqrMagnitude > 0.5f)
                {
                    actual.Normalize();
                    if (Vector3.Dot(actual, -outward) > 0.2f)
                    {
                        Vector3 correction = Vector3.Cross(actual, -outward);
                        if (!handBody.isKinematic)
                            handBody.AddTorque(Vector3.ClampMagnitude(
                                correction * flattenTorque, 10f),
                                ForceMode.Acceleration);
                        // Small normal-only angular correction. Rotation about
                        // the palm normal is FREE: the controller's wrist angle
                        // continues to determine the slicing plane.
                        Quaternion aligned = Quaternion.FromToRotation(
                            actual, -outward) * handBody.rotation;
                        handBody.MoveRotation(Quaternion.RotateTowards(
                            handBody.rotation, aligned, 2.5f));
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (!active || !poseAvailable || !ownsPose || !hand ||
                hand.grabbedHandle || !hand.poser || !targetCollider) return;

            // Limb capsules need a stronger wrap than the broad torso.
            float baseline = targetCollider is CapsuleCollider ? limbCurl : flatCurl;
            float thumb = FingerCurl(HandPoseData.FingerType.Thumb, baseline * 0.75f);
            float index = FingerCurl(HandPoseData.FingerType.Index, baseline);
            float middle = FingerCurl(HandPoseData.FingerType.Middle, baseline);
            float ring = FingerCurl(HandPoseData.FingerType.Ring, baseline);
            float little = FingerCurl(HandPoseData.FingerType.Little, baseline * 0.92f);

            // These are the game's five actual per-finger pose interpolators;
            // merely rotating the palm would leave fingertips floating.
            hand.poser.SetTargetWeight(Mathf.Max(index, middle), false);
            hand.poser.UpdatePoseThumb(thumb);
            hand.poser.UpdatePoseIndex(index);
            hand.poser.UpdatePoseMiddle(middle);
            hand.poser.UpdatePoseRing(ring);
            hand.poser.UpdatePoseLittle(little);
        }

        private float FingerCurl(HandPoseData.FingerType fingerType, float baseline)
        {
            RagdollHand.Finger finger = hand.GetFinger(fingerType);
            if (finger == null || !finger.tip) return baseline;
            Vector3 tip = finger.tip.position;
            Vector3 nearest = targetCollider.ClosestPoint(tip);
            float gap = Vector3.Distance(tip, nearest);
            // Individual tips overhanging a curved forearm curl further.
            float add = Mathf.Clamp01((gap - 0.008f) / 0.055f) * 0.20f;
            return Mathf.Clamp(baseline + add, 0.05f, maximumCurl);
        }

        public void Release()
        {
            if (ownsPose && hand && hand.poser && !hand.grabbedHandle)
            {
                // If a native grip took over, its pose supersedes ours.
                // Do NOT reset the game's own grab pose while held.
                try { hand.poser.ResetTargetPose(); }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Cleave v0.4] Hand pose reset: " + exception.Message);
                }
            }
            active = false;
            ownsPose = false;
            poseAvailable = false;
            hand = null;
            target = null;
            targetCollider = null;
            targetBody = null;
            handBody = null;
            surfaceTransform = null;
            lastTrackedGap = float.MaxValue;
            lastPhysicalGap = float.MaxValue;
        }

        private void OnDisable() { Release(); }
        private void OnDestroy() { Release(); }
    }
}

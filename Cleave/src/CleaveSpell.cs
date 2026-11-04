using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using Zandatsu;

namespace CleaveNomad
{
    /// <summary>
    /// v0.6 magnetic palm contact. Body proximity is detected without requiring
    /// the palm to face a normal; a deliberate swipe catches early. A real
    /// native grab supersedes the magnetic hold. Cutting preserves the tested
    /// Zandatsu mesh bridge and controller wrist orientation.
    /// </summary>
    public sealed class CleaveSpell : SpellCastCharge
    {
        public float fullPressureThreshold = 0.85f;
        public float rearmPressureThreshold = 0.75f;
        public float minFullCutInterval = 0.45f;

        // Broad *search* is not broad automatic cutting. A near touch or a
        // moving hand is needed before the magnetic grip captures an NPC.
        public float searchRadius = 0.30f;
        public float closeCaptureDistance = 0.078f;
        public float swipeCaptureDistance = 0.135f;
        public float minimumSwipeSpeed = 0.18f;
        public float minimumApproachSpeed = 0.13f;
        public float fingertipCaptureDistance = 0.055f;
        public float maxTipPalmDistance = 0.17f;
        public float surfaceScanInterval = 0.022f;

        // Pull away to release; moving the tracked palm inward still keeps the
        // *virtual* palm against the NPC rather than pushing it into the body.
        public float releaseDistance = 0.22f;
        public float pullAwayNormalDistance = 0.165f;
        public float surfaceGap = 0.022f;
        public float maximumSnapStep = 0.09f;
        public float maximumPalmAlignDegrees = 4.5f;
        public float adhesionSettleSeconds = 0.04f;
        public float reattachmentLockout = 0.18f;

        public string adhesiveHandPoseId = "GrappleLimb";
        public float limbCurl = 0.57f;
        public float flatCurl = 0.27f;
        public float maximumCurl = 0.76f;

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

        private readonly Collider[] candidates = new Collider[128];
        private SurfaceContact contact;
        private bool hasContact;
        private bool armed = true;
        private float nextScan;
        private float nextFullCut;
        private float reattachAfter;
        private float blockedUntil;

        private RagdollHand activeHand;
        private CleavePalmFollower follower;
        private bool axesCalibrated;
        private CleaveSelectionDriver selectionDriver;
        private int lastTickFrame = -1;
        private Vector3 localPalmOffset;
        private Vector3 localPalmInward;
        private Vector3 localWristToFingers;
        private Vector3 previousTrackedPalm;
        private float previousPalmTime;
        private bool hasPreviousPalm;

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
                Debug.LogError("[Cleave v0.6] Selected-tick failure: " + exception);
            }
        }

        // Selection alone enables the magnetic grip; the trigger is reserved
        // for Strong Cleave. No charging pose or charge effects.
        public override void Fire(bool active) { }
        public override void FireAxis(float axis) { }
        public override void UpdateCaster() { SelectedTick(); }

        private void Tick()
        {
            if (Time.time < blockedUntil || spellCaster == null) return;
            RagdollHand hand = spellCaster.ragdollHand;
            if (!hand || !hand.palmCollider || !hand.playerHand ||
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
                hasPreviousPalm = false;
            }

            // Calibrate controller-to-physical-hand axes only while free.
            // The tracked controller, not magnetic alignment, owns cut angle.
            if (!hasContact || !axesCalibrated)
            {
                Quaternion inverse = Quaternion.Inverse(hand.playerHand.transform.rotation);
                localPalmOffset = hand.playerHand.transform.InverseTransformPoint(
                    hand.palmCollider.bounds.center);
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
            if (inward.sqrMagnitude < 0.5f || fingerAxis.sqrMagnitude < 0.5f)
                return;
            inward.Normalize();
            fingerAxis.Normalize();

            // Movement helps a brushing hand connect; a stationary hand in
            // the outer search radius should not magnetically cut by hovering.
            Vector3 movement = Vector3.zero;
            float dt = Time.time - previousPalmTime;
            if (hasPreviousPalm && dt > 0.001f && dt < 0.15f)
                movement = Vector3.ClampMagnitude((palm - previousTrackedPalm) / dt, 5f);
            previousTrackedPalm = palm;
            previousPalmTime = Time.time;
            hasPreviousPalm = true;

            RagdollPart grabbedPart = GrabbedNpcPart(hand);
            bool actualGrab = grabbedPart != null;
            if (hand.grabbedHandle && hasContact)
                DropContact(); // native grabbing owns the hand/pose/hold

            if (!hand.grabbedHandle && Time.time >= reattachAfter)
            {
                if (hasContact && (follower == null || !follower.Attached))
                    DropContact();

                if (!hasContact && Time.time >= nextScan)
                {
                    nextScan = Time.time + Mathf.Max(0.015f, surfaceScanInterval);
                    SurfaceContact found;
                    if (FindSurface(palm, inward, movement, hand, out found))
                    {
                        EnsureFollower(hand);
                        if (follower && follower.Attach(hand, found.creature,
                            found.part, found.collider, found.body, found.position,
                            found.outward, localPalmOffset, localPalmInward,
                            releaseDistance, pullAwayNormalDistance, surfaceGap,
                            maximumSnapStep, maximumPalmAlignDegrees,
                            adhesionSettleSeconds, adhesiveHandPoseId,
                            limbCurl, flatCurl, maximumCurl))
                        {
                            contact = found;
                            hasContact = true;
                            Debug.Log("[Cleave v0.6] Magnetic contact: " + found.part.name);
                        }
                    }
                }
            }

            float pressure = Mathf.Clamp01(hand.playerHand.controlHand.useAxis);
            if (pressure <= rearmPressureThreshold) armed = true;
            if (!armed || pressure < fullPressureThreshold ||
                Time.time < nextFullCut) return;

            // Pre-held trigger stays armed until it reaches a *real* attachment
            // or native grab. Do not consume it simply from proximity.
            bool adhered = !actualGrab && hasContact && follower &&
                           follower.IsAdhered;
            if (!actualGrab && !adhered) return;

            SurfaceContact cut;
            if (actualGrab)
            {
                // Always take the currently-grabbed ragdoll part; never
                // reuse a stale magnetic contact after switching grab mode.
                if (!GrabContact(grabbedPart, palm, inward, out cut)) return;
            }
            else
            {
                cut = contact;
                Vector3 point, normal;
                if (!follower.TryGetCutSurface(out point, out normal)) return;
                cut.position = point;
                cut.outward = normal;
            }
            if (!cut.creature || !cut.creature.gameObject.activeInHierarchy ||
                !cut.part || !cut.collider) return;

            armed = false; // one real cut attempt per squeeze
            // This remains the proven arbitrary-plane Zandatsu mesh-cut path.
            bool queued = ZandatsuScript.TryCleave(cut.creature, cut.part,
                cut.position, fingerAxis, cut.outward);
            if (!queued) return; // magnetic hold remains after a failed slice

            nextFullCut = Time.time + Mathf.Max(0.25f, minFullCutInterval);
            Debug.Log("[Cleave v0.6] Mesh cut queued via " +
                (actualGrab ? "native NPC grab: " : "magnetic hold: ") + cut.part.name);
            DropContact(); // NEVER invokes hand.UnGrab or releases a native grab
            if (!actualGrab)
                reattachAfter = Time.time + Mathf.Max(0.10f, reattachmentLockout);
        }

        private bool FindSurface(Vector3 palm, Vector3 inward, Vector3 speed,
            RagdollHand hand, out SurfaceContact best)
        {
            best = default(SurfaceContact);
            float bestScore = float.MaxValue;

            // Fingertips give a passing/sideways hand a second opportunity
            // to connect, without requiring palm-normal alignment.
            RagdollHand.Finger index = hand.GetFinger(HandPoseData.FingerType.Index);
            RagdollHand.Finger middle = hand.GetFinger(HandPoseData.FingerType.Middle);
            bool hasIndexTip = index != null && index.tip;
            bool hasMiddleTip = middle != null && middle.tip;
            Vector3 indexTip = hasIndexTip ? index.tip.position : Vector3.zero;
            Vector3 middleTip = hasMiddleTip ? middle.tip.position : Vector3.zero;

            int count = Physics.OverlapSphereNonAlloc(palm,
                Mathf.Max(0.20f, searchRadius), candidates, ~0,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = candidates[i];
                candidates[i] = null;
                if (!collider || !collider.enabled || collider.isTrigger) continue;

                RagdollPart part = collider.GetComponentInParent<RagdollPart>();
                if (!part || !part.ragdoll) continue;
                Creature creature = part.ragdoll.creature;
                if (!creature || creature.isPlayer ||
                    !creature.gameObject.activeInHierarchy) continue;

                Vector3 point = collider.ClosestPoint(palm);
                Vector3 outward = palm - point;
                float distance = outward.magnitude;
                if (distance < 0.003f)
                {
                    // A hand entering a capsule must get an OUTWARD normal
                    // even if ClosestPoint reports a point inside the capsule.
                    outward = palm - collider.bounds.center;
                    if (outward.sqrMagnitude < 0.0001f) outward = -inward;
                    outward.Normalize();
                    RaycastHit hit;
                    Ray fromOutside = new Ray(palm + outward * 0.22f, -outward);
                    if (collider.Raycast(fromOutside, out hit, 0.44f))
                    {
                        point = hit.point;
                        outward = hit.normal;
                        distance = Vector3.Distance(palm, point);
                    }
                    else
                    {
                        point = palm - outward * 0.009f;
                        distance = 0.009f;
                    }
                }
                else outward /= distance;
                if (outward.sqrMagnitude < 0.5f) continue;
                outward.Normalize();

                float tipDistance = 10f;
                if (distance <= maxTipPalmDistance)
                {
                    if (hasIndexTip)
                        tipDistance = Mathf.Min(tipDistance,
                            Vector3.Distance(indexTip, collider.ClosestPoint(indexTip)));
                    if (hasMiddleTip)
                        tipDistance = Mathf.Min(tipDistance,
                            Vector3.Distance(middleTip, collider.ClosestPoint(middleTip)));
                }

                bool close = distance <= closeCaptureDistance;
                bool fingertips = distance <= maxTipPalmDistance &&
                                  tipDistance <= fingertipCaptureDistance;
                bool swipe = distance <= swipeCaptureDistance &&
                    (Vector3.Dot(speed, -outward) >= minimumApproachSpeed ||
                     (speed.magnitude >= minimumSwipeSpeed &&
                      distance <= swipeCaptureDistance * 0.81f));
                if (!close && !fingertips && !swipe) continue;

                // Prefer actual palm proximity, then genuine fingertip touch;
                // never prioritize an arbitrary nearby NPC handle.
                float score = distance - (fingertips ? 0.025f : 0f);
                if (score >= bestScore) continue;

                Rigidbody body = collider.attachedRigidbody;
                if (!body && part.physicBody != null)
                    body = part.physicBody.rigidBody;
                best = new SurfaceContact
                {
                    creature = creature, part = part,
                    collider = collider, body = body,
                    position = point, outward = outward,
                    distance = distance, score = score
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
            if (!follower)
                follower = hand.gameObject.AddComponent<CleavePalmFollower>();
        }

        private void DropContact()
        {
            if (follower) follower.Release();
            hasContact = false;
            contact = default(SurfaceContact);
        }

        public override void Unload()
        {
            DropContact();
            if (follower) UnityEngine.Object.Destroy(follower);
            follower = null;
            activeHand = null;
            axesCalibrated = false;
            hasPreviousPalm = false;
            if (selectionDriver) UnityEngine.Object.Destroy(selectionDriver);
            selectionDriver = null;
            lastTickFrame = -1;
            armed = true;
            nextScan = 0f;
            nextFullCut = 0f;
            reattachAfter = 0f;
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
            // Also tick when deselected: SelectedTick drops the held hand.
            if (spell != null && caster)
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
    /// Collisionless hand surface follower. No AddForce/AddTorque; the
    /// controller remains authoritative and a very small rigidbody position
    /// adjustment follows a moving NPC body point. Native grabbedHandle
    /// always wins. Existing five-finger GrappleLimb blend remains.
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
        private CleavePalmCollisionGuard collisionGuard;
        private float positionNudge, maxPalmDeviation, maximumAlignDegrees, settleTime;
        private float armDistance, approachFade;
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
                    collisionGuard && collisionGuard.Protecting(hand, target) &&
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
            float maxNudge, float maxDeviation, float maxAlignDegrees,
            float collisionApproach, float approachFalloff, float settle,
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
            positionNudge = Mathf.Clamp(maxNudge, 0f, 0.005f);
            maxPalmDeviation = Mathf.Clamp(maxDeviation, 0.035f, 0.09f);
            maximumAlignDegrees = Mathf.Clamp(maxAlignDegrees, 0f, 3f);
            armDistance = Mathf.Clamp(collisionApproach, 0.10f, 0.20f);
            approachFade = Mathf.Clamp(approachFalloff, 0.055f, 0.13f);
            settleTime = Mathf.Clamp(settle, 0.03f, 0.3f);
            limbCurl = Mathf.Clamp01(limbPose);
            flatCurl = Mathf.Clamp01(flatPose);
            maximumCurl = Mathf.Clamp(curlLimit, 0.15f, 0.85f);
            lastContactRefresh = Time.time;
            active = true;

            // Suppress target-only SOLID impacts from approach distance.
            // This precedes the palm correction and finger pose: neither
            // can knock the NPC backwards. Grab triggers are not suppressed.
            if (!collisionGuard)
                collisionGuard = sourceHand.GetComponent<CleavePalmCollisionGuard>();
            if (!collisionGuard)
                collisionGuard = sourceHand.gameObject.AddComponent<CleavePalmCollisionGuard>();
            collisionGuard.Protect(sourceHand, creature);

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
                        Debug.LogWarning("[Cleave v0.5] Missing hand pose: " + poseId);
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
                Debug.Log("[Cleave v0.5] Collisionless adhesion + adaptive fingers enabled");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Cleave v0.5] Finger pose unavailable: " + exception.Message);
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

            // As the real controller approaches the NPC, progressively ease
            // in the visual adjustment. No force, no acceleration and no
            // actual grab constraint; target collisions are ignored.
            float proximity = Mathf.Clamp01((armDistance - lastTrackedGap) /
                Mathf.Max(0.015f, approachFade));
            float ease = proximity * proximity * (3f - 2f * proximity);
            if (handBody && positionNudge > 0f && ease > 0f)
            {
                Vector3 displacement = Vector3.ClampMagnitude(
                    delta, positionNudge * ease);
                // Never drag the virtual hand outside a small radius around
                // the real tracked palm. Pulling away takes precedence.
                if (Vector3.Distance(physicalPalm + displacement, trackedPalm) <
                    maxPalmDeviation)
                {
                    handBody.MovePosition(handBody.position + displacement);
                }
            }

            // Only tip the palm toward the normal. Leave the palm-normal
            // twist component (wrist-controlled Cleave plane) completely free.
            if (handBody && maximumAlignDegrees > 0f && ease > 0.15f)
            {
                Vector3 physicalInward = hand.PalmDir;
                if (physicalInward.sqrMagnitude > 0.5f)
                {
                    physicalInward.Normalize();
                    if (Vector3.Dot(physicalInward, -outward) > 0.2f)
                    {
                        Quaternion targetRotation = Quaternion.FromToRotation(
                            physicalInward, -outward) * handBody.rotation;
                        handBody.MoveRotation(Quaternion.RotateTowards(
                            handBody.rotation, targetRotation,
                            maximumAlignDegrees * ease));
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (!active || !poseAvailable || !ownsPose || !hand ||
                hand.grabbedHandle || !hand.poser || !targetCollider) return;

            // Limb capsules need a stronger wrap than the broad torso.
            // Start with open fingers during approach; curl only when near
            // the flesh, avoiding a premature visible "grabbing" gesture.
            float fingerEase = Mathf.Clamp01((0.125f - lastTrackedGap) / 0.065f);
            float baseline = (targetCollider is CapsuleCollider ? limbCurl : flatCurl)
                * fingerEase;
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
            if (collisionGuard) collisionGuard.RequestRelease();
            if (ownsPose && hand && hand.poser && !hand.grabbedHandle)
            {
                // If a native grip took over, its pose supersedes ours.
                // Do NOT reset the game's own grab pose while held.
                try { hand.poser.ResetTargetPose(); }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Cleave v0.5] Hand pose reset: " + exception.Message);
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

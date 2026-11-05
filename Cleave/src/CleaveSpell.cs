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
        public float fullPressureThreshold = 0.98f;
        public float minorPressureThreshold = 0.05f;
        public float minorInterval = 0.25f;
        public float minorDamage = 3.0f;
        public float minorStaggerSeconds = 0.36f;
        // Size of the *game's native* FleshSlash wound, NOT the decorative
        // black/white Shrine slash. 2.5x is the minimum accepted.
        public float minorNativeWoundLengthMultiplier = 2.5f;
        // Uses the vanilla "SliceFleshChild" blood particle effect.
        public float minorNativeBleedingSeconds = 1.50f;
        // After one uninterrupted second of Light Cleave against an NPC,
        // distribute subsequent hits within this radius on its body.
        public float minorScatterDelay = 1.0f;
        public float minorScatterRadius = 0.26f;
        // Require a near-complete release after Strong Cleave, matching
        // Minor Cleave's same-squeeze lockout.
        public float rearmPressureThreshold = 0.12f;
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

        // A single subtle tick when magnetic adhesion first catches an NPC.
        // Set intensity to 0 to disable. Never triggered by an ordinary grab.
        public float adhesionHapticIntensity = 0.20f;
        public float adhesionHapticCooldown = 0.30f;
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
        private readonly Collider[] scatterCandidates = new Collider[96];
        private Creature minorHoldTarget;
        private float minorHeldSince = -1f;
        private SurfaceContact contact;
        private bool hasContact;
        private bool armed = true;
        private float nextScan;
        private float nextFullCut;
        private float reattachAfter;
        private float blockedUntil;

        private RagdollHand activeHand;
        private CleavePalmFollower follower;
        private CleaveMinor minor = new CleaveMinor();
        private readonly CleaveAdhesionHaptics adhesionHaptics =
            new CleaveAdhesionHaptics();
        private bool axesCalibrated;
        private CleaveSelectionDriver selectionDriver;
        private CleaveCastingHandPose castingHandPose;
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
                if (castingHandPose) UnityEngine.Object.Destroy(castingHandPose);
                castingHandPose = caster.gameObject.AddComponent<CleaveCastingHandPose>();
            }
        }

        internal void SelectedTick()
        {
            if (spellCaster == null ||
                !object.ReferenceEquals(spellCaster.spellInstance, this))
            {
                if (castingHandPose) castingHandPose.Release();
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
                if (castingHandPose) castingHandPose.Release();
                DropContact();
                return;
            }

            if (activeHand != hand)
            {
                if (castingHandPose) castingHandPose.Release();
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

                if (!hasContact && Time.time >= nextScan &&
                    (follower == null || follower.CanAttach))
                {
                    nextScan = Time.time + Mathf.Max(0.015f, surfaceScanInterval);
                    SurfaceContact found;
                    if (FindSurface(palm, inward, movement, hand, out found))
                    {
                        // The casting-hand pose must yield BEFORE the
                        // magnetic follower claims GrappleLimb finger pose.
                        if (castingHandPose) castingHandPose.Release();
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
                            // Call only on the successful attachment edge,
                            // not on every frame of continued contact.
                            adhesionHaptics.OnAttached(hand,
                                adhesionHapticIntensity,
                                adhesionHapticCooldown);
                            Debug.Log("[Cleave v0.6] Magnetic contact: " + found.part.name);
                        }
                    }
                }
            }

            float pressure = Mathf.Clamp01(hand.playerHand.controlHand.useAxis);
            // While holding Cleave's trigger in free space, use a subtle,
            // slightly open hand instead of the default one-finger curl.
            // Do not touch actual grabs or the existing magnetic grip pose.
            if (castingHandPose)
                castingHandPose.Request(hand, pressure >= 0.10f &&
                    !hand.grabbedHandle &&
                    (follower == null || !follower.Attached));
            // v1.1: Minor Cleave is a distinct optional system; full-pressure
            // Zandatsu and its successful-release logic are untouched.
            minor.minorPressureThreshold = Mathf.Clamp(minorPressureThreshold, 0.02f, 0.50f);
            minor.strongPressureThreshold = fullPressureThreshold;
            minor.reenablePressure = rearmPressureThreshold;
            minor.slashIntervalSeconds = minorInterval;
            minor.damagePerHit = minorDamage;
            minor.staggerSeconds = minorStaggerSeconds;
            minor.nativeWoundLengthMultiplier = Mathf.Max(2.5f,
                minorNativeWoundLengthMultiplier);
            minor.nativeBleedingSeconds = Mathf.Clamp(
                minorNativeBleedingSeconds, 0.35f, 2.5f);
            minor.ObservePressure(pressure);

            // Count only continuous light-trigger contact with the SAME
            // creature. Taking the hand away, deselecting the spell, changing
            // target, or squeezing Strong Cleave starts the clock again.
            // The contact itself is validated every frame, not just at 4Hz.
            bool minorAdhered = !actualGrab && hasContact && follower &&
                follower.IsAdhered;
            Creature minorTarget = actualGrab && grabbedPart.ragdoll
                ? grabbedPart.ragdoll.creature
                : minorAdhered ? contact.creature : null;
            bool holdingMinor = minor.IsHeld(pressure) && minorTarget &&
                !minorTarget.isKilled && minorTarget.gameObject.activeInHierarchy;
            if (!holdingMinor)
                ResetMinorHold();
            else if (minorHoldTarget != minorTarget || minorHeldSince < 0f)
            {
                minorHoldTarget = minorTarget;
                minorHeldSince = Time.time;
            }

            if (holdingMinor && minor.CanStrike(pressure))
            {
                SurfaceContact weakCut = contact;
                bool validWeak = actualGrab
                    ? GrabContact(grabbedPart, palm, inward, out weakCut)
                    : follower.TryGetCutSurface(out weakCut.position,
                        out weakCut.outward);
                if (validWeak && weakCut.creature == minorTarget &&
                    weakCut.part && weakCut.collider)
                {
                    Vector3 cutAxis = fingerAxis;
                    bool scattered = false;
                    if (Time.time - minorHeldSince >=
                        Mathf.Max(0.20f, minorScatterDelay))
                    {
                        SurfaceContact sampled;
                        Vector3 newAxis;
                        if (TryScatterMinor(weakCut,
                            Mathf.Clamp(minorScatterRadius, 0.12f, 0.38f),
                            fingerAxis, out sampled, out newAxis))
                        {
                            weakCut = sampled;
                            cutAxis = newAxis;
                            scattered = true;
                        }
                    }

                    // Same real contextual sword hit, native wound,
                    // stagger, actual bleeding and soft slash sound.
                    // Only the wound's point/part/angle differ.
                    minor.TryStrike(weakCut.creature, weakCut.part,
                        weakCut.collider, weakCut.position, weakCut.outward,
                        cutAxis, scattered);
                }
            }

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
            // V.1 cosmetic hook only: plays the supplied sound on a real cut.
            CleaveV1Cosmetics.PlayCut(cut.position);
            CleaveHitBus.Strong(CleaveHitBus.Create(cut.creature, cut.part,
                cut.collider, cut.position, cut.outward, fingerAxis, true));

            nextFullCut = Time.time + Mathf.Max(0.25f, minFullCutInterval);
            Debug.Log("[Cleave v0.6] Mesh cut queued via " +
                (actualGrab ? "native NPC grab: " : "magnetic hold: ") + cut.part.name);
            DropContact(); // NEVER invokes hand.UnGrab or releases a native grab
            if (!actualGrab)
                reattachAfter = Time.time + Mathf.Max(0.10f, reattachmentLockout);
        }

        private void ResetMinorHold()
        {
            minorHoldTarget = null;
            minorHeldSince = -1f;
        }

        /// <summary>
        /// Sample a genuinely reachable point on the currently touched NPC.
        /// Every candidate belongs to that same creature and is raycasted
        /// onto its own collider; visual slashes and real sword wounds receive
        /// precisely the same surface, normal, body part and random axis.
        /// No invisible hitboxes, non-NPC targets, or airborne fake scars.
        /// </summary>
        private bool TryScatterMinor(SurfaceContact center, float radius,
            Vector3 wristAxis, out SurfaceContact result, out Vector3 axis)
        {
            result = center;
            axis = wristAxis;
            if (!center.creature || !center.collider || !center.part ||
                center.creature.isKilled) return false;

            Vector3 normal = center.outward.normalized;
            Vector3 tangent = Vector3.ProjectOnPlane(wristAxis, normal);
            if (tangent.sqrMagnitude < 0.001f)
                tangent = Vector3.Cross(normal, Vector3.up);
            if (tangent.sqrMagnitude < 0.001f)
                tangent = Vector3.Cross(normal, Vector3.right);
            if (tangent.sqrMagnitude < 0.001f) return false;
            tangent.Normalize();
            Vector3 across = Vector3.Cross(normal, tangent).normalized;

            // Search once at each slash tick, not continuously.
            // Adjacent torso/arm ragdoll parts may participate.
            int count = Physics.OverlapSphereNonAlloc(center.position,
                radius + 0.16f, scatterCandidates, ~0,
                QueryTriggerInteraction.Ignore);
            if (count == 0) return false;

            for (int attempt = 0; attempt < 7; attempt++)
            {
                float angle = UnityEngine.Random.Range(0f,
                    Mathf.PI * 2f);
                float distance = UnityEngine.Random.Range(0.075f, radius);
                Vector3 wanted = center.position +
                    tangent * (Mathf.Cos(angle) * distance) +
                    across * (Mathf.Sin(angle) * distance);
                Ray ray = new Ray(wanted + normal * 0.32f, -normal);
                float bestError = 0.11f;
                SurfaceContact best = default(SurfaceContact);
                bool found = false;

                for (int i = 0; i < count; i++)
                {
                    Collider candidate = scatterCandidates[i];
                    if (!candidate || !candidate.enabled ||
                        candidate.isTrigger) continue;
                    RagdollPart part = candidate.GetComponentInParent<RagdollPart>();
                    if (!part || !part.ragdoll ||
                        part.ragdoll.creature != center.creature) continue;
                    // Native sword damage requires a real material-bearing
                    // ragdoll collider group. Skip accessory-only surfaces.
                    if (!candidate.GetComponentInParent<ColliderGroup>())
                        continue;

                    RaycastHit surface;
                    if (!candidate.Raycast(ray, out surface, 0.64f))
                        continue;
                    if (Vector3.Dot(surface.normal, normal) < 0.20f ||
                        Vector3.Distance(surface.point, center.position) >
                            radius + 0.035f ||
                        Vector3.Distance(surface.point, center.position) <
                            0.05f)
                        continue;
                    float error = Vector3.Distance(surface.point, wanted);
                    if (error >= bestError) continue;

                    bestError = error;
                    found = true;
                    best = new SurfaceContact
                    {
                        creature = center.creature,
                        part = part,
                        collider = candidate,
                        body = candidate.attachedRigidbody,
                        position = surface.point,
                        outward = surface.normal.normalized,
                        distance = center.distance
                    };
                }
                if (!found) continue;

                // Rotate the cut angle independently of its location.
                float rotation = UnityEngine.Random.Range(0f,
                    Mathf.PI * 2f);
                Vector3 rotated = tangent * Mathf.Cos(rotation) +
                    across * Mathf.Sin(rotation);
                rotated = Vector3.ProjectOnPlane(rotated, best.outward);
                if (rotated.sqrMagnitude < 0.001f) continue;

                result = best;
                axis = rotated.normalized;
                return true;
            }
            return false;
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
            ResetMinorHold();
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
            if (castingHandPose)
            {
                castingHandPose.Release();
                UnityEngine.Object.Destroy(castingHandPose);
                castingHandPose = null;
            }
            lastTickFrame = -1;
            armed = true;
            minor.Reset();
            adhesionHaptics.Reset();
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
            if (!hand || !target)
            {
                RestoreNow();
                return;
            }
            if (hand.grabbedHandle) RequestRelease();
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
    /// Strong, non-native magnetic palm anchor: the virtual palm is clamped to
    /// the OUTSIDE of one NPC body surface while the real controller may move
    /// inward a little. This uses Rigidbody.MovePosition (not a joint or
    /// AddForce against the NPC), paired with target-only collision ignore.
    /// No NPC ragdoll velocity/position is altered by this class.
    /// </summary>
    public sealed class CleavePalmFollower : MonoBehaviour
    {
        private RagdollHand hand;
        private Creature target;
        private RagdollPart targetPart;
        private Collider targetCollider;
        private Rigidbody handBody;
        private Transform surfaceTransform;
        private Vector3 localPoint;
        private Vector3 localNormal;
        private Vector3 controllerPalmOffset;
        private Vector3 controllerPalmInward;
        private float releaseDistance, pullAwayNormalDistance, surfaceGap;
        private float maximumSnapStep, maximumAlignDegrees, settleTime;
        private float limbCurl, flatCurl, maximumCurl;
        private float contactStarted, lastPhysicalGap, lastFixedTick;
        private float releaseBlockUntil;
        private bool active, ownsPose, poseAvailable, poseMissingLogged;

        // A pull-away must not snap straight back because the game's
        // fingertip meshes are still near the NPC for a frame or two.
        public bool CanAttach { get { return Time.time >= releaseBlockUntil; } }
        private CleavePalmCollisionGuard collisionGuard;
        private HandPoseData grapplePose;
        private string currentPoseId;

        public bool Attached
        {
            get
            {
                return active && hand && target && targetPart && targetCollider &&
                    hand.playerHand && !hand.grabbedHandle &&
                    target.gameObject.activeInHierarchy;
            }
        }

        public bool IsAdhered
        {
            get
            {
                return Attached && collisionGuard &&
                    collisionGuard.Protecting(hand, target) &&
                    Time.time - contactStarted >= settleTime &&
                    Time.time - lastFixedTick <= 0.11f &&
                    lastPhysicalGap <= 0.065f;
            }
        }

        public bool Attach(RagdollHand source, Creature creature,
            RagdollPart part, Collider collider, Rigidbody body,
            Vector3 point, Vector3 outward, Vector3 controllerPalmLocal,
            Vector3 controllerInwardLocal, float release, float pullRelease,
            float gap, float maxStep, float alignDegrees, float settle,
            string poseId, float limbPose, float flatPose, float curlLimit)
        {
            if (!source || !creature || !part || !collider || source.grabbedHandle ||
                source.physicBody == null || source.physicBody.rigidBody == null)
                return false;

            Release();
            hand = source;
            target = creature;
            targetPart = part;
            targetCollider = collider;
            handBody = source.physicBody.rigidBody;
            surfaceTransform = body ? body.transform : collider.transform;
            if (!surfaceTransform) { Release(); return false; }

            localPoint = surfaceTransform.InverseTransformPoint(point);
            localNormal = surfaceTransform.InverseTransformDirection(outward).normalized;
            controllerPalmOffset = controllerPalmLocal;
            controllerPalmInward = controllerInwardLocal;
            releaseDistance = Mathf.Clamp(release, 0.15f, 0.35f);
            pullAwayNormalDistance = Mathf.Clamp(pullRelease, 0.10f, 0.25f);
            surfaceGap = Mathf.Clamp(gap, 0.012f, 0.045f);
            maximumSnapStep = Mathf.Clamp(maxStep, 0.025f, 0.12f);
            maximumAlignDegrees = Mathf.Clamp(alignDegrees, 0f, 7f);
            settleTime = Mathf.Clamp(settle, 0.03f, 0.15f);
            limbCurl = Mathf.Clamp01(limbPose);
            flatCurl = Mathf.Clamp01(flatPose);
            maximumCurl = Mathf.Clamp(curlLimit, 0.20f, 0.9f);
            contactStarted = Time.time;
            lastFixedTick = Time.time;
            lastPhysicalGap = float.MaxValue;

            collisionGuard = source.GetComponent<CleavePalmCollisionGuard>();
            if (!collisionGuard)
                collisionGuard = source.gameObject.AddComponent<CleavePalmCollisionGuard>();
            collisionGuard.Protect(source, creature);
            active = collisionGuard.Protecting(source, creature);
            if (!active) { Release(); return false; }

            BeginFingerPose(poseId);
            return true;
        }

        public bool TryGetCutSurface(out Vector3 position, out Vector3 outward)
        {
            position = Vector3.zero;
            outward = Vector3.zero;
            if (!Attached || !surfaceTransform) return false;
            position = surfaceTransform.TransformPoint(localPoint);
            outward = surfaceTransform.TransformDirection(localNormal).normalized;
            return outward.sqrMagnitude > 0.5f;
        }

        private void FixedUpdate()
        {
            if (!active) return;
            if (!Attached || !surfaceTransform || !handBody || !collisionGuard ||
                !collisionGuard.Protecting(hand, target))
            {
                Release();
                return;
            }

            Vector3 surface = surfaceTransform.TransformPoint(localPoint);
            Vector3 outward = surfaceTransform.TransformDirection(localNormal);
            if (outward.sqrMagnitude < 0.5f) { Release(); return; }
            outward.Normalize();

            Vector3 trackedPalm = hand.playerHand.transform.TransformPoint(
                controllerPalmOffset);
            Vector3 controllerDelta = trackedPalm - surface;
            float normalDistance = Vector3.Dot(controllerDelta, outward);
            float tangentDistance = (controllerDelta - outward * normalDistance).magnitude;

            // Deliberate retreat from the surface or moving off the body
            // releases immediately, with NO press/release button involved.
            // Pushing slightly *into* the NPC instead holds the palm at skin.
            if (normalDistance > pullAwayNormalDistance ||
                tangentDistance > releaseDistance ||
                normalDistance < -0.24f)
            {
                Release();
                return;
            }

            // A strong exterior surface clamp replaces v0.5's minuscule
            // follower. With hand-to-target solid collisions suppressed,
            // the clamp cannot physically punch the NPC backward. It also
            // prevents the visible palm from freely phasing through the
            // NPC as it did in v0.5.
            Vector3 physicalPalm = hand.palmCollider.bounds.center;
            Vector3 desiredPalm = surface + outward * surfaceGap;
            Vector3 correction = desiredPalm - physicalPalm;
            Vector3 step = Vector3.ClampMagnitude(correction, maximumSnapStep);
            if (step.sqrMagnitude > 0.00000005f)
                handBody.MovePosition(handBody.position + step);

            lastPhysicalGap = Vector3.Distance(physicalPalm, desiredPalm);
            lastFixedTick = Time.time;

            // Only a partial alignment of the palm normal. Never force
            // rotation about that normal: the controller wrist determines
            // the original arbitrary slicing plane.
            if (maximumAlignDegrees > 0f)
            {
                Vector3 physicalInward = hand.PalmDir;
                Vector3 trackedInward = hand.playerHand.transform
                    .TransformDirection(controllerPalmInward);
                if (physicalInward.sqrMagnitude > 0.5f &&
                    trackedInward.sqrMagnitude > 0.5f)
                {
                    physicalInward.Normalize();
                    trackedInward.Normalize();
                    // Only align a palm broadly oriented toward the NPC;
                    // don't flip the hand by 180 degrees during a brush.
                    if (Vector3.Dot(trackedInward, -outward) > -0.25f)
                    {
                        Quaternion aligned = Quaternion.FromToRotation(
                            physicalInward, -outward) * handBody.rotation;
                        handBody.MoveRotation(Quaternion.RotateTowards(
                            handBody.rotation, aligned, maximumAlignDegrees));
                    }
                }
            }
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
                        Debug.LogWarning("[Cleave v0.6] Missing hand pose: " + poseId);
                        poseMissingLogged = true;
                    }
                    return;
                }
                hand.poser.SetTargetPose(grapplePose, true, true, true, true, true);
                hand.poser.SetTargetWeight(0f, true);
                ownsPose = true;
                poseAvailable = true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Cleave v0.6] Magnetic finger pose unavailable: " +
                    exception.Message);
                poseAvailable = false;
                ownsPose = false;
            }
        }

        private void LateUpdate()
        {
            if (!Attached || !poseAvailable || !ownsPose || !hand.poser ||
                !targetCollider) return;

            // Thin limbs curl more firmly; broad torso/back surfaces remain
            // more open. Fingertips have independent ClosestPoint-based curls.
            float fingerEase = Mathf.Clamp01((0.13f - lastPhysicalGap) / 0.10f);
            float baseline = (targetCollider is CapsuleCollider ? limbCurl : flatCurl)
                * fingerEase;
            float thumb = FingerCurl(HandPoseData.FingerType.Thumb, baseline * 0.82f);
            float index = FingerCurl(HandPoseData.FingerType.Index, baseline);
            float middle = FingerCurl(HandPoseData.FingerType.Middle, baseline);
            float ring = FingerCurl(HandPoseData.FingerType.Ring, baseline);
            float little = FingerCurl(HandPoseData.FingerType.Little, baseline * 0.92f);

            hand.poser.SetTargetWeight(Mathf.Max(index, middle), false);
            hand.poser.UpdatePoseThumb(thumb);
            hand.poser.UpdatePoseIndex(index);
            hand.poser.UpdatePoseMiddle(middle);
            hand.poser.UpdatePoseRing(ring);
            hand.poser.UpdatePoseLittle(little);
        }

        private float FingerCurl(HandPoseData.FingerType type, float baseline)
        {
            RagdollHand.Finger finger = hand.GetFinger(type);
            if (finger == null || !finger.tip) return baseline;
            Vector3 tip = finger.tip.position;
            Vector3 nearest = targetCollider.ClosestPoint(tip);
            float gap = Vector3.Distance(tip, nearest);
            float extra = Mathf.Clamp01((gap - 0.008f) / 0.055f) * 0.23f;
            return Mathf.Clamp(baseline + extra, 0.04f, maximumCurl);
        }

        public void Release()
        {
            if (active)
                releaseBlockUntil = Time.time + 0.14f;
            if (collisionGuard) collisionGuard.RequestRelease();
            if (ownsPose && hand && hand.poser && !hand.grabbedHandle)
            {
                try { hand.poser.ResetTargetPose(); }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Cleave v0.6] Pose reset: " + exception.Message);
                }
            }

            active = false;
            ownsPose = false;
            poseAvailable = false;
            hand = null;
            target = null;
            targetPart = null;
            targetCollider = null;
            handBody = null;
            surfaceTransform = null;
            lastPhysicalGap = float.MaxValue;
        }

        private void OnDisable() { Release(); }
        private void OnDestroy() { Release(); }
    }
}

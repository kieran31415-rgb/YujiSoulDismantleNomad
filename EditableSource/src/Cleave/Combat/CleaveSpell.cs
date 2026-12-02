using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using ShrineNomad;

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
        // The trigger is binary; squeeze depth never changes cut strength.
        public float activationThreshold = 0.12f;
        public float doubleTapWindow = 0.25f;
        public float weakHoldSeconds = 0.12f;
        public float minorDamage = 3.0f;
        public float minorStaggerSeconds = 0.36f;
        // Size of the *game's native* FleshSlash wound, NOT the decorative
        // black/white Shrine slash. 2.5x is the minimum accepted.
        public float minorNativeWoundLengthMultiplier = 2.5f;
        // Uses the vanilla "SliceFleshChild" blood particle effect.
        public float minorNativeBleedingSeconds = 1.50f;
        // Every Weak Cleave scatters immediately around the contact point.
        public float minorScatterRadius = 0.26f;
        // Minimum seconds between Cleave attempts; never less than 0.8s.
        public float minFullCutInterval = 0.8f;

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
        private readonly RaycastHit[] sweepHits = new RaycastHit[64];
        private Creature minorHoldTarget;
        private float minorHeldSince = -1f;
        private readonly CleaveWeakCadence weakCadence = new CleaveWeakCadence();
        private bool weakLoopAudioPlaying;
        private int weakSlotsThisHold;
        private int weakLandedThisHold;
        private float nextWeakTelemetryAt;
        private SurfaceContact contact;
        private bool hasContact;
        private Vector3 smoothedPalmVelocity;
        private float nextScan;
        private float nextFullCut;
        private bool triggerPreviouslyHeld;
        // A press can wait briefly for the physics contact to settle, but
        // only while the trigger remains held (never after release).
        private float pendingPressUntil = -1f;
        private float heldSwipeTravel;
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
            if (!ShrineRuntime.CleaveOn)
            {
                if (castingHandPose) castingHandPose.Release();
                DropContact();
                ResetTriggerGesture();
                return;
            }
            if (spellCaster == null ||
                !object.ReferenceEquals(spellCaster.spellInstance, this))
            {
                if (castingHandPose) castingHandPose.Release();
                DropContact();
                ResetTriggerGesture();
                return;
            }
            if (Time.frameCount == lastTickFrame) return;
            lastTickFrame = Time.frameCount;
            if (spellCaster.ragdollHand && ShrineNomad.ShrineInputGuard.Blocked(spellCaster.ragdollHand))
            {
                // Menu / spell wheel input: never casts Cleave or Spiderweb.
                if (castingHandPose) castingHandPose.Release();
                DropContact();
                ResetTriggerGesture();
                ShrineNomad.ShrineSpiderweb.Cancel();
                return;
            }
            try { Tick(); }
            catch (Exception exception)
            {
                DropContact();
                blockedUntil = ShrineNomad.ShrineFocusTime.Now + 0.35f;
                ResetTriggerGesture();
                Debug.LogError("[Cleave v0.8.26] Selected-tick failure: " + exception);
            }
        }

        // Selecting Cleave enables magnetic palm contact without trigger input.
        // Only an explicit trigger press or held-trigger hand sweep can cut.
        public override void Fire(bool active) { }
        public override void FireAxis(float axis) { }
        public override void UpdateCaster() { SelectedTick(); }

        private void Tick()
        {
            if (ShrineNomad.ShrineFocusTime.Now < blockedUntil || spellCaster == null) return;
            RagdollHand hand = spellCaster.ragdollHand;
            if (!hand || !hand.palmCollider || !hand.playerHand ||
                hand.playerHand.controlHand == null)
            {
                if (castingHandPose) castingHandPose.Release();
                DropContact();
                ResetTriggerGesture();
                return;
            }

            if (activeHand != hand)
            {
                if (castingHandPose) castingHandPose.Release();
                DropContact();
                if (follower) UnityEngine.Object.Destroy(follower);
                follower = null;
                blockedUntil = 0f;
                activeHand = hand;
                axesCalibrated = false;
                hasPreviousPalm = false;
                smoothedPalmVelocity = Vector3.zero;
                ResetTriggerGesture();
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
            float dt = ShrineNomad.ShrineFocusTime.Now - previousPalmTime;
            if (hasPreviousPalm && dt > 0.001f && dt < 0.15f)
            {
                movement = Vector3.ClampMagnitude((palm - previousTrackedPalm) / dt, 5f);
                smoothedPalmVelocity = Vector3.Lerp(smoothedPalmVelocity,
                    movement, Mathf.Clamp01(dt * 15f));
            }
            else smoothedPalmVelocity = Vector3.zero;
            // Retain the previous actual controller position for swept contact.
            Vector3 sweepFrom = hasPreviousPalm ? previousTrackedPalm : palm;
            previousTrackedPalm = palm;
            previousPalmTime = ShrineNomad.ShrineFocusTime.Now;
            hasPreviousPalm = true;

            // Release stale magnetic contacts after lethal hits so subsequent weak casts can reattach.
            // Corpses stay valid contacts: Cleave cuts the dead into pieces too.
            if (hasContact && (!contact.creature ||
                !contact.creature.gameObject.activeInHierarchy || !contact.part || !contact.collider))
            {
                DropContact();
                reattachAfter = ShrineNomad.ShrineFocusTime.Now + 0.06f;
            }
            RagdollPart grabbedPart = GrabbedNpcPart(hand);
            bool actualGrab = grabbedPart != null;
            if (hand.grabbedHandle && hasContact)
                DropContact(); // native grabbing owns the hand/pose/hold

            if (!hand.grabbedHandle && ShrineNomad.ShrineFocusTime.Now >= reattachAfter)
            {
                if (hasContact && (follower == null || !follower.Attached))
                    DropContact();

                if (!hasContact && ShrineNomad.ShrineFocusTime.Now >= nextScan &&
                    (follower == null || follower.CanAttach))
                {
                    nextScan = ShrineNomad.ShrineFocusTime.Now + Mathf.Max(0.015f, surfaceScanInterval);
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
                            // Magnetic adhesion is silent; do not play Mahoraga grab audio.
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

            // Optional scissor preview round the limb the hand is on (purely visual).
            if (hasContact && contact.collider)
                CleaveScissorPreview.Draw(contact.collider, contact.position, contact.outward, fingerAxis);
            else if (actualGrab)
            {
                // Grabbing someone by hand drops the magnetic contact (the game owns the hand then), but the
                // preview still belongs on whatever that hand is holding.
                Collider held = NearestCollider(grabbedPart, palm);
                if (held)
                {
                    Vector3 at = held.ClosestPoint(palm);
                    Vector3 outward = palm - held.bounds.center;
                    if (outward.sqrMagnitude < 1e-6f) outward = -hand.PalmDir;
                    CleaveScissorPreview.Draw(held, at, outward.normalized, fingerAxis);
                }
            }
            // R46 Strong Cleave: holding someone (grabbed, or magnetically on them) builds a charge - the rumble
            // starts at 0.3s and grows; at 1.5s (R67, was 3s) the next Cleave is a Strong Cleave.
            Creature holding = actualGrab && grabbedPart && grabbedPart.ragdoll ? grabbedPart.ragdoll.creature
                : (hasContact && follower && follower.Attached ? contact.creature : null);
            TickStrongHold(hand, holding, palm);
            float pressure = Mathf.Clamp01(hand.playerHand.controlHand.useAxis);
            bool triggerHeld = pressure >= activationThreshold;
            // Spiderweb: Cleave's palm held to the floor with the trigger down for 1s.
            // While it is charging it owns the trigger, so no normal cut can fire.
            if (ShrineNomad.ShrineSpiderweb.SlowActive) { DropContact(); return; }   // punches only during the web's slow motion
            if (ShrineNomad.ShrineSpiderweb.Tick(hand, palm, triggerHeld, hasContact))
            {
                // Palm pressed flat to the floor, not Cleave's index-finger curl.
                if (castingHandPose) castingHandPose.Release();
                ShrineNomad.ShrineFallenOpenHandPose flat = hand.GetComponent<ShrineNomad.ShrineFallenOpenHandPose>();
                if (!flat) flat = hand.gameObject.AddComponent<ShrineNomad.ShrineFallenOpenHandPose>();
                flat.Request(hand, true);
                triggerPreviouslyHeld = triggerHeld;
                pendingPressUntil = -1f;
                heldSwipeTravel = 0f;
                return;
            }
            bool justPressed = triggerHeld && !triggerPreviouslyHeld;
            triggerPreviouslyHeld = triggerHeld;
            // Visual Intensity: a landing cut rumbles the hand that is cutting.
            if (triggerHeld) ShrineNomad.ShrineVfx.Caster(hand);
            if (justPressed && ShrineRuntime.CleaveOn && ShrineNomad.ShrineFocusTime.Now >= nextFullCut)
                pendingPressUntil = ShrineNomad.ShrineFocusTime.Now + 0.16f;
            if (!triggerHeld)
            {
                // A released trigger cancels all pending damage, not magnetism.
                // Keep the existing magnetic contact and GrappleLimb pose.
                pendingPressUntil = -1f;
                heldSwipeTravel = 0f;
            }
            else if (dt > 0.001f && dt < 0.15f &&
                movement.magnitude >= Mathf.Max(0.18f, minimumSwipeSpeed))
            {
                heldSwipeTravel = Mathf.Min(0.4f,
                    heldSwipeTravel + Vector3.Distance(sweepFrom, palm));
            }
            else heldSwipeTravel = 0f;

            // While holding Cleave's trigger in free space, use a subtle,
            // slightly open hand instead of the default one-finger curl.
            // Do not touch actual grabs or the existing magnetic grip pose.
            if (castingHandPose)
                castingHandPose.Request(hand, pressure >= 0.10f &&
                    !hand.grabbedHandle &&
                    (follower == null || !follower.Attached));
            // Two distinct ways to Cleave:
            // (1) press the trigger against an already touched/grabbed NPC;
            // (2) keep it held while physically swiping across a real NPC.
            // Merely maintaining magnetic contact or holding still never cuts.
            if (!triggerHeld || !ShrineRuntime.CleaveOn ||
                ShrineNomad.ShrineFocusTime.Now < nextFullCut) return;
            bool tapCut = ShrineNomad.ShrineFocusTime.Now <= pendingPressUntil;
            bool swipeCut = heldSwipeTravel >= 0.055f &&
                movement.magnitude >= Mathf.Max(0.18f, minimumSwipeSpeed);
            if (!tapCut && !swipeCut) return;

            // Catch physical swipes through a collider even if the magnetic
            // follower has not yet registered attachment at Quest frame rate.
            if (swipeCut && !actualGrab &&
                TryHeldSweepCleave(sweepFrom, palm, fingerAxis))
            {
                pendingPressUntil = -1f;
                heldSwipeTravel = 0f;
                DropContact();
                reattachAfter = ShrineNomad.ShrineFocusTime.Now + Mathf.Max(0.10f, reattachmentLockout);
                return;
            }

            // A loose piece (already cut off a body) under the palm is cut by a trigger tap too.
            if (!actualGrab && tapCut && TryTapCutPiece(palm, fingerAxis, inward))
            {
                pendingPressUntil = -1f;
                heldSwipeTravel = 0f;
                return;
            }
            // Weak Cleave was removed; there is no ambient weak-cut loop.
            bool adhered = !actualGrab && hasContact && follower && follower.Attached;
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
                // The real collider is required. A new magnetic attachment
                // sometimes needs another physics tick before it reports a
                // settled face, so use its initial real contact as fallback.
                if (follower.TryGetCutSurface(out point, out normal))
                { cut.position = point; cut.outward = normal; }
                else if (!cut.collider ||
                    Vector3.Distance(cut.collider.ClosestPoint(palm), palm) > 0.18f)
                    return;
            }
            if (!cut.creature || !cut.creature.gameObject.activeInHierarchy ||
                !cut.part || !cut.collider) return;

            // Consume cooldown on a valid cut attempt, even when the damage
            // bridge rejects it. Do not leave an armed trigger behind.
            nextFullCut = ShrineNomad.ShrineFocusTime.Now + Mathf.Max(0.8f, minFullCutInterval);
            pendingPressUntil = -1f;
            heldSwipeTravel = 0f;
            // Preserve native grab and wrist orientation.
            // The same physical contact now resolves scaled HP before
            // requesting a Zandatsu cut when lethal (or on an old corpse).
            CleaveHitInfo strike=CleaveHitBus.Create(cut.creature,cut.part,
                cut.collider,cut.position,cut.outward,fingerAxis,true);
            ShrineNomad.ShrineFurnaceMarks.MarkCleave(cut.creature);
            bool strongCleave = StrongReady && strongTarget == cut.creature;
            float nominal = strongCleave
                ? (StrongCleaveDamage + StrongCleaveShare * Mathf.Max(0f, cut.creature.maxHealth)) * ShrineTechniqueDamage.ChargedScale   // R69: scales with fingers
                : ShrineTechniqueDamage.CleaveHP(cut.creature);
            if (strongCleave) { strike.visualLengthMultiplier = 3f; strike.visualThicknessMultiplier = 1.8f; }
            if(!ShrineTechniqueDamage.Hit(strike,nominal,false,true,true,ShrineAttack.Cleave))return;
            CleaveV1Cosmetics.PlayCut(cut.position);
            if (strongCleave) FireStrongCleave(hand, cut.position, cut.outward, fingerAxis, nominal);

            Debug.Log("[Cleave v0.6] Mesh cut queued via " +
                (actualGrab ? "native NPC grab: " : "magnetic hold: ") + cut.part.name);
            DropContact(); // NEVER invokes hand.UnGrab or releases a native grab
            if (!actualGrab)
                reattachAfter = ShrineNomad.ShrineFocusTime.Now + Mathf.Max(0.10f, reattachmentLockout);
        }

        // ---- Strong Cleave (R46) -----------------------------------------------------------------------------
        private const float StrongCleaveDamage = 10000f, StrongCleaveShare = .40f;
        private const float StrongHoldSeconds = 1.5f, StrongRumbleFrom = .3f, StrongSlashWidth = 50f;   // R67: 1.5s (was 3s), grabbed or magnetic
        private Creature strongTarget;
        private float strongSince, strongNextBuzz;
        private bool strongCued;
        private bool StrongReady { get { return strongTarget && ShrineNomad.ShrineFocusTime.Now - strongSince >= StrongHoldSeconds; } }

        private void TickStrongHold(RagdollHand hand, Creature holding, Vector3 palm)
        {
            float now = ShrineNomad.ShrineFocusTime.Now;
            if (!holding || holding.isPlayer)
            {
                strongTarget = null; strongCued = false;
                return;
            }
            if (holding != strongTarget) { strongTarget = holding; strongSince = now; strongCued = false; }
            float held = now - strongSince;
            if (held < StrongRumbleFrom) return;
            float grow = Mathf.Clamp01((held - StrongRumbleFrom) / (StrongHoldSeconds - StrongRumbleFrom));
            if (Time.unscaledTime >= strongNextBuzz)
            {
                strongNextBuzz = Time.unscaledTime + Mathf.Lerp(.12f, .04f, grow);
                ShrineNomad.ShrineVfx.Haptic(hand, Mathf.Lerp(.08f, 1f, grow));
            }
            ShrineNomad.ShrineVfx.StrongCleaveCharge(palm, hand, grow, held >= StrongHoldSeconds);
            if (held >= StrongHoldSeconds && !strongCued)
            {
                strongCued = true;
                ShrineNomad.ShrineVfx.StrongCleaveReady(palm, hand);
                Debug.Log("[Cleave] Strong Cleave ready on " + holding.name + " (held " + held.ToString("F1") + "s)");
            }
        }

        /// <summary>The Strong Cleave's 50m slash: from the cut, on into and past the body, along the cut's own line.</summary>
        private void FireStrongCleave(RagdollHand hand, Vector3 at, Vector3 outward, Vector3 fingerAxis, float nominal)
        {
            Vector3 travel = -outward;
            Camera eye = Camera.main;
            if (travel.sqrMagnitude < .25f && eye) travel = eye.transform.forward;
            travel.Normalize();
            ShrineNomad.ShrineHandSignSlash.Launch(at - travel * .3f, travel, hand, StrongSlashWidth, 1.5f, fingerAxis, true);
            ShrineNomad.ShrineVfx.StrongCleaveFire(at, travel, fingerAxis, hand);
            strongTarget = null; strongCued = false;
            Debug.Log("[Cleave] STRONG CLEAVE: " + nominal.ToString("F0") + " damage and a " + StrongSlashWidth + "m slash along the cut");
        }

        private void ResetTriggerGesture()
        {
            triggerPreviouslyHeld = false;
            pendingPressUntil = -1f;
            heldSwipeTravel = 0f;
            // Cooldown survives temporary contact loss and trigger release.
        }

        private void ResetMinorHold()
        {
            if (weakCadence.Active)
            {
                Debug.Log("[SHRINE v0.7.7] Weak hold ended: slots=" +
                    weakSlotsThisHold + " nativeHits=" + weakLandedThisHold);
            }
            weakCadence.Stop();
            CleaveV1Cosmetics.StopWeakLoop();
            weakLoopAudioPlaying = false;
            minorHoldTarget = null;
            minorHeldSince = -1f;
            weakSlotsThisHold = 0;
            weakLandedThisHold = 0;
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

        // Only contact with an actual living NPC ragdoll can queue a
        // Zandatsu dismemberment. Swept sphere prevents skipping thin limbs
        // when the controller crosses them between Quest render frames.
        private bool TryHeldSweepCleave(Vector3 start,Vector3 end,Vector3 cutAxis)
        {
            Vector3 displacement=end-start;
            float length=displacement.magnitude;
            if(length<0.002f || cutAxis.sqrMagnitude<0.25f) return false;
            Vector3 direction=displacement/length;
            int hits=Physics.SphereCastNonAlloc(start,0.085f,direction,
                sweepHits,length,~0,QueryTriggerInteraction.Ignore);
            // Resolve nearest physical contact first, avoiding arbitrary
            // targets behind the first ragdoll.
            for(int i=0;i<hits;i++)
                for(int j=i+1;j<hits;j++)
                    if(sweepHits[j].distance<sweepHits[i].distance)
                    { RaycastHit tmp=sweepHits[i];sweepHits[i]=sweepHits[j];sweepHits[j]=tmp; }
            for(int i=0;i<hits;i++)
            {
                RaycastHit hit=sweepHits[i];
                if(TryHeldSweepCollider(hit.collider,hit.point,hit.normal,cutAxis))
                    return true;
            }
            // SphereCast can omit colliders already overlapping its origin.
            // Endpoint overlap handles hand-on-skin sweeps without magnetism.
            int count=Physics.OverlapSphereNonAlloc(end,0.085f,
                candidates,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                Collider c=candidates[i];
                candidates[i]=null;
                if(!c)continue;
                Vector3 surface=c.ClosestPoint(end);
                Vector3 outward=end-surface;
                if(outward.sqrMagnitude<0.0001f)
                    outward=end-c.bounds.center;
                if(outward.sqrMagnitude<0.0001f)
                    outward=-direction;
                if(TryHeldSweepCollider(c,surface,outward.normalized,cutAxis))
                    return true;
            }
            return false;
        }

        private bool TryTapCutPiece(Vector3 palm,Vector3 cutAxis,Vector3 inward)
        {
            int count=Physics.OverlapSphereNonAlloc(palm,0.14f,candidates,~0,QueryTriggerInteraction.Ignore);
            Collider best=null;float bestD=float.MaxValue;
            for(int i=0;i<count;i++)
            {
                Collider c=candidates[i];candidates[i]=null;
                if(!c||!c.enabled||c.isTrigger||!ShrineNomad.ShrineZandatsuBridge.IsPiece(c))continue;
                float d=(c.ClosestPoint(palm)-palm).sqrMagnitude;
                if(d<bestD){bestD=d;best=c;}
            }
            if(!best)return false;
            Vector3 point=best.ClosestPoint(palm);
            Vector3 normal=palm-point;if(normal.sqrMagnitude<1e-6f)normal=-inward;
            nextFullCut=ShrineNomad.ShrineFocusTime.Now+Mathf.Max(0.35f,minFullCutInterval*.5f);
            if(ShrineTechniqueDamage.Piece(best,point,cutAxis,normal.normalized,ShrineAttack.Cleave))
            {
                CleaveHitBus.Strong(CleaveHitBus.Create(null,null,best,point,normal.normalized,cutAxis.normalized,true));
                CleaveV1Cosmetics.PlayCut(point);
            }
            return true;
        }

        private bool TryHeldSweepCollider(Collider c,Vector3 point,
            Vector3 normal,Vector3 cutAxis)
        {
            if(!c || !c.enabled || c.isTrigger)return false;
            // Loose pieces of the already-cut dead are cut again along the hand.
            if(ShrineNomad.ShrineZandatsuBridge.IsPiece(c))
            {
                nextFullCut = ShrineNomad.ShrineFocusTime.Now + Mathf.Max(0.35f, minFullCutInterval*.5f);
                if(ShrineTechniqueDamage.Piece(c,point,cutAxis,normal,ShrineAttack.Cleave))
                {
                    CleaveHitBus.Strong(CleaveHitBus.Create(null,null,c,point,normal.normalized,cutAxis.normalized,true));
                    CleaveV1Cosmetics.PlayCut(point);
                }
                return true;
            }
            if(!c.GetComponentInParent<ColliderGroup>())return false;
            RagdollPart part=c.GetComponentInParent<RagdollPart>();
            if(!part || !part.ragdoll)return false;
            Creature target=part.ragdoll.creature;
            if(!target || target.isPlayer ||
                !target.gameObject.activeInHierarchy)return false;
            if(normal.sqrMagnitude<0.1f) return false;
            // This is a genuine body contact, so the attempt consumes its
            // cooldown before the damage bridge is asked to apply the cut.
            nextFullCut = ShrineNomad.ShrineFocusTime.Now + Mathf.Max(0.8f, minFullCutInterval);
            CleaveHitInfo strike=CleaveHitBus.Create(target,part,c,point,
                normal.normalized,cutAxis.normalized,true);
            if(ShrineTechniqueDamage.Hit(strike,
                ShrineTechniqueDamage.CleaveHP(target),false,true,true,ShrineAttack.Cleave))
            {
                CleaveV1Cosmetics.PlayCut(point);
                Debug.Log("[SHRINE COMBAT] Held hand sweep hit: "+part.name);
            }
            return true; // One physical contact/attempt, even if damage failed.
        }

        /// <summary>The collider of a grabbed ragdoll part nearest the palm (the limb actually in the hand).</summary>
        private static Collider NearestCollider(RagdollPart part, Vector3 palm)
        {
            if (!part) return null;
            Collider best = null; float bestDistance = float.MaxValue;
            foreach (Collider c in part.GetComponentsInChildren<Collider>())
            {
                if (!c || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                float d = (c.ClosestPoint(palm) - palm).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = c; }
            }
            return best;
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
            ResetTriggerGesture();
            smoothedPalmVelocity = Vector3.zero;
            adhesionHaptics.Reset();
            nextScan = 0f;
            nextFullCut = 0f;
            reattachAfter = 0f;
            blockedUntil = 0f;
            base.Unload();
        }
    }
}

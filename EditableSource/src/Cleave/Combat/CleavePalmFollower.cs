using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using ShrineNomad;

namespace CleaveNomad
{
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
        public bool CanAttach { get { return ShrineNomad.ShrineFocusTime.Now >= releaseBlockUntil; } }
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
                    ShrineNomad.ShrineFocusTime.Now - contactStarted >= settleTime &&
                    ShrineNomad.ShrineFocusTime.Now - lastFixedTick <= 0.11f &&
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
            contactStarted = ShrineNomad.ShrineFocusTime.Now;
            lastFixedTick = ShrineNomad.ShrineFocusTime.Now;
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
            lastFixedTick = ShrineNomad.ShrineFocusTime.Now;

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
                releaseBlockUntil = ShrineNomad.ShrineFocusTime.Now + 0.14f;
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

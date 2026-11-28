using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>Controller-friendly *display* gesture: Quest Touch buttons do not
    /// track ring/pinky individually. Selecting Weak renders two extended
    /// fingers, Strong renders an open palm; domainSeal renders middle/ring
    /// extended with hooked index fingers and tucked thumb/little fingers.
    /// Controller tracking still determines actual hand placement.</summary>
    [DefaultExecutionOrder(10000)]
    public sealed class ShrineDismantleHandPose : MonoBehaviour
    {
        private RagdollHand hand;
        private HandPoseData closingPose;
        private bool requested;
        private bool poseApplied;
        private bool strong;
        private bool sealPose;
        private bool twoFingerSign;
        private float pinchBlend;
        private bool clawSign;
        private int lastFrame = -1;

        /// <summary>pinch 0..1: the Karate hand sign (thumb and index pinched together, the other fingers
        /// loose), blended in from the open palm as it forms.</summary>
        internal void Request(RagdollHand target, bool active, bool heavy, bool domainSeal=false, bool twoFingers=false,
            float pinch=0f, bool claw=false)
        {
            if (hand != target) { Release(); hand = target; }
            requested = active;
            strong = heavy;
            sealPose = domainSeal;
            twoFingerSign = twoFingers;
            pinchBlend = Mathf.Clamp01(pinch);
            clawSign = claw;
            lastFrame = Time.frameCount;
            if (!requested) Release();
        }

        internal void Release()
        {
            requested = false;
            if (poseApplied && hand && hand.poser && !hand.grabbedHandle)
            {
                try { hand.poser.ResetTargetPose(); }
                catch (Exception e) { Debug.LogWarning("[SHRINE] Hand pose reset: " + e.Message); }
            }
            poseApplied = false;
        }

        private void LateUpdate()
        {
            if (!requested || Time.frameCount != lastFrame ||
                !hand || !hand.poser || hand.grabbedHandle)
            {
                if (poseApplied) Release();
                return;
            }
            try
            {
                // Native grip input may replace the poser target each frame.
                // Reassert our selected gesture in LateUpdate while requested.
                {
                    if (closingPose == null)
                        closingPose = Catalog.GetData<HandPoseData>("DefaultClose");
                    if (closingPose == null) return;
                    hand.poser.SetTargetPose(closingPose, true, true, true, true, true);
                    poseApplied = true;
                }
                // The relaxed thumb is never intentionally curled in Weak.
                // Strong: every finger extends. Weak: only ring and little curl.
                hand.poser.SetTargetWeight(0.95f, false);
                if (clawSign && !sealPose)
                {
                    // Claw sign: every finger spread and bent at the middle like a hook, thumb out wide.
                    hand.poser.UpdatePoseThumb(0.18f);
                    hand.poser.UpdatePoseIndex(0.42f);
                    hand.poser.UpdatePoseMiddle(0.48f);
                    hand.poser.UpdatePoseRing(0.52f);
                    hand.poser.UpdatePoseLittle(0.56f);
                    return;
                }
                if (pinchBlend > 0f && !sealPose && !twoFingerSign)
                {
                    // Karate hand sign: thumb and index pinched together, middle/ring/little loosely curled.
                    float k = pinchBlend;
                    hand.poser.UpdatePoseThumb(Mathf.Lerp(0.06f, 0.58f, k));
                    hand.poser.UpdatePoseIndex(Mathf.Lerp(0f, 0.64f, k));
                    hand.poser.UpdatePoseMiddle(Mathf.Lerp(0f, 0.22f, k));
                    hand.poser.UpdatePoseRing(Mathf.Lerp(0f, 0.32f, k));
                    hand.poser.UpdatePoseLittle(Mathf.Lerp(0f, 0.4f, k));
                    return;
                }
                if (twoFingerSign && !sealPose)
                {
                    // Strong Dismantle sign: index + middle held up,
                    // ring + little + thumb folded in.
                    hand.poser.UpdatePoseThumb(0.90f);
                    hand.poser.UpdatePoseIndex(0f);
                    hand.poser.UpdatePoseMiddle(0f);
                    hand.poser.UpdatePoseRing(1f);
                    hand.poser.UpdatePoseLittle(1f);
                    return;
                }
                hand.poser.UpdatePoseThumb(sealPose ? 0.92f : 0.06f);
                // Hooked index fingers: curl halfway rather than forming closed fists.
                // Middle and ring are extended, thumb and pinky folded.
                hand.poser.UpdatePoseIndex(sealPose ? 0.66f : 0f);
                hand.poser.UpdatePoseMiddle(0.0f);
                hand.poser.UpdatePoseRing(sealPose ? 0f : (strong ? 0f : 0.88f));
                hand.poser.UpdatePoseLittle(sealPose ? 1f : (strong ? 0f : 0.88f));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SHRINE] Dismantle pose unavailable: " + e.Message);
                Release();
            }
        }
        private void OnDisable() { Release(); }
        private void OnDestroy() { Release(); }
    }
}

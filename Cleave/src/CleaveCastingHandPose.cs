using System;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// A subtle open/relaxed casting hand while a trigger is pressed
    /// WITHOUT adhesion. Prevents the default lone index-finger curl.
    ///
    /// Never overrides:
    /// - an actual in-game grab (native grip owns its finger pose)
    /// - Cleave's magnetic palm follower (it owns its GrappleLimb pose)
    /// - a different selected spell.
    ///
    /// The pose only runs while the owner requests it each frame.
    /// </summary>
    // Drive the relaxed casting pose after standard hand animation updates.
    [DefaultExecutionOrder(10000)]
    public sealed class CleaveCastingHandPose : MonoBehaviour
    {
        private RagdollHand hand;
        private HandPoseData relaxed;
        private bool ownsPose;
        private bool disabledLogged;
        private bool requested;
        private int lastFrame = -100;
        private float blend;

        public void Request(RagdollHand selected, bool shouldOpen)
        {
            if (hand != selected)
            {
                Release();
                hand = selected;
            }
            requested = shouldOpen;
            lastFrame = Time.frameCount;
            if (!shouldOpen && ownsPose) Release();
        }

        public void Release()
        {
            requested = false;
            blend = 0f;
            if (ownsPose && hand && hand.poser)
            {
                // Ordinary grabbing takes precedence if the player just
                // grabbed a handle on the same frame.
                if (!hand.grabbedHandle)
                {
                    try { hand.poser.ResetTargetPose(); }
                    catch (Exception error)
                    {
                        Debug.LogWarning("[Cleave 1.6] Hand pose reset: " +
                            error.Message);
                    }
                }
            }
            ownsPose = false;
        }

        private void LateUpdate()
        {
            if (!requested || Time.frameCount != lastFrame ||
                !hand || !hand.poser || hand.grabbedHandle)
            {
                if (ownsPose) Release();
                return;
            }

            try
            {
                if (!ownsPose)
                {
                    if (relaxed == null)
                        relaxed = Catalog.GetData<HandPoseData>("DefaultClose");
                    if (relaxed == null)
                    {
                        if (!disabledLogged)
                        {
                            disabledLogged = true;
                            Debug.LogWarning("[Cleave 1.6] DefaultClose pose unavailable");
                        }
                        return;
                    }
                    hand.poser.SetTargetPose(relaxed, true, true, true, true, true);
                    ownsPose = true;
                    blend = 0f;
                }

                // A slightly open, relaxed hand, not a fist or a single
                // curled index finger. The user's wrist still aims the cut.
                blend = Mathf.MoveTowards(blend, 1f, Time.unscaledDeltaTime * 12f);
                hand.poser.SetTargetWeight(0.16f * blend, false);
                hand.poser.UpdatePoseThumb(0.13f * blend);
                hand.poser.UpdatePoseIndex(0.065f * blend);
                hand.poser.UpdatePoseMiddle(0.13f * blend);
                hand.poser.UpdatePoseRing(0.16f * blend);
                hand.poser.UpdatePoseLittle(0.18f * blend);
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Cleave 1.6] Casting hand pose: " +
                    error.Message);
                Release();
            }
        }

        private void OnDisable() { Release(); }
        private void OnDestroy() { Release(); }
    }
}

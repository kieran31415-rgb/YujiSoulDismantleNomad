using System;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Cleave 1.5.1: one gentle haptic tick on successful MAGNETIC attachment.
    /// No rumble while adhering, no rumble on a failed capture, no changes to
    /// physical grip, trigger state, Zandatsu or Minor Cleave damage.
    /// </summary>
    public sealed class CleaveAdhesionHaptics
    {
        private RagdollHand previousHand;
        private float nextPulseAt;

        public void OnAttached(RagdollHand hand, float strength, float cooldownSeconds)
        {
            if (!hand || !hand.playerHand ||
                hand.playerHand.controlHand == null || hand.grabbedHandle)
                return;

            // Prevent a jarring series of buzzes if the NPC is released and
            // reacquired rapidly or if the hand jitters around a surface.
            if (hand != previousHand)
            {
                previousHand = hand;
                nextPulseAt = 0f;
            }
            if (ShrineNomad.ShrineFocusTime.Now < nextPulseAt) return;
            nextPulseAt = ShrineNomad.ShrineFocusTime.Now + Mathf.Max(0.22f, cooldownSeconds);
            if (strength <= 0f) return;

            try
            {
                // Use the game's own per-hand haptic API. HapticShort is a
                // brief one-shot pulse, not a sustained controller rumble.
                hand.playerHand.controlHand.HapticShort(
                    Mathf.Clamp(strength, 0.05f, 0.45f));
            }
            catch (Exception error)
            {
                // A missing/unsupported Quest haptic implementation should
                // NEVER break the magnetic hold or prevent a Cleave.
                Debug.LogWarning("[Cleave 1.5.1] Adhesion haptic unavailable: " +
                    error.Message);
            }
        }

        public void Reset()
        {
            previousHand = null;
            nextPulseAt = 0f;
        }
    }
}

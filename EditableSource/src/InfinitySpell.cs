using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// The Infinity spell. Hold the trigger: Infinity is up while you hold it, and that hand makes Gojo's sign (index
    /// and middle fingers up, the rest closed). Double tap the trigger: it stays up (even after switching spells, levels
    /// or restarting) until you double tap it again, and your hand is left free. No orb, no particles.
    /// </summary>
    public sealed class InfinitySpell : SpellCastCharge
    {
        private const float PressOn = 0.62f, PressOff = 0.45f;
        private const float DoubleTapWindow = 0.35f;
        private const float SignDelay = 0.12f;   // the quick taps of a double tap don't flick the fingers
        internal const string SignPoseId = "InfinitySign";
        private static readonly List<InfinitySpell> live = new List<InfinitySpell>();
        private static HandPoseData sign;

        private SpellCaster caster;
        private bool pressed;
        private float lastPress = -10f;
        private float pressStart;
        private int lastFrame = -1;
        private RagdollHand signHand;   // the hand currently making the sign
        private bool signYielded;       // something else (a grab, a menu) took that hand over while you held the trigger

        public override void Load(SpellCaster sc)
        {
            base.Load(sc);
            caster = sc;
            pressed = false;
            lastPress = -10f;
            if (!live.Contains(this)) live.Add(this);
        }

        public override void Unload()
        {
            Release();
            live.Remove(this);
            base.Unload();
        }

        public override void Fire(bool active) { }
        public override void FireAxis(float axis) { }
        public override void UpdateCaster() { Tick(); }

        private void Release()
        {
            if (caster) InfinityState.SetHold(caster.side, false);
            pressed = false;
            Sign(null, false);
        }

        /// <summary>Polled by the runner as well, so a skipped spell update never sticks Infinity on.</summary>
        internal static void TickAll()
        {
            for (int i = live.Count - 1; i >= 0; i--)
            {
                InfinitySpell s = live[i];
                if (s == null) { live.RemoveAt(i); continue; }
                s.Tick();
            }
        }

        private void Tick()
        {
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            if (!caster || !ReferenceEquals(caster.spellInstance, this))
            {
                Release();
                if (!caster || caster.spellInstance != null && !ReferenceEquals(caster.spellInstance, this)) live.Remove(this);
                return;
            }
            RagdollHand hand = caster.ragdollHand;
            if (!hand || !hand.playerHand || hand.playerHand.controlHand == null) { Release(); return; }
            float axis = 0f;
            try { axis = hand.playerHand.controlHand.useAxis; } catch (Exception) { }
            bool now = pressed ? axis > PressOff : axis >= PressOn;
            if (now && !pressed)
            {
                float t = Time.unscaledTime;
                pressStart = t;
                if (t - lastPress <= DoubleTapWindow)
                {
                    InfinityState.Toggle(hand);
                    lastPress = -10f;
                }
                else lastPress = t;
            }
            pressed = now;
            InfinityState.SetHold(caster.side, pressed);
            // The sign is held only while you hold Infinity up yourself (and the hand isn't holding anything).
            Sign(hand, pressed && !hand.grabbedHandle && Time.unscaledTime - pressStart >= SignDelay);
        }

        /// <summary>Gojo's hand sign on this hand while it's held; the hand goes back to following your fingers after.</summary>
        private void Sign(RagdollHand hand, bool show)
        {
            try
            {
                if (!show || !hand)
                {
                    signYielded = false;
                    DropSign();
                    return;
                }
                if (signHand && signHand != hand) DropSign();
                if (signYielded) return;
                RagdollHandPoser poser = hand.poser;
                if (!poser) return;
                if (sign == null) sign = Catalog.GetData<HandPoseData>(SignPoseId, false);
                if (sign == null || sign.GetCreaturePose(hand.creature) == null) return;   // no sign for this body
                if (signHand == hand && poser.targetHandPoseData != sign)
                {
                    // Something else posed this hand (the game's own grab, a menu): it keeps it until you let go.
                    signHand = null;
                    signYielded = true;
                    return;
                }
                if (signHand != hand)
                {
                    poser.SetTargetPose(sign, false, false, false, false, false);
                    signHand = hand;
                }
                poser.SetTargetWeight(1f, true);   // the fingers move into the sign at their own speed
            }
            catch (Exception e)
            {
                signHand = null;
                Debug.LogWarning("[Infinity] Hand sign: " + e.Message);
            }
        }

        /// <summary>The hand goes back to following your fingers, starting from the sign so nothing jumps.</summary>
        private void DropSign()
        {
            RagdollHand hand = signHand;
            signHand = null;
            if (!hand) return;
            RagdollHandPoser poser = hand.poser;
            if (!poser || poser.targetHandPoseData != sign) return;   // something else is posing it now: leave that be
            poser.ResetTargetPose();
            // Start from where the sign left the fingers (index and middle out, the rest as closed as they got), so
            // nothing jumps; from there they follow your own fingers again.
            poser.UpdatePoseIndex(0f);
            poser.UpdatePoseMiddle(0f);
            poser.UpdatePoseThumb(poser.thumbCloseWeight);
            poser.UpdatePoseRing(poser.ringCloseWeight);
            poser.UpdatePoseLittle(poser.littleCloseWeight);
        }
    }
}

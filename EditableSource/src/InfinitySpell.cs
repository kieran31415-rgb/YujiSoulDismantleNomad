using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// The Infinity spell. Hold the trigger: Infinity is up while you hold it. Double tap the trigger: it stays up
    /// (even after switching spells, levels or restarting) until you double tap it again. No orb, no particles.
    /// </summary>
    public sealed class InfinitySpell : SpellCastCharge
    {
        private const float PressOn = 0.62f, PressOff = 0.45f;
        private const float DoubleTapWindow = 0.35f;
        private static readonly List<InfinitySpell> live = new List<InfinitySpell>();

        private SpellCaster caster;
        private bool pressed;
        private float lastPress = -10f;
        private int lastFrame = -1;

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
                if (t - lastPress <= DoubleTapWindow)
                {
                    InfinityState.Toggle(hand);
                    lastPress = -10f;
                }
                else lastPress = t;
            }
            pressed = now;
            InfinityState.SetHold(caster.side, pressed);
        }
    }
}

using System;
using System.IO;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>
    /// Whether Infinity is up. Holding the trigger with the spell keeps it up while held; a double tap
    /// latches it on (remembered across levels, deaths and restarts) and another double tap turns it off.
    /// </summary>
    internal static class InfinityState
    {
        private static bool holdLeft, holdRight;
        private static bool toggled, loaded;
        private static bool wasActive;
        internal static event Action Deactivated;
        internal static event Action Activated;

        internal static bool Toggled { get { Load(); return toggled; } }

        /// <summary>Infinity is up this frame: latched on or held, with a living player body.</summary>
        internal static bool Active
        {
            get
            {
                Load();
                if (!toggled && !holdLeft && !holdRight) return false;
                Creature player = InfinityPlayer.Creature;
                return player && !player.isKilled;
            }
        }

        internal static void SetHold(Side side, bool held)
        {
            if (side == Side.Left) holdLeft = held; else holdRight = held;
        }

        internal static void Toggle(RagdollHand hand)
        {
            Load();
            toggled = !toggled;
            Save();
            Debug.Log("[Infinity] " + (toggled ? "Latched on (double tap)" : "Turned off (double tap)"));
            InfinityHaptics.Toggle(hand, toggled);
            if (toggled) InfinityGlow.Flash(hand);
        }

        /// <summary>Called once per frame by the runner, before anything reads Active.</summary>
        internal static void Tick()
        {
            bool now = Active;
            if (now == wasActive) return;
            wasActive = now;
            try
            {
                if (now) { if (Activated != null) Activated(); }
                else if (Deactivated != null) Deactivated();
            }
            catch (Exception e) { Debug.LogException(e); }
            Debug.Log("[Infinity] " + (now ? "Up" : "Down"));
        }

        internal static bool WasActive { get { return wasActive; } }

        private static string FilePath
        {
            get { return Path.Combine(Application.persistentDataPath, "Infinity_state.txt"); }
        }

        private static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (File.Exists(FilePath))
                    toggled = File.ReadAllText(FilePath).Trim() == "on";
            }
            catch (Exception e) { Debug.LogWarning("[Infinity] Could not read saved state: " + e.Message); }
            if (toggled) Debug.Log("[Infinity] Restored: latched on from last session");
        }

        private static void Save()
        {
            try { File.WriteAllText(FilePath, toggled ? "on" : "off"); }
            catch (Exception e) { Debug.LogWarning("[Infinity] Could not save state: " + e.Message); }
        }
    }

    /// <summary>One buzz for on, two for off.</summary>
    internal static class InfinityHaptics
    {
        private static RagdollHand pendingHand;
        private static float pendingAt = -1f;

        internal static void Toggle(RagdollHand hand, bool on)
        {
            Buzz(hand, on ? 0.9f : 0.7f);
            if (!on) { pendingHand = hand; pendingAt = Time.unscaledTime + 0.14f; }
        }

        internal static void Tick()
        {
            if (pendingAt < 0f || Time.unscaledTime < pendingAt) return;
            pendingAt = -1f;
            Buzz(pendingHand, 0.7f);
            pendingHand = null;
        }

        private static void Buzz(RagdollHand hand, float strength)
        {
            try
            {
                if (hand && hand.playerHand && hand.playerHand.controlHand != null)
                    hand.playerHand.controlHand.HapticShort(strength, false);
            }
            catch (Exception) { }
        }
    }
}

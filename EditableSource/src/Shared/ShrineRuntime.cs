using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Session-local Incarnation state. The Fallen is always selectable;
    /// Cleave, Dismantle and Furnace become available while Incarnated (or always, per technique,
    /// when its "Needs The Fallen" option is off).
    /// Finger collection is deliberately outside this combat test.
    /// </summary>
    internal static class ShrineRuntime
    {
        public static bool IsActive { get; private set; }
        // Each technique needs The Fallen unless its "Needs The Fallen" option (The Fallen's Incarnation) is off.
        /// <summary>Dismantle (every mode, including Karate and the hand sign) may be used right now.</summary>
        public static bool DismantleOn { get { return IsActive || !ShrineFallenSettings.DismantleNeedsFallen; } }
        /// <summary>Cleave and Spiderweb may be used right now.</summary>
        public static bool CleaveOn { get { return IsActive || !ShrineFallenSettings.CleaveNeedsFallen; } }
        /// <summary>The regular Furnace may be used right now (the domain always needs The Fallen).</summary>
        public static bool FurnaceOn { get { return IsActive || !ShrineFallenSettings.FurnaceNeedsFallen; } }
        /// <summary>The Dismantle wheel entry is shown: Dismantle is usable, or (Combined Shrine) Cleave is.</summary>
        public static bool DismantleWheelOn { get { return DismantleOn || (ShrineAppearanceSettings.CombinedTechnique && CleaveOn); } }
        // Legacy names, kept for older call sites: they now follow Dismantle's availability.
        public static bool CanWeak { get { return DismantleOn; } }
        public static bool CanStrong { get { return DismantleOn; } }
        public static bool CanStrongDismantle { get { return DismantleOn; } }

        // Permanent vessel identity cannot be toggled away, including by a
        // previously-selected Fallen spell instance retained in a player's hand.
        public static void EnforcePermanentIncarnation()
        {
            if(!ShrinePermanentIncarnation.HasCompleted || IsActive || ShrineFingerSettings.NoFingers)return;
            IsActive=true;
            Debug.Log("[SHRINE] Permanent Incarnation: Fallen state locked on; techniques retained");
        }

        public static void ToggleIncarnation()
        {
            if(ShrineFingerSettings.NoFingers){IsActive=false;return;}
            if(ShrinePermanentIncarnation.HasCompleted)
            {
                EnforcePermanentIncarnation();
                return;
            }
            IsActive = !IsActive;
            Debug.Log("[SHRINE] The Fallen: " + (IsActive ? "incarnated" : "released"));
        }

        public static void Reset()
        {
            IsActive = false;
        }
    }
}

using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Finger-dependent Incarnation tuning chosen by the user.
    /// The current standalone SHRINE combat-test build contains no
    /// consumable finger/save-slot progression; its effective count is 20.
    /// Call SetFingerCount from the future finger-consumption system.
    /// Avoid reading unconnected PlayerPrefs/global saves across slots.
    /// </summary>
    internal static class ShrineIncarnationProgress
    {
        private static int fingers=20; // preserves the known 20F combat test
        internal static int Fingers { get { return fingers; } }
        internal static void SetFingerCount(int count)
        {
            fingers=Mathf.Clamp(count,1,20);
            Debug.Log("[SHRINE] Incarnation finger tuning set to "+fingers+
                " (gameplay stats apply next activation)");
        }
        private static float T { get { return (fingers-1f)/19f; } }
        internal static float Move { get { return Mathf.Lerp(1.20f,1.75f,T); } }
        internal static float Lift { get { return Mathf.Lerp(10f,200f,T); } }
        internal static float Strike { get { return Mathf.Lerp(2f,7.5f,T); } }
        // Previously proposed jump-strength targets, NOT a user-confirmed
        // numerical multiplier; isolated here for easy later tuning.
        internal static float Jump { get { return Mathf.Lerp(1.2f,3f,T); } }
        internal static float RegenDelay { get { return Mathf.Lerp(5f,.5f,T); } }
        internal static float HealthPerSecond { get { return Mathf.Lerp(.05f,.20f,T); } }
        internal static float WoundFadeSeconds { get { return Mathf.Lerp(7.5f,1.5f,T); } }
        internal const float AirHopCooldown=.3f;
    }
}

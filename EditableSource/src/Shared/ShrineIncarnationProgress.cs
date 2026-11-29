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
        // Effective fingers: 1/3 of the configured count while burned out (Technique Restoration).
        private static float Effective { get { return ShrineRestoration.Penalised ? Mathf.Max(1f,fingers/3f) : fingers; } }
        internal static int Fingers { get { return Mathf.Clamp(Mathf.RoundToInt(Effective),1,20); } }
        /// <summary>The count chosen in settings, unaffected by burnout.</summary>
        internal static int Configured { get { return fingers; } }
        internal static void SetFingerCount(int count)
        {
            fingers=Mathf.Clamp(count,1,20);
            Debug.Log("[SHRINE] Incarnation finger tuning set to "+fingers+
                " (gameplay stats reapply on the next script update)");
        }
        private static float T { get { return (Effective-1f)/19f; } }
        internal static float Move { get { return ShrineOutputSettings.Boost(Mathf.Lerp(1.20f,3.00f,T),ShrineOutputSettings.Movement); } }
        internal static float Lift { get { return ShrineOutputSettings.Boost(Mathf.Lerp(10f,200f,T),ShrineOutputSettings.Strength); } }
        internal static float Strike { get { return ShrineOutputSettings.Boost(2.5f*Effective,ShrineOutputSettings.Punch); } }
        // Retain speed-driven punch knockback; scale 1F -> 20F from x1 to x5.
        internal static float PunchKnockback { get { return ShrineOutputSettings.Boost(Mathf.Lerp(1f,5f,T),ShrineOutputSettings.Knockback); } }
        internal static float Spell { get { return ShrineRuntime.IsActive ? 1f+.2f*Effective : 1f; } }
        /// <summary>The Fallen's amplification of the game's own spells: only with "Amplified Spell Output" on.</summary>
        internal static float NativeSpell { get { return ShrineOutputSettings.AmplifiedSpellOutput ? Spell : 1f; } }
        /// <summary>CT Output: share of finger-scaled Shrine technique damage.</summary>
        internal static float CtOutput { get { return ShrineOutputSettings.P(ShrineOutputSettings.CtOutput); } }
        internal static float Kick { get { return ShrineOutputSettings.Boost(0.5f*Effective,ShrineOutputSettings.Kick); } } // 1F 0.5x, 20F 10x // 1F 2.5x, 10F 25x, 20F 50x
        // Desired peak jump HEIGHT ratio. Vertical takeoff speed scales as
        // its square root: ballistic jump height is proportional to v^2.
        internal static float Jump { get { return ShrineOutputSettings.Boost(5f,ShrineOutputSettings.Jump); } } // Ground jump height
        // Hyperfocus ground jump: 10x height at full CE Reinforcement, scaled with it like every other boost.
        internal static float HyperfocusJump { get { return ShrineOutputSettings.Boost(10f,ShrineOutputSettings.Jump); } }
        internal static float AirHopHeightScale { get { return ShrineOutputSettings.Boost(Mathf.Lerp(2f,5f,T),ShrineOutputSettings.Jump); } } // 1F 2x -> 20F 5x of original v0.8.85 height
        internal static float HyperfocusAirHopBonus { get { return 2f; } } // Hyperfocus doubles base Incarnation air-hop height
        internal static float HyperfocusAirAcceleration { get { return 1.5f; } } // relative to Incarnation
        internal static float HyperfocusThrowImpulse { get { return 2f; } } // relative to Incarnation
        internal static float HyperfocusPunchDamage { get { return 3f; } } // only native closed-fist extra HP damage
        internal static float HyperfocusWorldTimeScale { get { return Mathf.Lerp(1f,Mathf.Lerp(.15f,.03f,T),Mathf.Clamp01(ShrineOutputSettings.CeReinforcement/100f)*(ShrineOutputSettings.AmplifiedReaction?1f:0f)); } } // linear 1F->20F
        internal static float HyperfocusPunchExponent { get { return .65f; } }
        internal static float HyperfocusPunchFactor
        {
            get { return Mathf.Pow(1f/Mathf.Max(.01f,Time.timeScale),HyperfocusPunchExponent); }
        }
        internal static float JumpVelocity { get { return Mathf.Sqrt(Jump); } }
        internal static float RegenDelay { get { return Mathf.Lerp(5f,.5f,T)/ShrineOutputSettings.P(ShrineOutputSettings.RctOutput); } }
        internal static float HealthPerSecond { get { return Mathf.Lerp(.05f,.20f,T)*ShrineOutputSettings.P(ShrineOutputSettings.RctOutput)*(ShrineRestoration.Penalised?.125f:1f); } } // burnout: 8x slower healing
        internal static float WoundFadeSeconds { get { return Mathf.Lerp(7.5f,1.5f,T)/ShrineOutputSettings.P(ShrineOutputSettings.RctOutput); } }
        internal const float AirHopCooldown=.3f;
    }
}

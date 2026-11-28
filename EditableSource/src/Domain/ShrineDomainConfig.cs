using UnityEngine;

namespace ShrineNomad
{
    /// <summary>All Malevolent Shrine tuning in one place. Finger scaling is linear
    /// between 1 finger and 20 fingers (T=0..1), matching the rest of SHRINE.</summary>
    internal static class ShrineDomainConfig
    {
        // Timeline (seconds from activation)
        internal const float Duration=20f;
        internal const float ShrineRiseSeconds=3.6f;
        internal const float SlashRampSeconds=2.5f;
        internal const float DebrisStartAt=5f;      // debris begins rising
        internal const float PalmHeatSeconds=1.8f;  // both Furnaces held: palms glow, then catch fire
        internal const float HeatSeconds=5f;        // sustained T-pose time to ignite everything
        /// <summary>Blast sequence length = length of Sounds/nuke-bomb.wav (fallback 5.956s).
        /// The VFX were authored for BlastLegacySeconds and are time-compressed to fit.</summary>
        internal const string BlastSound="nuke-bomb.wav";
        internal const float BlastLegacySeconds=10f;
        internal static float ExplosionSeconds { get { return ShrineSoundBank.Length(BlastSound,ShrineFurnaceSpell.ModRoot,5.956f); } }
        internal const float EndFadeSeconds=3.0f;  // the opening, reversed   // natural expiry fade
        internal const float Cooldown=45f;

        // Space
        internal static bool Closed;
        internal static float SelectedRadius=45f;
        internal static float Radius { get { return Closed?30f:SelectedRadius; } }
        /// <summary>Blast reach = the barrier (the Furnace Trade Off enables the Domain Furnace; it does not strengthen it).</summary>
        internal static float BlastRadius { get { return Radius; } }            // damage / vaporise radius
        /// <summary>The shrine scales with the barrier range (1.3 at 45m, linear); the closed shrine is 1.5
        /// (twice its former size). Source model is ~12.6m wide.</summary>
        /// <summary>Shrine size follows the barrier range: 1.35 at 30m, 4.05 (3x) at 200m, linear between.
        /// Closed shrine 1.5. The model is normalised to ~12.6m wide at scale 1.</summary>
        internal static float ModelScale { get { return Closed?.675f:Mathf.Lerp(.675f,1.35f,Mathf.InverseLerp(30f,200f,Radius)); } }
        /// <summary>The shrine stands behind the caster, its front edge 5m away whatever its size.</summary>
        internal static float ShrineForwardOffset { get { return 10.6f*ModelScale+1.5f; } }   // a little closer than R10

        // Counts (kept modest for Quest)
        internal const int DebrisCount=176, EmberCount=320;

        // Damage
        internal const float TickInterval=.1f;
        internal const float WoundsPerSecondPerCreature=9.5f; // "nearly ten"
        internal const int MaxWoundsPerTick=12;

        internal static float T{get{return (Mathf.Clamp(ShrineIncarnationProgress.Fingers,1,20)-1f)/19f;}}
        /// <summary>Fraction of MAX health per second: open 3%, closed 4%.</summary>
        internal static float PercentPerSecond{get{return (Closed?.04f:.03f)*(Closed?1f:30f/Mathf.Max(30f,Radius))*ShrineIncarnationProgress.CtOutput;}}
        /// <summary>Flat HP per second: open 50, closed 75.</summary>
        internal static float FlatPerSecond{get{return (Closed?75f:50f)*(Closed?1f:30f/Mathf.Max(30f,Radius))*ShrineIncarnationProgress.CtOutput;}}

        // Gesture thresholds
        internal const float SpellTrigger=.55f;     // Dismantle trigger (same as TriggerGate)
        internal const float FurnaceTrigger=.62f;   // Furnace trigger
        internal const float TogetherDistance=.22f; // keep both palms together for the seal
        internal const float DomainSealHold=.50f;   // sustained close-hand sign (no spread-first requirement)
        internal const float TPoseSpan=1.05f;       // palm-to-palm distance for near T-pose
        internal const float ArrowTogether=.30f;    // hands pulled together to form the arrow
        internal const float ArrowDrawn=.30f;       // pulled back at least this far = drawn (release then ignites)
    }
}

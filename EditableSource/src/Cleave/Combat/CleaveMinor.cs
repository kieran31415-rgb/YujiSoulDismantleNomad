using System;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Applies one genuine native sword hit at the surface selected by CleaveSpell.
    /// CleaveWeakCadence owns timing; this class has no independent rate limiter.
    /// </summary>
    public sealed class CleaveMinor
    {
        public float damagePerHit = 3f;
        public float staggerSeconds = 0.36f;
        public float nativeWoundLengthMultiplier = 2.5f;
        public float nativeBleedingSeconds = 1.5f;

    }
}

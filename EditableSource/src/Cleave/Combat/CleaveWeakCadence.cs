using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// The nine candidate attack onsets extracted from the supplied Mahoraga
    /// audio (2.405-3.450 original video). Schedules at the sound's rhythm,
    /// not a 10Hz timer. One eligible native hit per reached sample onset.
    /// </summary>
    public sealed class CleaveWeakCadence
    {
        public const float LoopSeconds = 1.045f;
        public static readonly float[] Onsets = new float[]
        {
            0.000f, 0.135f, 0.215f, 0.342f, 0.424f,
            0.554f, 0.681f, 0.801f, 0.925f
        };
        private float startedAt;
        private long lastConsumed;
        public bool Active { get; private set; }

        public void Begin(float now)
        {
            startedAt = now;
            lastConsumed = -1;
            Active = true;
        }


        public void Stop()
        {
            Active = false;
            lastConsumed = -1;
        }
    }
}

using UnityEngine;

namespace ShrineNomad
{
    /// <summary>Slash-axis estimate from controller displacement, never wrist rotation.
    /// Rejects long tracking gaps and requires real travel to defeat jitter.</summary>
    public sealed class ShrineMotion
    {
        private Vector3 previous;
        private Vector3 start;
        private bool hasPrevious;
        private float totalTravel;
        private Vector3 smoothedVelocity;
        private float instantaneousSpeed;

        public float Travel { get { return totalTravel; } }
        public Vector3 Velocity { get { return smoothedVelocity; } }
        public float InstantaneousSpeed { get { return instantaneousSpeed; } }
        public void Reset()
        {
            hasPrevious = false;
            start = Vector3.zero;
            totalTravel = 0f;
            smoothedVelocity = Vector3.zero;
            instantaneousSpeed = 0f;
        }
        public void Step(Vector3 palm, float deltaTime)
        {
            if (!hasPrevious || deltaTime < 0.001f || deltaTime > 0.12f)
            {
                previous = palm;
                start = palm;
                hasPrevious = true;
                smoothedVelocity = Vector3.zero;
                instantaneousSpeed = 0f;
                totalTravel = 0f;
                return;
            }
            Vector3 displacement = palm - previous;
            previous = palm;
            // Reject suspicious controller teleport frames.
            if (displacement.magnitude > 0.35f)
            {
                Reset();
                previous = palm;
                start = palm;
                hasPrevious = true;
                return;
            }
            totalTravel += displacement.magnitude;
            instantaneousSpeed = displacement.magnitude / deltaTime;
            smoothedVelocity = Vector3.Lerp(smoothedVelocity,
                displacement / deltaTime, Mathf.Clamp01(deltaTime * 18f));
        }

    }
}

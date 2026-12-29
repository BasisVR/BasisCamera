using UnityEngine;

namespace Basis.Cinematics
{
    /// <summary>
    /// The filmed subject from frame to frame: its velocity, and whether it moved or jumped. A jump is a teleport somebody
    /// announced, or a step longer than the snap distance that the speed of the last moments does not explain; the camera cuts to
    /// it. Anything else is followed.
    /// </summary>
    public sealed class BasisCameraSubjectMotion
    {
        public const float VelocitySmoothing = 6f;
        private const float PaceRelease = 6f;
        // Metres at default scale. A script may carry the player along by placing them every frame; steps that short are eased.
        private const float ShortestTeleport = 0.5f;
        // What moved the player may only reach the body the subject is read from with the next frame.
        private const int TeleportFrames = 2;

        private Vector3 last;
        private bool hasLast;
        private float pace;
        private int cuts;

        /// <summary>Smoothed: a raw frame delta makes look-ahead jitter.</summary>
        public Vector3 Velocity { get; private set; }

        /// <summary>The subject was put somewhere else.</summary>
        public void MarkTeleport() => cuts = TeleportFrames;

        /// <summary>The next position has nothing to be compared with.</summary>
        public void Forget()
        {
            hasLast = false;
            cuts = 0;
        }

        /// <summary>Somebody else is filmed.</summary>
        public void Reset()
        {
            Forget();
            Velocity = Vector3.zero;
            pace = 0f;
        }

        /// <summary>Takes this frame's position; true when the camera should cut to it.</summary>
        public bool Follow(Vector3 anchor, float snapDistance, float scale, float deltaTime)
        {
            Vector3 step = anchor - last;
            bool had = hasLast;
            last = anchor;
            hasLast = true;
            if (!had)
            {
                cuts = 0;
                return false;
            }
            float length = step.magnitude;
            float explained = pace * deltaTime;
            bool marked = cuts > 0 && length > ShortestTeleport * scale + explained;
            bool cut = marked || length > snapDistance + explained;
            if (cuts > 0)
            {
                cuts--;
            }
            if (deltaTime > 1e-5f)
            {
                if (!marked)
                {
                    pace = Mathf.Max(length / deltaTime, pace * Mathf.Exp(-PaceRelease * deltaTime));
                }
                Velocity += (step / deltaTime - Velocity) * (1f - Mathf.Exp(-VelocitySmoothing * deltaTime));
            }
            if (cut)
            {
                // The jump reads as hundreds of metres a second; left in the filter it throws Look Ahead for a second.
                Velocity = Vector3.zero;
            }
            return cut;
        }
    }
}

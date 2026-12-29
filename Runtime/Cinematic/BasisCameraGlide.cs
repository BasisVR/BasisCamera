using UnityEngine;

namespace Basis.Cinematics
{
    /// <summary>How the camera gets to where it should be. Saved by value: 0 is what every file from before there was a choice did.</summary>
    public enum BasisCameraMoveStyle
    {
        /// <summary>Off at nearly full speed, then ever slower.</summary>
        Simple = 0,
        /// <summary>Eases in and out.</summary>
        Smooth = 1,
        /// <summary>Stands still until the target has left the free area, then makes one eased move to it.</summary>
        Steady = 2,
        /// <summary>Eases in and may swing past.</summary>
        Weighted = 3,
    }

    /// <summary>
    /// A spring between the camera and its target, solved exactly for a target that moves evenly over the frame. So it is the same at any
    /// frame rate and a long frame cannot make it swing.
    /// </summary>
    public static class BasisCameraGlide
    {
        /// <summary>Radians after which 1% is left at a damping of 1: (1 + x) * e^-x = 0.01. Makes a time mean what it does in <see cref="BasisCameraDamping"/>.</summary>
        private const float Settled = 6.638352f;
        private const float LoosestDamping = 0.32f;

        /// <summary>1 goes past nothing, less swings past the mark.</summary>
        public static float Damping(float bounce) => Mathf.Lerp(1f, LoosestDamping, Mathf.Clamp01(bounce));

        /// <summary>One frame of one axis.</summary>
        /// <param name="left">Where the target was minus where the camera is, before the frame.</param>
        /// <param name="velocity">How fast the camera goes, per second.</param>
        /// <param name="moved">How far the target goes in this frame.</param>
        /// <param name="rate">Radians per second.</param>
        /// <returns>What is left after the frame.</returns>
        public static float Ease(float left, ref float velocity, float moved, float rate, float damping, float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return left + moved;
            }
            if (float.IsInfinity(deltaTime) || float.IsInfinity(rate))
            {
                velocity = 0f;
                return 0f;
            }

            float speed = moved / deltaTime;
            float trail = 2f * damping * speed / rate;
            float from = left - trail, change = speed - velocity;
            float fade = Mathf.Exp(-damping * rate * deltaTime);
            float swing = rate * Mathf.Sqrt(Mathf.Max(0f, 1f - damping * damping));
            float to, toChange;
            if (swing < rate * 0.02f)
            {
                float push = change + rate * from;
                to = (from + push * deltaTime) * fade;
                toChange = (change - rate * push * deltaTime) * fade;
            }
            else
            {
                float pull = damping * rate;
                float side = (change + pull * from) / swing;
                float cos = Mathf.Cos(swing * deltaTime), sin = Mathf.Sin(swing * deltaTime);
                to = fade * (from * cos + side * sin);
                toChange = fade * ((swing * side - pull * from) * cos - (pull * side + swing * from) * sin);
            }
            velocity = speed - toChange;
            return to + trail;
        }

        /// <summary>The same for each axis with a time of its own, in seconds until it is there. 0 is at once.</summary>
        public static Vector3 Ease(Vector3 left, ref Vector3 velocity, Vector3 moved, Vector3 time, float damping, float deltaTime)
            => new Vector3(
                Ease(left.x, ref velocity.x, moved.x, Rate(time.x), damping, deltaTime),
                Ease(left.y, ref velocity.y, moved.y, Rate(time.y), damping, deltaTime),
                Ease(left.z, ref velocity.z, moved.z, Rate(time.z), damping, deltaTime));

        /// <summary>
        /// What <see cref="BasisCameraLag.Step"/> does, with a spring: the subject's own movement leaves the camera behind by no more than
        /// the limit, and everything else is eased.
        /// </summary>
        public static Vector3 Step(ref Vector3 lag, ref Vector3 lagVelocity, ref Vector3 velocity, Vector3 behind, Vector3 moved, Vector3 time,
            float limit, float damping, float deltaTime)
        {
            Vector3 rest = Ease(behind - BasisCameraLag.Shorten(lag, limit), ref velocity, Vector3.zero, time, damping, deltaTime);
            lag = Ease(lag, ref lagVelocity, moved, time, damping, deltaTime);
            float kept = BasisCameraLag.Kept(lag, limit);
            lag *= kept;
            lagVelocity *= kept;
            return rest + BasisCameraLag.Shorten(lag, limit);
        }

        internal static float Rate(float time) => time < 1e-5f ? float.PositiveInfinity : Settled / time;
    }
}

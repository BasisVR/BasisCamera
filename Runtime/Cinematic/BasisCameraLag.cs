using UnityEngine;

namespace Basis.Cinematics
{
    /// <summary>
    /// How far a moving subject may leave the camera behind. A damped camera trails by its damp time times the subject's speed,
    /// without end. Up to running speed that is kept as it is; past it the camera catches up faster the further it is behind and
    /// never trails by more than the limit. The way a frame moved is taken as covered evenly over that frame, so the trail is the
    /// same at any frame rate.
    /// </summary>
    public static class BasisCameraLag
    {
        /// <summary>Metres a second at default scale up to which nothing is shortened (running is 4).</summary>
        public const float RunningSpeed = 5f;

        /// <summary>The limit as a share of the distance the camera keeps from the subject, and of the picture's height for an aim.</summary>
        public const float LimitShare = 0.5f;

        private const float FreeShare = 0.8f;
        private const float SteepShare = 0.0625f;
        private const float Rate = 4.605170186f;

        /// <summary>The limit in metres, never below what the damp time trails by at running speed nor past the snap distance.</summary>
        public static float Limit(float distance, float scale, float dampTime, float snapDistance)
            => Mathf.Min(Mathf.Max(RunningSpeed * scale * dampTime / (Rate * FreeShare), distance * LimitShare), snapDistance);

        /// <summary>A trail as it is shown: unchanged up to 0.8 of the limit, then bent until it stays at the limit from 1.2 on.</summary>
        public static Vector3 Shorten(Vector3 lag, float limit)
        {
            float length = lag.magnitude;
            float free = limit * FreeShare;
            if (length <= free)
            {
                return lag;
            }
            float bend = limit - free;
            float over = Mathf.Min((length - free) / bend, 2f);
            return lag * ((free + bend * over * (1f - over * 0.25f)) / length);
        }

        /// <summary>
        /// One frame of catching up. <paramref name="behind"/> is where the camera should have been minus where it is, before the
        /// subject's <paramref name="moved"/> of this frame; <paramref name="lag"/> is the part of it the subject's speed made.
        /// Returns what is left.
        /// </summary>
        public static Vector3 Step(ref Vector3 lag, Vector3 behind, Vector3 moved, Vector3 dampTime, float limit, float deltaTime)
        {
            Vector3 rest = behind - Shorten(lag, limit);
            lag.x = Axis(lag.x, moved.x, dampTime.x, deltaTime, ref rest.x);
            lag.y = Axis(lag.y, moved.y, dampTime.y, deltaTime, ref rest.y);
            lag.z = Axis(lag.z, moved.z, dampTime.z, deltaTime, ref rest.z);
            lag *= Kept(lag, limit);
            return rest + Shorten(lag, limit);
        }

        /// <summary>The share of a trail that is worth remembering. More would only take longer to catch up from.</summary>
        internal static float Kept(Vector3 lag, float limit)
        {
            float most = limit * (2f - FreeShare);
            float length = lag.magnitude;
            return length > most ? most / length : 1f;
        }

        /// <summary>
        /// What to add to the camera's place so that no more than <paramref name="share"/> of a trail changes how far it stands
        /// from the subject. Only the level part along <paramref name="offset"/>, from the subject to the camera's place;
        /// sideways and up it trails as it did.
        /// </summary>
        public static Vector3 HoldDistance(Vector3 trail, Vector3 offset, float share)
        {
            float whole = offset.sqrMagnitude;
            if (share >= 1f || whole < 1e-8f)
            {
                return Vector3.zero;
            }
            offset.y = 0f;
            // From overhead a level trail hardly changes the distance, and there is no direction to hold it along.
            return offset * (Vector3.Dot(trail, offset) * (1f - Mathf.Max(0f, share)) / Mathf.Max(offset.sqrMagnitude, whole * SteepShare));
        }

        private static float Axis(float lag, float moved, float dampTime, float deltaTime, ref float rest)
        {
            rest *= 1f - BasisCameraDamping.Fraction(dampTime, deltaTime);
            return Behind(lag, moved, dampTime, deltaTime);
        }

        /// <summary>One frame of trailing after something that <paramref name="moved"/> evenly over it.</summary>
        internal static float Behind(float lag, float moved, float dampTime, float deltaTime)
        {
            float closed = BasisCameraDamping.Fraction(dampTime, deltaTime);
            float steps = Rate * deltaTime;
            return lag * (1f - closed) + moved * (steps > 0f ? closed * dampTime / steps : 1f);
        }
    }
}

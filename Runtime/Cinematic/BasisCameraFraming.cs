using System.Collections.Generic;
using UnityEngine;

namespace Basis.Cinematics
{
    /// <summary>
    /// The field of view across a picture held on its side, and how far to pull in when geometry blocks the shot.
    /// </summary>
    public static class BasisCameraFraming
    {
        /// <summary>The field of view across the other side of a picture that is <paramref name="aspect"/> times as long there.</summary>
        public static float FovAcross(float fov, float aspect) => 2f * Mathf.Atan(Mathf.Tan(Mathf.Clamp(fov, 1f, 179f) * 0.5f * Mathf.Deg2Rad) * aspect) * Mathf.Rad2Deg;

        /// <summary>
        /// Pulls the camera along the ray back to the subject so it sits just in front of whatever
        /// blocked the shot. <paramref name="hitDistanceFromTarget"/> is measured from the subject
        /// outward, which is the direction the occlusion cast runs.
        /// </summary>
        public static Vector3 PullIn(Vector3 target, Vector3 desiredCameraPos,
            float hitDistanceFromTarget, float padding, float minDistance)
        {
            Vector3 offset = desiredCameraPos - target;
            float desiredDistance = offset.magnitude;
            if (desiredDistance <= 1e-4f)
            {
                return desiredCameraPos;
            }

            float allowed = Mathf.Clamp(hitDistanceFromTarget - padding, minDistance, desiredDistance);
            return target + offset / desiredDistance * allowed;
        }

        /// <summary>
        /// Keeps a position inside an axis-aligned box. Returns the original when the bounds are
        /// empty, so an unconfigured confiner never moves the shot.
        /// </summary>
        public static Vector3 Confine(Vector3 position, Bounds bounds)
        {
            if (bounds.size.sqrMagnitude <= 0f)
            {
                return position;
            }
            return bounds.ClosestPoint(position);
        }
    }
}

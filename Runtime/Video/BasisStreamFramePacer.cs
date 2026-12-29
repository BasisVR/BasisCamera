using UnityEngine;
namespace Basis
{
    public struct BasisStreamFramePacer
    {
        /// <summary>How early a frame may go out, in intervals, and how much of what is left over is dropped to settle on the source's beat.</summary>
        public const float EarlySlack = 0.1f, Settle = 0.02f, MaxBankedIntervals = 2f;
        private float elapsed;
        public void Reset() => elapsed = 0f;
        public bool AllowThisFrame(float deltaTime, float frameRate, bool frameIsFresh, bool sinkIsReady)
        {
            float interval = frameRate > 0f ? 1f / frameRate : 0f;
            elapsed += deltaTime;
            if (interval > 0f && elapsed > interval * MaxBankedIntervals) elapsed = interval * MaxBankedIntervals;

            if (!frameIsFresh || !sinkIsReady) return false;
            if (interval <= 0f)
            {
                elapsed = 0f;
                return true;
            }

            // The frame nearest to when one is due. What it is early or late by counts for the next, or the rate would not be kept.
            float slack = Mathf.Max(deltaTime * 0.5f, interval * EarlySlack);
            if (elapsed < interval - slack) return false;

            elapsed -= interval;
            if (Mathf.Abs(elapsed) <= slack) elapsed -= elapsed * Settle;
            return true;
        }
    }
}

using System;

namespace Basis
{
    /// <summary>
    /// Puts pictures that come when the game has them on the even beat of a video. A picture may be up to <see cref="Slack"/> of a beat early or
    /// late, so that an uneven game neither repeats nor loses one that has a place. The beat never moves away from the sound.
    /// </summary>
    public struct BasisSteadyPictures
    {
        public const double Slack = 0.75;

        private double first;
        private long next;

        /// <summary>How many beats before this picture have none and show the last one again; -1 when the picture has no place.</summary>
        public int Place(double timestamp, int frameRate, out long beat)
        {
            if (next == 0)
            {
                first = timestamp;
                beat = 0;
                next = 1;
                return 0;
            }
            beat = next;
            double early = next - (timestamp - first) * frameRate;
            if (early > Slack)
            {
                return -1;
            }
            int missing = early < -Slack ? (int)Math.Round(-early) : 0;
            beat = next + missing;
            next = beat + 1;
            return missing;
        }

        public double TimeOf(long beat, int frameRate) => first + beat / (double)frameRate;
    }
}

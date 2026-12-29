using System;

namespace Basis
{
    /// <summary>Brings 16 bit stereo to the rate a sound encoder takes, with a windowed sinc. Keeps its place between calls.</summary>
    public sealed class BasisSoundResampler
    {
        private const int Taps = 32, Phases = 256, Channels = BasisRecordingAudioBuffer.Channels;

        private readonly double step;
        private readonly float[] filter = new float[(Phases + 1) * Taps];
        private short[] input = new short[4096];
        private int inputFrames = Taps / 2;
        private double place = Taps / 2;

        public BasisSoundResampler(int from, int to)
        {
            step = from / (double)to;
            double cut = Math.Min(1.0, to / (double)from) * 0.95;
            for (int Phase = 0; Phase <= Phases; Phase++)
            {
                double sum = 0;
                for (int Tap = 0; Tap < Taps; Tap++)
                {
                    double x = Tap - (Taps / 2 - 1) - Phase / (double)Phases;
                    double window = 0.42 + 0.5 * Math.Cos(2 * Math.PI * x / Taps) + 0.08 * Math.Cos(4 * Math.PI * x / Taps);
                    double value = Math.Abs(x) < 1e-9 ? cut : Math.Sin(Math.PI * x * cut) / (Math.PI * x);
                    filter[Phase * Taps + Tap] = (float)(value * window);
                    sum += value * window;
                }
                for (int Tap = 0; Tap < Taps; Tap++)
                {
                    filter[Phase * Taps + Tap] = (float)(filter[Phase * Taps + Tap] / sum);
                }
            }
        }

        /// <summary>Adds sound and writes what can be made of it. Returns the stereo samples written; <paramref name="output"/> grows when it must.</summary>
        public int Convert(ReadOnlySpan<short> samples, ref short[] output)
        {
            int frames = samples.Length / Channels;
            if (input.Length < (inputFrames + frames) * Channels) Array.Resize(ref input, Math.Max((inputFrames + frames) * Channels, input.Length * 2));
            samples.Slice(0, frames * Channels).CopyTo(input.AsSpan(inputFrames * Channels));
            inputFrames += frames;
            int most = (int)(frames / step) + 4, written = 0;
            if (output == null || output.Length < most * Channels) output = new short[most * Channels];
            while ((int)place + Taps / 2 < inputFrames && written < most)
            {
                int whole = (int)place;
                int phase = (int)((place - whole) * Phases + 0.5) * Taps;
                float left = 0f, right = 0f;
                int at = (whole - (Taps / 2 - 1)) * Channels;
                for (int Tap = 0; Tap < Taps; Tap++, at += Channels)
                {
                    left += input[at] * filter[phase + Tap];
                    right += input[at + 1] * filter[phase + Tap];
                }
                output[written * Channels] = Clamp(left);
                output[written * Channels + 1] = Clamp(right);
                written++;
                place += step;
            }
            int done = (int)place - Taps / 2;
            if (done > 0)
            {
                Array.Copy(input, done * Channels, input, 0, (inputFrames - done) * Channels);
                inputFrames -= done;
                place -= done;
            }
            return written;
        }

        private static short Clamp(float value) => (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, (int)Math.Round(value)));
    }
}

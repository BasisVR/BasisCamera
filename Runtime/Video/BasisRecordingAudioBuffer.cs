using System;

namespace Basis
{
    /// <summary>
    /// The hand-off between the audio thread and the encode worker: the listener tap writes the
    /// mixed output in whatever channel layout the device runs, this converts it to interleaved
    /// stereo 16-bit and holds it until the worker drains it into the file. The lock is held only
    /// to move indices and samples, never for allocation or IO, which the audio thread demands.
    /// Sound that is missing, because the ring was full or the capture lost it, becomes silence at
    /// its own place, so the recording keeps its length. Pure C#, testable without an audio device.
    /// </summary>
    public sealed class BasisRecordingAudioBuffer
    {
        /// <summary>The recording is always stereo: wider layouts keep their front pair, mono is doubled.</summary>
        public const int Channels = 2;
        public const int BytesPerSampleFrame = Channels * 2;

        /// <summary>Behind the clock by this much sound is missing, not late: a block of the mixer is a fifth of it.</summary>
        public const double MissingSeconds = 0.1;

        /// <summary>The sound card's clock runs a little differently than the pictures'. One sample frame in this many may be added or left out for it.</summary>
        private const int FramesPerRepair = 480;
        private const double SettleSeconds = 3.0, SmoothingSeconds = 10.0, AllowedSeconds = 0.005;

        private struct Gap
        {
            public long At, Frames;
        }

        private readonly object gate = new();
        private readonly short[] ring;
        /// <summary>Fixed, since the audio thread writes here.</summary>
        private readonly Gap[] gaps = new Gap[32];
        private int firstGap, gapCount;
        private int readAt, count, sinceRepair;
        private long written, read, silent, owed;

        private double startedAt = double.NaN, lastMark, smoothed, usual;
        private int repair;

        public int SampleRate { get; }

        /// <summary>Sample frames put in or left out so far to stay with the pictures' clock.</summary>
        public long Repaired { get; private set; }

        public BasisRecordingAudioBuffer(int sampleRate, float capacitySeconds = 4f)
        {
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            SampleRate = sampleRate;
            ring = new short[Math.Max(1, (int)(sampleRate * capacitySeconds)) * Channels];
        }

        /// <summary>Audio thread. Interleaved floats in the device layout, stored as stereo 16-bit: the first two channels, mono doubled.</summary>
        public void Write(ReadOnlySpan<float> interleaved, int sourceChannels)
        {
            if (sourceChannels <= 0) return;
            int sampleFrames = interleaved.Length / sourceChannels;
            if (sampleFrames <= 0) return;
            lock (gate)
            {
                for (int frame = 0; frame < sampleFrames; frame++)
                {
                    if (count + Channels > ring.Length)
                    {
                        AddSilence(sampleFrames - frame);
                        return;
                    }
                    int source = frame * sourceChannels;
                    float left = interleaved[source];
                    float right = sourceChannels >= 2 ? interleaved[source + 1] : left;
                    int writeAt = (readAt + count) % ring.Length;
                    ring[writeAt] = ToPcm16(left);
                    ring[writeAt + 1 == ring.Length ? 0 : writeAt + 1] = ToPcm16(right);
                    count += Channels;
                    written++;
                }
            }
        }

        /// <summary>
        /// Says what time it is on the pictures' clock once everything captured until now is written. The first call says when the sound began.
        /// Sound that is missing by then becomes silence, and a sound card that is a little fast or slow is followed.
        /// </summary>
        public void Mark(double now)
        {
            lock (gate)
            {
                if (double.IsNaN(startedAt))
                {
                    startedAt = lastMark = now;
                    return;
                }
                double passed = now - lastMark;
                if (passed <= 0)
                {
                    return;
                }
                lastMark = now;
                double early = (written + silent + Repaired + repair) / (double)SampleRate - (now - startedAt);
                if (early - usual < -MissingSeconds)
                {
                    AddSilence((long)Math.Round((usual - early) * SampleRate));
                    return;
                }
                double age = now - startedAt;
                smoothed += (early - smoothed) * Math.Min(1.0, passed / Math.Min(SmoothingSeconds, Math.Max(passed, age)));
                if (age < SettleSeconds)
                {
                    usual = smoothed;
                }
                else if (repair == 0 && Math.Abs(smoothed - usual) > AllowedSeconds)
                {
                    repair = (int)Math.Round((usual - smoothed) * SampleRate);
                    smoothed = usual;
                }
            }
        }

        private void AddSilence(long frames)
        {
            if (frames <= 0)
            {
                return;
            }
            silent += frames;
            int last = (firstGap + gapCount - 1 + gaps.Length) % gaps.Length;
            if (gapCount > 0 && (gaps[last].At == written || gapCount == gaps.Length))
            {
                gaps[last].Frames += frames;
                return;
            }
            gaps[(firstGap + gapCount++) % gaps.Length] = new Gap { At = written, Frames = frames };
        }

        /// <summary>Worker thread. Little-endian stereo 16-bit bytes into <paramref name="destination"/>; the count written (0: nothing buffered).</summary>
        public int Read(byte[] destination)
        {
            if (destination == null) return 0;
            int room = destination.Length / BytesPerSampleFrame, done = 0;
            lock (gate)
            {
                while (done < room)
                {
                    if (owed == 0 && gapCount > 0 && gaps[firstGap].At == read)
                    {
                        owed = gaps[firstGap].Frames;
                        firstGap = (firstGap + 1) % gaps.Length;
                        gapCount--;
                    }
                    if (owed > 0)
                    {
                        int silent = (int)Math.Min(owed, room - done);
                        Array.Clear(destination, done * BytesPerSampleFrame, silent * BytesPerSampleFrame);
                        owed -= silent;
                        done += silent;
                        continue;
                    }
                    if (count == 0)
                    {
                        break;
                    }
                    if (repair != 0 && ++sinceRepair > FramesPerRepair && count > Channels && (gapCount == 0 || gaps[firstGap].At > read + 1))
                    {
                        sinceRepair = 0;
                        int next = (readAt + Channels) % ring.Length;
                        short left = Between(ring[readAt], ring[next]), right = Between(ring[readAt + 1], ring[next + 1]);
                        if (repair > 0)
                        {
                            Put(destination, done++, left, right);
                            repair--;
                            Repaired++;
                            continue;
                        }
                        TakeOne();
                        ring[readAt] = left;
                        ring[readAt + 1] = right;
                        repair++;
                        Repaired--;
                    }
                    Put(destination, done++, ring[readAt], ring[readAt + 1]);
                    TakeOne();
                }
                return done * BytesPerSampleFrame;
            }
        }

        private void TakeOne()
        {
            readAt = (readAt + Channels) % ring.Length;
            count -= Channels;
            read++;
        }

        private static short Between(short one, short other) => (short)((one + other) / 2);

        private static void Put(byte[] destination, int frame, short left, short right)
        {
            int at = frame * BytesPerSampleFrame;
            destination[at] = (byte)left;
            destination[at + 1] = (byte)(left >> 8);
            destination[at + 2] = (byte)right;
            destination[at + 3] = (byte)(right >> 8);
        }

        /// <summary>Forgets everything buffered, any silence owed and the clock.</summary>
        public void Clear()
        {
            lock (gate)
            {
                readAt = count = sinceRepair = repair = 0;
                written = read = silent = owed = 0;
                firstGap = gapCount = 0;
                Repaired = 0;
                startedAt = double.NaN;
                smoothed = usual = 0;
            }
        }

        private static short ToPcm16(float sample)
        {
            if (sample > 1f) sample = 1f;
            else if (sample < -1f) sample = -1f;
            return (short)(sample * short.MaxValue);
        }
    }
}

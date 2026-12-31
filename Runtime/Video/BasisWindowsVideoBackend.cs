#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Basis
{
    /// <summary>Pictures from the system's encoders for both files: H.264 in an MP4 written by Windows with AAC, or any codec in our own Matroska with Opus.</summary>
    internal sealed class BasisWindowsVideoBackend : IBasisVideoBackend
    {
        private readonly bool mp4, allowHardware;

        internal BasisWindowsVideoBackend(bool mp4, bool allowHardware = true)
        {
            this.mp4 = mp4;
            this.allowHardware = allowHardware;
        }

        public void Prepare()
        {
            if (!BasisWindowsMedia.TryLoad(out string missing)) throw new BasisMediaException(missing);
        }

        public IBasisPictureEncoder OpenEncoder(int width, int height, int frameRate, in BasisVideoEncoding encoding, ref int choice, out string reason) =>
            BasisWindowsVideoEncoder.Open(Order(encoding.Codec, mp4), width, height, frameRate, encoding, allowHardware, ref choice, out reason);

        /// <summary>What is asked for and what comes after it, best first. H.264 is always the last, since every computer has it.</summary>
        internal static BasisVideoCodec[] Order(BasisVideoCodec wanted, bool mp4)
        {
            if (mp4 || wanted == BasisVideoCodec.H264)
            {
                return new[] { BasisVideoCodec.H264 };
            }
            return wanted == BasisVideoCodec.Hevc ? new[] { BasisVideoCodec.Hevc, BasisVideoCodec.H264 } : new[] { BasisVideoCodec.Av1, BasisVideoCodec.Hevc, BasisVideoCodec.H264 };
        }

        public IBasisVideoContainer OpenContainer(string path, BasisVideoCodec codec, byte[] firstPicture, int width, int height, int frameRate, int bitRate, int audioSampleRate, int audioChannels) =>
            mp4 ? new Mp4Container(path, firstPicture, width, height, frameRate, bitRate, audioSampleRate, audioChannels) : new BasisMkvContainer(path, codec, firstPicture, width, height, frameRate, audioSampleRate, audioChannels);

        /// <summary>The writer wants the parameter sets with the type and every picture after the one before it.</summary>
        private sealed class Mp4Container : IBasisVideoContainer
        {
            private readonly BasisMp4FileWriter writer;
            private readonly BasisSoundResampler resampler;
            private readonly int blockBytes;
            private short[] converted;
            private long samples;

            public bool PlaysUnfinished => false;
            public long FullAtBytes => 3_800_000_000;

            internal Mp4Container(string path, byte[] firstPicture, int width, int height, int frameRate, int bitRate, int audioSampleRate, int audioChannels)
            {
                byte[] parameters = ParameterSets(firstPicture) ?? throw new BasisMediaException("the first picture has no parameters");
                if (audioSampleRate > 0 && !BasisMp4FileWriter.TakesSampleRate(audioSampleRate))
                {
                    resampler = new BasisSoundResampler(audioSampleRate, 48000);
                    audioSampleRate = 48000;
                }
                blockBytes = audioChannels * 2;
                writer = new BasisMp4FileWriter(path, parameters, width, height, frameRate, bitRate, audioSampleRate, audioChannels);
            }

            public void WriteVideo(ReadOnlySpan<byte> data, long time, long duration, bool key) => writer.WriteVideo(data, time, duration, HasKeySlice(data));

            public void WriteAudio(byte[] pcm, int bytes)
            {
                ReadOnlySpan<byte> sound = pcm.AsSpan(0, bytes);
                if (resampler != null)
                {
                    int count = resampler.Convert(MemoryMarshal.Cast<byte, short>(sound), ref converted) * BasisRecordingAudioBuffer.Channels;
                    sound = MemoryMarshal.AsBytes(converted.AsSpan(0, count));
                }
                if (sound.Length < blockBytes) return;
                writer.WriteAudio(sound, samples);
                samples += sound.Length / blockBytes;
            }

            public void Finish() => writer.Finish();
            public void Dispose() => writer.Dispose();

            private static bool HasKeySlice(ReadOnlySpan<byte> stream)
            {
                int from = 0;
                while (BasisH264Stream.NextUnit(stream, from, out int start, out int length))
                {
                    from = start + length;
                    int kind = length > 0 ? stream[start] & 31 : 0;
                    if (kind == 5) return true;
                    if (kind == 1) return false;
                }
                return false;
            }

            private static byte[] ParameterSets(byte[] stream)
            {
                var sets = new List<byte>(128);
                int from = 0, found = 0;
                while (BasisH264Stream.NextUnit(stream, from, out int start, out int length))
                {
                    from = start + length;
                    int kind = length > 0 ? stream[start] & 31 : 0;
                    if (kind != 7 && kind != 8) continue;
                    found |= kind == 7 ? 1 : 2;
                    sets.AddRange(new byte[] { 0, 0, 0, 1 });
                    for (int Index = 0; Index < length; Index++)
                    {
                        sets.Add(stream[start + Index]);
                    }
                }
                return found == 3 ? sets.ToArray() : null;
            }
        }
    }
}
#endif

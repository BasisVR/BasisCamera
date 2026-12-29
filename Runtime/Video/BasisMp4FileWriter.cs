#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;

namespace Basis
{
    /// <summary>
    /// An MP4 written by Windows: H.264 pictures that are ready go in as they are, sound goes in as PCM and is made AAC by the system. Plays only
    /// after <see cref="Finish"/>, since the index comes last. Used by one thread.
    /// </summary>
    internal sealed unsafe class BasisMp4FileWriter : IDisposable
    {
        private void* writer;
        private readonly int video, audio = -1;
        private readonly int blockBytes, sampleRate;

        public bool HasAudio => audio >= 0;

        /// <summary>AAC of the system takes stereo at these two rates only.</summary>
        internal static bool TakesSampleRate(int rate) => rate == 44100 || rate == 48000;

        internal BasisMp4FileWriter(string path, byte[] parameterSets, int width, int height, int frameRate, int bitRate, int audioSampleRate, int audioChannels)
        {
            void* attributes = null;
            void* output = null;
            void* input = null;
            try
            {
                BasisWindowsMedia.Check(BasisWindowsMedia.CreateAttributes(&attributes, 1), "MFCreateAttributes");
                BasisWindowsMedia.Set(attributes, BasisWindowsMedia.Unthrottled, 1);
                void* made;
                fixed (char* name = path)
                {
                    BasisWindowsMedia.Check(BasisWindowsMedia.CreateFileWriter(name, null, attributes, &made), "MFCreateSinkWriterFromURL");
                }
                writer = made;

                output = BasisWindowsMedia.NewType(BasisWindowsMedia.Video, BasisWindowsMedia.H264);
                BasisWindowsMedia.Set(output, BasisWindowsMedia.Interlace, 2);
                BasisWindowsMedia.Set(output, BasisWindowsMedia.FrameSize, (uint)width, (uint)height);
                BasisWindowsMedia.Set(output, BasisWindowsMedia.FrameRate, (uint)frameRate, 1);
                BasisWindowsMedia.Set(output, BasisWindowsMedia.PixelAspect, 1, 1);
                BasisWindowsMedia.Set(output, BasisWindowsMedia.AverageBitRate, (uint)bitRate);
                BasisWindowsMedia.Set(output, BasisWindowsMedia.SequenceHeader, parameterSets);
                video = Add(output, output);
                BasisWindowsMedia.Release(ref output);

                if (audioSampleRate > 0)
                {
                    sampleRate = audioSampleRate;
                    blockBytes = audioChannels * 2;
                    output = AudioType(BasisWindowsMedia.Aac, audioSampleRate, audioChannels);
                    BasisWindowsMedia.Set(output, BasisWindowsMedia.AudioBytesPerSecond, 24000);
                    input = AudioType(BasisWindowsMedia.Pcm, audioSampleRate, audioChannels);
                    BasisWindowsMedia.Set(input, BasisWindowsMedia.AudioBlock, (uint)blockBytes);
                    BasisWindowsMedia.Set(input, BasisWindowsMedia.AudioBytesPerSecond, (uint)(audioSampleRate * blockBytes));
                    audio = Add(output, input);
                }
                BasisWindowsMedia.Check(((delegate* unmanaged[Stdcall]<void*, int>)BasisWindowsMedia.Table(writer)[5])(writer), "BeginWriting");
            }
            catch
            {
                Dispose();
                throw;
            }
            finally
            {
                BasisWindowsMedia.Release(ref attributes);
                BasisWindowsMedia.Release(ref output);
                BasisWindowsMedia.Release(ref input);
            }
        }

        internal void WriteVideo(ReadOnlySpan<byte> data, long time, long duration, bool key) => Write(video, data, time, duration, key);

        /// <summary>PCM that starts at sample <paramref name="firstSample"/> of the sound.</summary>
        internal void WriteAudio(ReadOnlySpan<byte> pcm, long firstSample) => Write(audio, pcm, firstSample * 10000000L / sampleRate, pcm.Length / blockBytes * 10000000L / sampleRate, true);

        internal void Finish() => BasisWindowsMedia.Check(((delegate* unmanaged[Stdcall]<void*, int>)BasisWindowsMedia.Table(writer)[11])(writer), "Finalize");

        public void Dispose() => BasisWindowsMedia.Release(ref writer);

        private static void* AudioType(Guid format, int rate, int channels)
        {
            void* type = BasisWindowsMedia.NewType(BasisWindowsMedia.Audio, format);
            BasisWindowsMedia.Set(type, BasisWindowsMedia.AudioRate, (uint)rate);
            BasisWindowsMedia.Set(type, BasisWindowsMedia.AudioChannels, (uint)channels);
            BasisWindowsMedia.Set(type, BasisWindowsMedia.AudioBits, 16);
            return type;
        }

        private int Add(void* output, void* input)
        {
            int index;
            BasisWindowsMedia.Check(((delegate* unmanaged[Stdcall]<void*, void*, int*, int>)BasisWindowsMedia.Table(writer)[3])(writer, output, &index), "AddStream");
            BasisWindowsMedia.Check(((delegate* unmanaged[Stdcall]<void*, int, void*, void*, int>)BasisWindowsMedia.Table(writer)[4])(writer, index, input, null), "SetInputMediaType");
            return index;
        }

        private void Write(int stream, ReadOnlySpan<byte> data, long time, long duration, bool key)
        {
            void* sample = BasisWindowsMedia.NewSample(data.Length, out void* buffer);
            try
            {
                byte* target = BasisWindowsMedia.Lock(buffer, out _);
                data.CopyTo(new Span<byte>(target, data.Length));
                BasisWindowsMedia.Unlock(buffer);
                BasisWindowsMedia.SetLength(buffer, data.Length);
                BasisWindowsMedia.SetTimes(sample, time, duration);
                if (stream == video && key) BasisWindowsMedia.Set(sample, BasisWindowsMedia.KeyPicture, 1);
                BasisWindowsMedia.Check(((delegate* unmanaged[Stdcall]<void*, int, void*, int>)BasisWindowsMedia.Table(writer)[6])(writer, stream, sample), "WriteSample");
            }
            finally
            {
                BasisWindowsMedia.Release(ref buffer);
                BasisWindowsMedia.Release(ref sample);
            }
        }
    }
}
#endif

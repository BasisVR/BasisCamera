using System;
using System.IO;
using System.Runtime.InteropServices;
using OpusSharp.Core;

namespace Basis
{
    /// <summary>Pictures of any codec and Opus sound in a Matroska file.</summary>
    internal sealed class BasisMkvContainer : IBasisVideoContainer
    {
        private const int OpusRate = 48000, PacketSamples = 960, PacketValues = PacketSamples * BasisRecordingAudioBuffer.Channels, OpusBitRate = 192000;

        private readonly BasisVideoCodec codec;
        private readonly FileStream file;
        private readonly BasisMatroskaWriter writer;
        private readonly OpusEncoder opus;
        private readonly BasisSoundResampler resampler;
        private readonly byte[] packet = new byte[4000];
        private readonly short[] waiting = new short[PacketValues];
        private short[] converted;
        private byte[] picture;
        private int waitingValues;
        private long packets;

        public bool PlaysUnfinished => true;
        public long FullAtBytes => long.MaxValue;

        internal BasisMkvContainer(string path, BasisVideoCodec codec, byte[] firstPicture, int width, int height, int frameRate, int audioSampleRate, int audioChannels)
        {
            this.codec = codec;
            string name = codec == BasisVideoCodec.Av1 ? "V_AV1" : codec == BasisVideoCodec.Hevc ? "V_MPEGH/ISO/HEVC" : "V_MPEG4/ISO/AVC";
            byte[] found = codec == BasisVideoCodec.Av1 ? BasisAv1Stream.Configuration(firstPicture) : codec == BasisVideoCodec.Hevc ? BasisHevcStream.Configuration(firstPicture) : BasisH264Stream.Configuration(firstPicture);
            byte[] configuration = found ?? throw new BasisMediaException("the first picture has no parameters");
            file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
            try
            {
                if (audioSampleRate <= 0)
                {
                    writer = new BasisMatroskaWriter(file, name, configuration, width, height, frameRate);
                    return;
                }
                opus = new OpusEncoder(OpusRate, audioChannels, OpusPredefinedValues.OPUS_APPLICATION_AUDIO);
                opus.Ctl(EncoderCTL.OPUS_SET_BITRATE, OpusBitRate);
                int ahead = 0;
                opus.Ctl(EncoderCTL.OPUS_GET_LOOKAHEAD, ref ahead);
                if (audioSampleRate != OpusRate) resampler = new BasisSoundResampler(audioSampleRate, OpusRate);
                writer = new BasisMatroskaWriter(file, name, configuration, width, height, frameRate, "A_OPUS",
                    BasisMatroskaWriter.OpusHead(audioChannels, ahead, audioSampleRate), OpusRate, audioChannels, ahead / (double)OpusRate);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void WriteVideo(ReadOnlySpan<byte> data, long time, long duration, bool key)
        {
            bool isKey;
            int length = codec == BasisVideoCodec.Av1 ? BasisAv1Stream.ToUnits(data, ref picture, out isKey)
                : codec == BasisVideoCodec.Hevc ? BasisHevcStream.ToLengths(data, ref picture, out isKey) : BasisH264Stream.ToLengths(data, ref picture, out isKey);
            if (length > 0) writer.WriteVideo(picture.AsSpan(0, length), time / 10000000.0, isKey);
        }

        public void WriteAudio(byte[] pcm, int bytes)
        {
            ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(pcm.AsSpan(0, bytes));
            if (resampler != null)
            {
                int count = resampler.Convert(samples, ref converted) * BasisRecordingAudioBuffer.Channels;
                samples = converted.AsSpan(0, count);
            }
            while (samples.Length > 0)
            {
                int take = Math.Min(samples.Length, PacketValues - waitingValues);
                samples.Slice(0, take).CopyTo(waiting.AsSpan(waitingValues));
                samples = samples.Slice(take);
                waitingValues += take;
                if (waitingValues == PacketValues) EncodeWaiting();
            }
        }

        public void Finish()
        {
            if (waitingValues > 0)
            {
                Array.Clear(waiting, waitingValues, PacketValues - waitingValues);
                EncodeWaiting();
            }
            writer.Finish();
            file.Flush();
        }

        public void Dispose()
        {
            opus?.Dispose();
            file?.Dispose();
        }

        private void EncodeWaiting()
        {
            int length = opus.Encode(waiting, PacketSamples, packet, packet.Length);
            if (length > 0) writer.WriteAudio(packet.AsSpan(0, length), packets * PacketSamples / (double)OpusRate);
            packets++;
            waitingValues = 0;
        }
    }
}

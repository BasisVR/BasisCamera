using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Basis
{
    /// <summary>
    /// A Matroska file with one picture and one sound track, from its public specification (RFC 8794, RFC 9559). Blocks are gathered in clusters
    /// of a second that go to the file whole, so a file that was never finished still plays up to its last second. <see cref="Finish"/> adds the
    /// index and the length.
    /// </summary>
    public sealed class BasisMatroskaWriter
    {
        /// <summary>Times are kept in tenths of a millisecond.</summary>
        private const long TicksPerSecond = 10000;
        private const long ClusterTicks = TicksPerSecond;
        private const int VideoTrack = 1, AudioTrack = 2, SeekRoom = 128;

        private struct Cue
        {
            public long Time, Cluster;
        }

        private readonly Stream stream;
        private readonly List<Cue> cues = new List<Cue>();
        private readonly long segmentSizeAt, segmentStart, seekAt, infoAt, durationAt, tracksAt;
        private byte[] cluster = new byte[1 << 20];
        private int clusterLength;
        private long clusterTime = -1, lastTime;
        private bool clusterHasCue, finished;

        public bool HasAudio { get; }

        public BasisMatroskaWriter(Stream stream, string videoCodec, byte[] videoConfiguration, int width, int height, int frameRate,
            string audioCodec = null, byte[] audioConfiguration = null, int audioSampleRate = 0, int audioChannels = 0, double audioDelaySeconds = 0)
        {
            this.stream = stream;
            HasAudio = audioCodec != null;

            var head = new Element();
            using (head.Open(0x1A45DFA3))
            {
                head.Number(0x4286, 1);
                head.Number(0x42F7, 1);
                head.Number(0x42F2, 4);
                head.Number(0x42F3, 8);
                head.Text(0x4282, "matroska");
                head.Number(0x4287, 4);
                head.Number(0x4285, 2);
            }
            head.Id(0x18538067);
            segmentSizeAt = head.Length;
            head.UnknownSize();
            segmentStart = head.Length;
            seekAt = head.Length;
            head.Void(SeekRoom);
            infoAt = head.Length;
            using (head.Open(0x1549A966))
            {
                head.Number(0x2AD7B1, 1000000000 / TicksPerSecond);
                head.Text(0x4D80, "Basis");
                head.Text(0x5741, "Basis");
                head.Id(0x4489);
                head.Byte(0x88);
                durationAt = head.Length;
                head.Real(0);
            }
            tracksAt = head.Length;
            using (head.Open(0x1654AE6B))
            {
                using (head.Open(0xAE))
                {
                    head.Number(0xD7, VideoTrack);
                    head.Number(0x73C5, VideoTrack);
                    head.Number(0x83, 1);
                    head.Number(0x9C, 0);
                    head.Text(0x22B59C, "und");
                    head.Number(0x23E383, 1000000000L / Math.Max(1, frameRate));
                    head.Text(0x86, videoCodec);
                    if (videoConfiguration != null) head.Bytes(0x63A2, videoConfiguration);
                    using (head.Open(0xE0))
                    {
                        head.Number(0xB0, width);
                        head.Number(0xBA, height);
                        using (head.Open(0x55B0))
                        {
                            head.Number(0x55B1, 1);
                            head.Number(0x55B9, 1);
                            head.Number(0x55BA, 1);
                            head.Number(0x55BB, 1);
                        }
                    }
                }
                if (HasAudio)
                {
                    using (head.Open(0xAE))
                    {
                        head.Number(0xD7, AudioTrack);
                        head.Number(0x73C5, AudioTrack);
                        head.Number(0x83, 2);
                        head.Number(0x9C, 0);
                        head.Text(0x22B59C, "und");
                        head.Text(0x86, audioCodec);
                        if (audioConfiguration != null) head.Bytes(0x63A2, audioConfiguration);
                        if (audioDelaySeconds > 0) head.Number(0x56AA, (long)Math.Round(audioDelaySeconds * 1e9));
                        if (audioCodec == "A_OPUS") head.Number(0x56BB, 80000000);
                        using (head.Open(0xE1))
                        {
                            head.Id(0xB5);
                            head.Byte(0x88);
                            head.Real(audioSampleRate);
                            head.Number(0x9F, audioChannels);
                        }
                    }
                }
            }
            stream.Write(head.Buffer, 0, head.Length);
        }

        /// <summary>What an Opus track says about itself (RFC 7845, 5.1).</summary>
        public static byte[] OpusHead(int channels, int preSkip, int inputRate)
        {
            var head = new byte[19];
            Encoding.ASCII.GetBytes("OpusHead", 0, 8, head, 0);
            head[8] = 1;
            head[9] = (byte)channels;
            BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(10), (ushort)preSkip);
            BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(12), (uint)inputRate);
            return head;
        }

        public void WriteVideo(ReadOnlySpan<byte> data, double seconds, bool key) => Write(VideoTrack, data, seconds, key);
        public void WriteAudio(ReadOnlySpan<byte> data, double seconds) => Write(AudioTrack, data, seconds, true);

        public void Finish()
        {
            if (finished) return;
            finished = true;
            FlushCluster();
            long cuesAt = stream.Position;
            var index = new Element();
            using (index.Open(0x1C53BB6B))
            {
                foreach (Cue cue in cues)
                {
                    using (index.Open(0xBB))
                    {
                        index.Number(0xB3, cue.Time);
                        using (index.Open(0xB7))
                        {
                            index.Number(0xF7, VideoTrack);
                            index.Number(0xF1, cue.Cluster - segmentStart);
                        }
                    }
                }
            }
            if (cues.Count > 0) stream.Write(index.Buffer, 0, index.Length);
            long end = stream.Position;

            var seek = new Element();
            using (seek.Open(0x114D9B74))
            {
                Seek(seek, 0x1549A966, infoAt);
                Seek(seek, 0x1654AE6B, tracksAt);
                if (cues.Count > 0) Seek(seek, 0x1C53BB6B, cuesAt);
            }
            seek.Void(SeekRoom - seek.Length);
            stream.Position = seekAt;
            stream.Write(seek.Buffer, 0, seek.Length);

            Span<byte> number = stackalloc byte[8];
            BinaryPrimitives.WriteInt64BigEndian(number, BitConverter.DoubleToInt64Bits(lastTime));
            stream.Position = durationAt;
            stream.Write(number);
            BinaryPrimitives.WriteInt64BigEndian(number, (end - segmentStart) | (1L << 56));
            stream.Position = segmentSizeAt;
            stream.Write(number);
            stream.Position = end;
        }

        private void Seek(Element seek, uint id, long at)
        {
            using (seek.Open(0x4DBB))
            {
                Span<byte> name = stackalloc byte[4];
                BinaryPrimitives.WriteUInt32BigEndian(name, id);
                seek.Bytes(0x53AB, name);
                seek.Number(0x53AC, at - segmentStart);
            }
        }

        private void Write(int track, ReadOnlySpan<byte> data, double seconds, bool key)
        {
            if (finished) throw new InvalidOperationException("Writer already finished.");
            long time = Math.Max(0, (long)Math.Round(seconds * TicksPerSecond));
            bool cue = track == VideoTrack && key;
            if (clusterTime < 0 || time - clusterTime >= ClusterTicks || time < clusterTime - 32000 || clusterLength > 32 << 20 || cue && time > clusterTime && clusterHasCue)
            {
                FlushCluster();
                clusterTime = time;
            }
            if (cue && !clusterHasCue)
            {
                clusterHasCue = true;
                cues.Add(new Cue { Time = time, Cluster = stream.Position });
            }
            lastTime = Math.Max(lastTime, time);
            int size = data.Length + 4;
            Reserve(size + 9);
            cluster[clusterLength++] = 0xA3;
            BinaryPrimitives.WriteUInt32BigEndian(cluster.AsSpan(clusterLength), (uint)size | 0x10000000u);
            clusterLength += 4;
            cluster[clusterLength++] = (byte)(0x80 | track);
            BinaryPrimitives.WriteInt16BigEndian(cluster.AsSpan(clusterLength), (short)(time - clusterTime));
            clusterLength += 2;
            cluster[clusterLength++] = (byte)(key ? 0x80 : 0);
            data.CopyTo(cluster.AsSpan(clusterLength));
            clusterLength += data.Length;
        }

        private void Reserve(int more)
        {
            if (cluster.Length < clusterLength + more) Array.Resize(ref cluster, Math.Max(clusterLength + more, cluster.Length * 2));
        }

        private void FlushCluster()
        {
            if (clusterTime < 0 || clusterLength == 0) return;
            Span<byte> head = stackalloc byte[22];
            BinaryPrimitives.WriteUInt32BigEndian(head, 0x1F43B675);
            BinaryPrimitives.WriteInt64BigEndian(head.Slice(4), (clusterLength + 10L) | (1L << 56));
            head[12] = 0xE7;
            head[13] = 0x88;
            BinaryPrimitives.WriteInt64BigEndian(head.Slice(14), clusterTime);
            stream.Write(head);
            stream.Write(cluster, 0, clusterLength);
            clusterLength = 0;
            clusterTime = -1;
            clusterHasCue = false;
        }

        /// <summary>Elements in memory. An open one gets its size when it is closed.</summary>
        private sealed class Element : IDisposable
        {
            private readonly Stack<int> open = new Stack<int>();
            public byte[] Buffer = new byte[1024];
            public int Length;

            public Element Open(uint id)
            {
                Id(id);
                open.Push(Length);
                UnknownSize();
                return this;
            }

            public void Dispose()
            {
                int at = open.Pop();
                BinaryPrimitives.WriteInt64BigEndian(Buffer.AsSpan(at), (Length - at - 8L) | (1L << 56));
            }

            public void Byte(byte value) => Room(1)[0] = value;
            public void UnknownSize() => BinaryPrimitives.WriteInt64BigEndian(Room(8), 0x01FFFFFFFFFFFFFF);
            public void Real(double value) => BinaryPrimitives.WriteInt64BigEndian(Room(8), BitConverter.DoubleToInt64Bits(value));

            public void Id(uint id)
            {
                for (int shift = id > 0xFFFFFF ? 24 : id > 0xFFFF ? 16 : id > 0xFF ? 8 : 0; shift >= 0; shift -= 8) Byte((byte)(id >> shift));
            }

            public void Number(uint id, long value)
            {
                Id(id);
                Byte(0x88);
                BinaryPrimitives.WriteInt64BigEndian(Room(8), value);
            }

            public void Text(uint id, string text) => Bytes(id, Encoding.ASCII.GetBytes(text));

            public void Bytes(uint id, ReadOnlySpan<byte> bytes)
            {
                Id(id);
                BinaryPrimitives.WriteInt64BigEndian(Room(8), bytes.Length | (1L << 56));
                bytes.CopyTo(Room(bytes.Length));
            }

            /// <summary>Unused room of <paramref name="total"/> bytes, which readers step over.</summary>
            public void Void(int total)
            {
                Byte(0xEC);
                Byte((byte)(0x80 | (total - 2)));
                Room(total - 2).Clear();
            }

            private Span<byte> Room(int length)
            {
                if (Buffer.Length < Length + length) Array.Resize(ref Buffer, Math.Max(Length + length, Buffer.Length * 2));
                Length += length;
                return Buffer.AsSpan(Length - length, length);
            }
        }
    }
}

using System;
namespace Basis
{
    /// <summary>
    /// Turns the byte stream an HEVC encoder writes (units behind start codes, ITU-T H.265 Annex B) into what a file holds: every unit behind its
    /// length, and the parameter sets once in the file's own record (ISO/IEC 14496-15, hvcC).
    /// </summary>
    public static class BasisHevcStream
    {
        private const int FirstKeySlice = 16, LastKeySlice = 23, Video = 32, Sequence = 33, Picture = 34, UnitDelimiter = 35, HeaderBytes = 2;

        private static int KindOf(byte first) => first >> 1 & 63;

        /// <summary>The units with lengths before them, without delimiters and parameter sets. <paramref name="output"/> grows when it must.</summary>
        public static int ToLengths(ReadOnlySpan<byte> stream, ref byte[] output, out bool key)
        {
            key = false;
            int written = 0, from = 0;
            while (BasisH264Stream.NextUnit(stream, from, out int start, out int length))
            {
                from = start + length;
                if (length < HeaderBytes)
                {
                    continue;
                }
                int kind = KindOf(stream[start]);
                if (kind >= Video && kind <= UnitDelimiter)
                {
                    continue;
                }
                key |= kind >= FirstKeySlice && kind <= LastKeySlice;
                BasisH264Stream.AddUnit(stream.Slice(start, length), ref output, ref written);
            }
            return written;
        }

        /// <summary>The hvcC record from the parameter sets in <paramref name="stream"/>, null when it does not hold all three.</summary>
        public static byte[] Configuration(ReadOnlySpan<byte> stream)
        {
            ReadOnlySpan<byte> video = default, sequence = default, picture = default;
            int from = 0;
            while (BasisH264Stream.NextUnit(stream, from, out int start, out int length))
            {
                from = start + length;
                if (length < HeaderBytes)
                {
                    continue;
                }
                ReadOnlySpan<byte> unit = stream.Slice(start, length);
                int kind = KindOf(unit[0]);
                if (kind == Video && video.IsEmpty)
                {
                    video = unit;
                }
                else if (kind == Sequence && sequence.IsEmpty)
                {
                    sequence = unit;
                }
                else if (kind == Picture && picture.IsEmpty)
                {
                    picture = unit;
                }
            }
            if (video.IsEmpty || sequence.Length < 16 || picture.IsEmpty)
            {
                return null;
            }

            byte[] plain = WithoutGuards(sequence.Slice(HeaderBytes));
            var bits = new BasisBitReader(plain);
            bits.Skip(4);
            int moreLayers = bits.Read(3), nested = bits.Read(1);
            bits.Skip(96);
            int present = 0;
            for (int Layer = 0; moreLayers > 0 && Layer < 8; Layer++)
            {
                int flags = bits.Read(2);
                if (Layer < moreLayers)
                {
                    present += (flags >> 1) * 88 + (flags & 1) * 8;
                }
            }
            bits.Skip(present);
            bits.ReadGolomb();
            int chroma = bits.ReadGolomb();
            if (chroma == 3)
            {
                bits.Skip(1);
            }
            bits.ReadGolomb();
            bits.ReadGolomb();
            if (bits.Read(1) == 1)
            {
                for (int Edge = 0; Edge < 4; Edge++)
                {
                    bits.ReadGolomb();
                }
            }
            int brightnessBits = bits.ReadGolomb(), colourBits = bits.ReadGolomb();
            if (bits.PastEnd)
            {
                return null;
            }

            var record = new byte[23 + 3 * 5 + video.Length + sequence.Length + picture.Length];
            record[0] = 1;
            plain.AsSpan(1, 12).CopyTo(record.AsSpan(1));
            record[13] = 0xF0;
            record[15] = 0xFC;
            record[16] = (byte)(0xFC | chroma);
            record[17] = (byte)(0xF8 | brightnessBits);
            record[18] = (byte)(0xF8 | colourBits);
            record[21] = (byte)((moreLayers + 1) << 3 | nested << 2 | 3);
            record[22] = 3;
            int at = 23;
            Add(record, ref at, Video, video);
            Add(record, ref at, Sequence, sequence);
            Add(record, ref at, Picture, picture);
            return record;
        }

        private static void Add(byte[] record, ref int at, int kind, ReadOnlySpan<byte> unit)
        {
            record[at++] = (byte)(0x80 | kind);
            record[at++] = 0;
            record[at++] = 1;
            record[at++] = (byte)(unit.Length >> 8);
            record[at++] = (byte)unit.Length;
            unit.CopyTo(record.AsSpan(at));
            at += unit.Length;
        }

        /// <summary>Without the threes that keep a start code from appearing inside a unit.</summary>
        private static byte[] WithoutGuards(ReadOnlySpan<byte> unit)
        {
            var plain = new byte[unit.Length + 16];
            int written = 0, zeros = 0;
            foreach (byte value in unit)
            {
                if (zeros >= 2 && value == 3)
                {
                    zeros = 0;
                    continue;
                }
                zeros = value == 0 ? zeros + 1 : 0;
                plain[written++] = value;
            }
            Array.Resize(ref plain, written);
            return plain;
        }
    }

    /// <summary>Reads a header bit by bit, the highest first. Behind its end there are zeros.</summary>
    internal ref struct BasisBitReader
    {
        private readonly ReadOnlySpan<byte> bytes;
        private int at;

        public BasisBitReader(ReadOnlySpan<byte> bytes)
        {
            this.bytes = bytes;
            at = 0;
        }

        public bool PastEnd => at > bytes.Length * 8;

        public int Read(int count)
        {
            int value = 0;
            for (int Bit = 0; Bit < count; Bit++, at++)
            {
                int index = at >> 3;
                value = value << 1 | (index < bytes.Length ? bytes[index] >> (7 - (at & 7)) & 1 : 0);
            }
            return value;
        }

        public void Skip(int count) => at += count;

        /// <summary>Exponential Golomb: as many bits as there were zeros before the first one.</summary>
        public int ReadGolomb()
        {
            int zeros = 0;
            while (zeros < 31 && !PastEnd && Read(1) == 0)
            {
                zeros++;
            }
            return (1 << zeros) - 1 + Read(zeros);
        }
    }
}

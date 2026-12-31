using System;
namespace Basis
{
    /// <summary>
    /// Turns the units an AV1 encoder writes into what a file holds: every unit with its size and no separators between pictures, and the sequence
    /// once in the file's own record (av1C), from the public AV1 and AV1-ISOBMFF specifications.
    /// </summary>
    public static class BasisAv1Stream
    {
        private const int Sequence = 1, Separator = 2, Header = 3, Picture = 6, Padding = 15;

        /// <summary>Finds the unit at <paramref name="from"/>. False at the end or when the stream is broken.</summary>
        private static bool NextUnit(ReadOnlySpan<byte> stream, ref int from, out int kind, out int extension, out ReadOnlySpan<byte> content)
        {
            kind = extension = 0;
            content = default;
            if (from >= stream.Length)
            {
                return false;
            }
            byte head = stream[from++];
            kind = head >> 3 & 15;
            extension = -1;
            if ((head & 4) != 0)
            {
                if (from >= stream.Length)
                {
                    return false;
                }
                extension = stream[from++];
            }
            long size = stream.Length - from;
            if ((head & 2) != 0)
            {
                size = 0;
                for (int Part = 0; ; Part++)
                {
                    if (Part == 8 || from >= stream.Length)
                    {
                        return false;
                    }
                    byte value = stream[from++];
                    size |= (long)(value & 127) << (Part * 7);
                    if (value < 128)
                    {
                        break;
                    }
                }
            }
            if (size > stream.Length - from)
            {
                return false;
            }
            content = stream.Slice(from, (int)size);
            from += (int)size;
            return true;
        }

        /// <summary>The units without separators and padding, each with its size. <paramref name="output"/> grows when it must.</summary>
        public static int ToUnits(ReadOnlySpan<byte> stream, ref byte[] output, out bool key)
        {
            key = false;
            int written = 0, from = 0;
            bool headerSeen = false;
            while (NextUnit(stream, ref from, out int kind, out int extension, out ReadOnlySpan<byte> content))
            {
                if (kind == Separator || kind == Padding)
                {
                    continue;
                }
                if (!headerSeen && (kind == Header || kind == Picture) && content.Length > 0)
                {
                    headerSeen = true;
                    key = (content[0] & 0xE0) == 0; // not one shown again, and of the first kind
                }
                Add(kind, extension, content, ref output, ref written);
            }
            return written;
        }

        /// <summary>The av1C record from the sequence in <paramref name="stream"/>, null when it holds none.</summary>
        public static byte[] Configuration(ReadOnlySpan<byte> stream)
        {
            int from = 0;
            while (NextUnit(stream, ref from, out int kind, out int extension, out ReadOnlySpan<byte> content))
            {
                if (kind != Sequence)
                {
                    continue;
                }
                byte[] unit = null;
                int length = 0;
                Add(kind, extension, content, ref unit, ref length);
                var record = new byte[4 + length];
                if (!Describe(content, record))
                {
                    return null;
                }
                unit.AsSpan(0, length).CopyTo(record.AsSpan(4));
                return record;
            }
            return null;
        }

        private static bool Describe(ReadOnlySpan<byte> sequence, byte[] record)
        {
            var bits = new BasisBitReader(sequence);
            int profile = bits.Read(3), level = 0, tier = 0;
            bits.Skip(1);
            bool reduced = bits.Read(1) == 1;
            if (reduced)
            {
                level = bits.Read(5);
            }
            else
            {
                int delayBits = 0;
                bool decoderModel = false;
                if (bits.Read(1) == 1)
                {
                    bits.Skip(64);
                    if (bits.Read(1) == 1)
                    {
                        bits.ReadGolomb();
                    }
                    decoderModel = bits.Read(1) == 1;
                    if (decoderModel)
                    {
                        delayBits = bits.Read(5) + 1;
                        bits.Skip(42);
                    }
                }
                bool displayDelay = bits.Read(1) == 1;
                int points = bits.Read(5) + 1;
                for (int Point = 0; Point < points; Point++)
                {
                    bits.Skip(12);
                    int pointLevel = bits.Read(5), pointTier = pointLevel > 7 ? bits.Read(1) : 0;
                    if (Point == 0)
                    {
                        (level, tier) = (pointLevel, pointTier);
                    }
                    if (decoderModel && bits.Read(1) == 1)
                    {
                        bits.Skip(delayBits * 2 + 1);
                    }
                    if (displayDelay && bits.Read(1) == 1)
                    {
                        bits.Skip(4);
                    }
                }
            }
            int widthBits = bits.Read(4) + 1, heightBits = bits.Read(4) + 1;
            bits.Skip(widthBits + heightBits);
            if (!reduced && bits.Read(1) == 1)
            {
                bits.Skip(7);
            }
            bits.Skip(3);
            if (!reduced)
            {
                bits.Skip(4);
                bool order = bits.Read(1) == 1;
                if (order)
                {
                    bits.Skip(2);
                }
                int screen = bits.Read(1) == 1 ? 2 : bits.Read(1);
                if (screen > 0 && bits.Read(1) == 0)
                {
                    bits.Skip(1);
                }
                if (order)
                {
                    bits.Skip(3);
                }
            }
            bits.Skip(3);

            int high = bits.Read(1), twelve = profile == 2 && high == 1 ? bits.Read(1) : 0, grey = profile == 1 ? 0 : bits.Read(1);
            bool srgb = false;
            if (bits.Read(1) == 1)
            {
                srgb = bits.Read(8) == 1 & bits.Read(8) == 13 & bits.Read(8) == 0;
            }
            int halfWide = 1, halfHigh = 1, place = 0;
            if (grey == 0)
            {
                if (srgb)
                {
                    halfWide = halfHigh = 0;
                }
                else
                {
                    bits.Skip(1);
                    if (profile == 1)
                    {
                        halfWide = halfHigh = 0;
                    }
                    else if (profile == 2)
                    {
                        halfWide = twelve == 1 ? bits.Read(1) : 1;
                        halfHigh = twelve == 1 && halfWide == 1 ? bits.Read(1) : 0;
                    }
                    if (halfWide == 1 && halfHigh == 1)
                    {
                        place = bits.Read(2);
                    }
                }
            }
            record[0] = 0x81;
            record[1] = (byte)(profile << 5 | level);
            record[2] = (byte)(tier << 7 | high << 6 | twelve << 5 | grey << 4 | halfWide << 3 | halfHigh << 2 | place);
            return !bits.PastEnd;
        }

        private static void Add(int kind, int extension, ReadOnlySpan<byte> content, ref byte[] output, ref int written)
        {
            int most = written + content.Length + 10;
            if (output == null || output.Length < most)
            {
                Array.Resize(ref output, Math.Max(most, (output?.Length ?? 0) * 2));
            }
            output[written++] = (byte)(kind << 3 | (extension >= 0 ? 4 : 0) | 2);
            if (extension >= 0)
            {
                output[written++] = (byte)extension;
            }
            int size = content.Length;
            do
            {
                output[written++] = (byte)(size & 127 | (size > 127 ? 128 : 0));
                size >>= 7;
            }
            while (size > 0);
            content.CopyTo(output.AsSpan(written));
            written += content.Length;
        }
    }
}

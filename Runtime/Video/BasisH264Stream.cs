using System;

namespace Basis
{
    /// <summary>
    /// Turns the byte stream an H.264 encoder writes (units behind start codes, ITU-T H.264 Annex B) into what a file holds: every unit behind its
    /// length, and the parameter sets once in the file's own record (ISO/IEC 14496-15, avcC).
    /// </summary>
    public static class BasisH264Stream
    {
        private const int UnitDelimiter = 9, Sequence = 7, Picture = 8, KeySlice = 5;

        /// <summary>Finds the next unit from <paramref name="from"/> on. False when there is none.</summary>
        public static bool NextUnit(ReadOnlySpan<byte> stream, int from, out int start, out int length)
        {
            start = length = 0;
            int at = FindCode(stream, from);
            if (at < 0) return false;
            start = at + 3;
            int next = FindCode(stream, start);
            int end = next < 0 ? stream.Length : next;
            while (end > start && stream[end - 1] == 0)
            {
                end--;
            }
            length = end - start;
            return true;
        }

        /// <summary>The units with lengths before them, without delimiters and parameter sets. <paramref name="output"/> grows when it must.</summary>
        public static int ToLengths(ReadOnlySpan<byte> stream, ref byte[] output, out bool key)
        {
            key = false;
            int written = 0, from = 0;
            while (NextUnit(stream, from, out int start, out int length))
            {
                from = start + length;
                if (length == 0) continue;
                int kind = stream[start] & 31;
                if (kind == UnitDelimiter || kind == Sequence || kind == Picture) continue;
                if (kind == KeySlice) key = true;
                AddUnit(stream.Slice(start, length), ref output, ref written);
            }
            return written;
        }

        internal static void AddUnit(ReadOnlySpan<byte> unit, ref byte[] output, ref int written)
        {
            int length = unit.Length;
            if (output == null || output.Length < written + 4 + length)
            {
                Array.Resize(ref output, Math.Max(written + 4 + length, (output?.Length ?? 0) * 2));
            }
            output[written] = (byte)(length >> 24);
            output[written + 1] = (byte)(length >> 16);
            output[written + 2] = (byte)(length >> 8);
            output[written + 3] = (byte)length;
            unit.CopyTo(output.AsSpan(written + 4));
            written += 4 + length;
        }

        /// <summary>The avcC record from the parameter sets in <paramref name="stream"/>, null when it does not hold both.</summary>
        public static byte[] Configuration(ReadOnlySpan<byte> stream)
        {
            ReadOnlySpan<byte> sequence = default, picture = default;
            int from = 0;
            while (NextUnit(stream, from, out int start, out int length))
            {
                from = start + length;
                if (length < 1) continue;
                int kind = stream[start] & 31;
                if (kind == Sequence && sequence.IsEmpty) sequence = stream.Slice(start, length);
                else if (kind == Picture && picture.IsEmpty) picture = stream.Slice(start, length);
            }
            if (sequence.Length < 4 || picture.IsEmpty) return null;
            bool high = sequence[1] == 100 || sequence[1] == 110 || sequence[1] == 122 || sequence[1] == 144;
            var record = new byte[11 + sequence.Length + picture.Length + (high ? 4 : 0)];
            int at = 0;
            record[at++] = 1;
            record[at++] = sequence[1];
            record[at++] = sequence[2];
            record[at++] = sequence[3];
            record[at++] = 0xFF;
            record[at++] = 0xE1;
            record[at++] = (byte)(sequence.Length >> 8);
            record[at++] = (byte)sequence.Length;
            sequence.CopyTo(record.AsSpan(at));
            at += sequence.Length;
            record[at++] = 1;
            record[at++] = (byte)(picture.Length >> 8);
            record[at++] = (byte)picture.Length;
            picture.CopyTo(record.AsSpan(at));
            at += picture.Length;
            if (high)
            {
                record[at++] = 0xFD;
                record[at++] = 0xF8;
                record[at++] = 0xF8;
                record[at] = 0;
            }
            return record;
        }

        private static int FindCode(ReadOnlySpan<byte> stream, int from)
        {
            while (from + 3 <= stream.Length)
            {
                int zero = stream.Slice(from).IndexOf((byte)0);
                if (zero < 0) return -1;
                from += zero;
                if (from + 3 <= stream.Length && stream[from + 1] == 0 && stream[from + 2] == 1) return from;
                from++;
            }
            return -1;
        }
    }
}

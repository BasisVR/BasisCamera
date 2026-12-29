using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Basis
{
    /// <summary>
    /// Baseline JPEG for recorded pictures, from the public standard (ITU-T T.81) with its own example Huffman tables. The engine's encoder makes
    /// a new array for every picture and is too slow for 60 of them a second; this one writes into a buffer the caller keeps. RGBA in, rows bottom
    /// up as a readback delivers them, half the colour resolution. One instance serves one thread at a time.
    /// </summary>
    [BurstCompile]
    public sealed unsafe class BasisJpegEncoder : IDisposable
    {
        private struct Tables
        {
            public fixed float LumaScale[64], ChromaScale[64];
            public fixed byte ZigZag[64];
            public fixed uint LumaDc[16], ChromaDc[16], LumaAc[256], ChromaAc[256];
        }

        private struct Writer
        {
            public byte* At, End;
            public ulong Bits;
            public int Count;
            public bool Full;
        }

        private static readonly byte[] ZigZagOrder =
        {
            0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
            35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63
        };
        private static readonly byte[] LumaQuant =
        {
            16, 11, 10, 16, 24, 40, 51, 61, 12, 12, 14, 19, 26, 58, 60, 55, 14, 13, 16, 24, 40, 57, 69, 56, 14, 17, 22, 29, 51, 87, 80, 62,
            18, 22, 37, 56, 68, 109, 103, 77, 24, 35, 55, 64, 81, 104, 113, 92, 49, 64, 78, 87, 103, 121, 120, 101, 72, 92, 95, 98, 112, 100, 103, 99
        };
        private static readonly byte[] ChromaQuant =
        {
            17, 18, 24, 47, 99, 99, 99, 99, 18, 21, 26, 66, 99, 99, 99, 99, 24, 26, 56, 99, 99, 99, 99, 99, 47, 66, 99, 99, 99, 99, 99, 99,
            99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99
        };
        private static readonly byte[] LumaDcCounts = { 0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0 };
        private static readonly byte[] ChromaDcCounts = { 0, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0 };
        private static readonly byte[] DcValues = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };
        private static readonly byte[] LumaAcCounts = { 0, 2, 1, 3, 3, 2, 4, 3, 5, 5, 4, 4, 0, 0, 1, 0x7d };
        private static readonly byte[] ChromaAcCounts = { 0, 2, 1, 2, 4, 4, 3, 4, 7, 5, 4, 4, 0, 1, 2, 0x77 };
        private static readonly byte[] LumaAcValues = Convert.FromBase64String("AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6");
        private static readonly byte[] ChromaAcValues = Convert.FromBase64String("AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6");

        private readonly int width, height;
        private readonly byte[] header;
        private Tables* tables;

        public BasisJpegEncoder(int width, int height, int quality)
        {
            if (width <= 0 || height <= 0 || width > 65535 || height > 65535) throw new ArgumentOutOfRangeException(nameof(width));
            this.width = width;
            this.height = height;
            tables = (Tables*)UnsafeUtility.Malloc(sizeof(Tables), 16, Allocator.Persistent);
            UnsafeUtility.MemClear(tables, sizeof(Tables));
            byte[] luma = Scaled(LumaQuant, quality), chroma = Scaled(ChromaQuant, quality);
            for (int Index = 0; Index < 64; Index++)
            {
                double scale = 8.0 * RowScale(Index >> 3) * RowScale(Index & 7);
                int turned = ((Index & 7) << 3) | (Index >> 3);
                tables->LumaScale[turned] = (float)(1.0 / (luma[Index] * scale));
                tables->ChromaScale[turned] = (float)(1.0 / (chroma[Index] * scale));
                int natural = ZigZagOrder[Index];
                tables->ZigZag[Index] = (byte)(((natural & 7) << 3) | (natural >> 3));
            }
            Codes(LumaDcCounts, DcValues, tables->LumaDc);
            Codes(ChromaDcCounts, DcValues, tables->ChromaDc);
            Codes(LumaAcCounts, LumaAcValues, tables->LumaAc);
            Codes(ChromaAcCounts, ChromaAcValues, tables->ChromaAc);
            header = Header(luma, chroma);
        }

        ~BasisJpegEncoder() => Release();

        public void Dispose()
        {
            Release();
            GC.SuppressFinalize(this);
        }

        /// <summary>Writes one picture and returns its length. <paramref name="output"/> is replaced by a larger one when it does not fit.</summary>
        public int Encode(byte[] rgba, ref byte[] output)
        {
            if (tables == null) throw new ObjectDisposedException(nameof(BasisJpegEncoder));
            if (rgba == null || rgba.Length < width * height * 4) throw new ArgumentException("The picture is smaller than its size says.", nameof(rgba));
            if (output == null || output.Length < header.Length + 4096) output = new byte[Math.Max(header.Length + 4096, width * height / 3)];
            while (true)
            {
                int length;
                Buffer.BlockCopy(header, 0, output, 0, header.Length);
                fixed (byte* source = rgba)
                fixed (byte* target = output)
                {
                    length = EncodeScan(source, width, height, tables, target + header.Length, output.Length - header.Length);
                }
                if (length >= 0) return header.Length + length;
                output = new byte[checked(output.Length * 2)];
            }
        }

        private void Release()
        {
            if (tables != null) UnsafeUtility.Free(tables, Allocator.Persistent);
            tables = null;
        }

        private static double RowScale(int index) => index == 0 ? 1.0 : Math.Cos(index * Math.PI / 16.0) * Math.Sqrt(2.0);

        private static byte[] Scaled(byte[] table, int quality)
        {
            quality = Math.Max(1, Math.Min(100, quality));
            int percent = quality < 50 ? 5000 / quality : 200 - quality * 2;
            var scaled = new byte[64];
            for (int Index = 0; Index < 64; Index++) scaled[Index] = (byte)Math.Max(1, Math.Min(255, (table[Index] * percent + 50) / 100));
            return scaled;
        }

        /// <summary>Code in the upper bits, its length in the lowest five.</summary>
        private static void Codes(byte[] counts, byte[] values, uint* codes)
        {
            uint code = 0;
            int next = 0;
            for (int Length = 1; Length <= 16; Length++)
            {
                for (int Index = 0; Index < counts[Length - 1]; Index++) codes[values[next++]] = (code++ << 5) | (uint)Length;
                code <<= 1;
            }
        }

        private byte[] Header(byte[] luma, byte[] chroma)
        {
            using var stream = new System.IO.MemoryStream(640);
            void Bytes(params byte[] bytes) => stream.Write(bytes, 0, bytes.Length);
            void Quant(byte id, byte[] table)
            {
                Bytes(0xFF, 0xDB, 0, 67, id);
                for (int Index = 0; Index < 64; Index++) stream.WriteByte(table[ZigZagOrder[Index]]);
            }
            void Huffman(byte id, byte[] counts, byte[] values)
            {
                int length = 19 + values.Length;
                Bytes(0xFF, 0xC4, (byte)(length >> 8), (byte)length, id);
                Bytes(counts);
                Bytes(values);
            }
            Bytes(0xFF, 0xD8, 0xFF, 0xE0, 0, 16, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0);
            Quant(0, luma);
            Quant(1, chroma);
            Bytes(0xFF, 0xC0, 0, 17, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1);
            Huffman(0x00, LumaDcCounts, DcValues);
            Huffman(0x10, LumaAcCounts, LumaAcValues);
            Huffman(0x01, ChromaDcCounts, DcValues);
            Huffman(0x11, ChromaAcCounts, ChromaAcValues);
            Bytes(0xFF, 0xDA, 0, 12, 3, 1, 0x00, 2, 0x11, 3, 0x11, 0, 63, 0);
            return stream.ToArray();
        }

        [BurstCompile(FloatMode = FloatMode.Fast)]
        private static int EncodeScan([NoAlias] byte* rgba, int width, int height, [NoAlias] Tables* tables, [NoAlias] byte* output, int capacity)
        {
            Writer writer = new Writer { At = output, End = output + capacity - 2 };
            float* luma = stackalloc float[256];
            float* red = stackalloc float[256];
            float* blue = stackalloc float[256];
            float* block = stackalloc float[64];
            short* quantised = stackalloc short[64];
            int lumaDc = 0, blueDc = 0, redDc = 0;
            for (int Top = 0; Top < height; Top += 16)
            {
                for (int Left = 0; Left < width; Left += 16)
                {
                    LoadBlock(rgba, width, height, Left, Top, luma, blue, red);
                    for (int Quarter = 0; Quarter < 4; Quarter++)
                    {
                        float* from = luma + (Quarter >> 1) * 128 + (Quarter & 1) * 8;
                        for (int Row = 0; Row < 8; Row++)
                        {
                            for (int X = 0; X < 8; X++) block[Row * 8 + X] = from[Row * 16 + X];
                        }
                        lumaDc = WriteBlock(ref writer, block, quantised, tables->LumaScale, tables->ZigZag, tables->LumaDc, tables->LumaAc, lumaDc);
                    }
                    Halve(blue, block);
                    blueDc = WriteBlock(ref writer, block, quantised, tables->ChromaScale, tables->ZigZag, tables->ChromaDc, tables->ChromaAc, blueDc);
                    Halve(red, block);
                    redDc = WriteBlock(ref writer, block, quantised, tables->ChromaScale, tables->ZigZag, tables->ChromaDc, tables->ChromaAc, redDc);
                }
                if (writer.Full) return -1;
            }
            Put(ref writer, 0x7F, 7);
            Flush(ref writer);
            if (writer.Full) return -1;
            *writer.At++ = 0xFF;
            *writer.At++ = 0xD9;
            return (int)(writer.At - output);
        }

        private static void LoadBlock(byte* rgba, int width, int height, int left, int top, float* luma, float* blue, float* red)
        {
            byte* square = stackalloc byte[16 * 16 * 4];
            int inside = math.min(16, width - left);
            for (int Row = 0; Row < 16; Row++)
            {
                byte* from = rgba + ((long)(height - 1 - math.min(top + Row, height - 1)) * width + left) * 4;
                byte* to = square + Row * 64;
                UnsafeUtility.MemCpy(to, from, inside * 4);
                for (int X = inside; X < 16; X++) ((uint*)to)[X] = ((uint*)from)[inside - 1];
            }
            uint* pixels = (uint*)square;
            for (int Index = 0; Index < 256; Index++)
            {
                uint pixel = pixels[Index];
                float r = (int)(pixel & 255), g = (int)((pixel >> 8) & 255), b = (int)((pixel >> 16) & 255);
                luma[Index] = 0.299f * r + 0.587f * g + 0.114f * b - 128f;
                blue[Index] = -0.168736f * r - 0.331264f * g + 0.5f * b;
                red[Index] = 0.5f * r - 0.418688f * g - 0.081312f * b;
            }
        }

        private static void Halve([NoAlias] float* full, [NoAlias] float* half)
        {
            for (int Row = 0; Row < 8; Row++)
            {
                float* upper = full + Row * 32;
                float* lower = upper + 16;
                for (int X = 0; X < 8; X++) half[Row * 8 + X] = (upper[X * 2] + upper[X * 2 + 1] + lower[X * 2] + lower[X * 2 + 1]) * 0.25f;
            }
        }

        /// <summary>One pass of the Arai, Agui and Nakajima transform down all eight columns. Its output is scaled, which the quantiser makes up for.</summary>
        private static void Columns([NoAlias] float* d)
        {
            for (int X = 0; X < 8; X++)
            {
                float s07 = d[X] + d[56 + X], d07 = d[X] - d[56 + X], s16 = d[8 + X] + d[48 + X], d16 = d[8 + X] - d[48 + X];
                float s25 = d[16 + X] + d[40 + X], d25 = d[16 + X] - d[40 + X], s34 = d[24 + X] + d[32 + X], d34 = d[24 + X] - d[32 + X];
                float e10 = s07 + s34, e13 = s07 - s34, e11 = s16 + s25, e12 = s16 - s25;
                d[X] = e10 + e11;
                d[32 + X] = e10 - e11;
                float z1 = (e12 + e13) * 0.707106781f;
                d[16 + X] = e13 + z1;
                d[48 + X] = e13 - z1;
                float o10 = d34 + d25, o11 = d25 + d16, o12 = d16 + d07;
                float z5 = (o10 - o12) * 0.382683433f, z2 = 0.541196100f * o10 + z5, z4 = 1.306562965f * o12 + z5, z3 = o11 * 0.707106781f;
                float z11 = d07 + z3, z13 = d07 - z3;
                d[40 + X] = z13 + z2;
                d[24 + X] = z13 - z2;
                d[8 + X] = z11 + z4;
                d[56 + X] = z11 - z4;
            }
        }

        private static void Transpose([NoAlias] float* d)
        {
            for (int Row = 0; Row < 8; Row++)
            {
                for (int X = Row + 1; X < 8; X++)
                {
                    (d[Row * 8 + X], d[X * 8 + Row]) = (d[X * 8 + Row], d[Row * 8 + X]);
                }
            }
        }

        private static int WriteBlock(ref Writer writer, [NoAlias] float* block, [NoAlias] short* quantised, [NoAlias] float* scale, byte* zigzag, uint* dc, uint* ac, int lastDc)
        {
            // Columns, turned, columns again: the coefficients come out turned, and so are the scale and the zigzag.
            Columns(block);
            Transpose(block);
            Columns(block);
            for (int Index = 0; Index < 64; Index++) quantised[Index] = (short)math.round(block[Index] * scale[Index]);
            ulong set = 0;
            for (int Index = 1; Index < 64; Index++) set |= (quantised[zigzag[Index]] != 0 ? 1ul : 0ul) << Index;

            int value = quantised[0], difference = value - lastDc;
            int size = Size(difference);
            Put(ref writer, dc[size] >> 5, (int)(dc[size] & 31));
            Put(ref writer, Magnitude(difference, size), size);

            int last = 0;
            while (set != 0)
            {
                int at = math.tzcnt(set), zeros = at - last - 1;
                set &= set - 1;
                for (; zeros > 15; zeros -= 16) Put(ref writer, ac[0xF0] >> 5, (int)(ac[0xF0] & 31));
                int coefficient = quantised[zigzag[at]];
                size = Size(coefficient);
                uint code = ac[(zeros << 4) | size];
                Put(ref writer, ((code >> 5) << size) | Magnitude(coefficient, size), (int)(code & 31) + size);
                last = at;
            }
            if (last != 63) Put(ref writer, ac[0] >> 5, (int)(ac[0] & 31));
            return value;
        }

        private static int Size(int value) => 32 - math.lzcnt(math.abs(value));
        private static uint Magnitude(int value, int size) => (uint)(value < 0 ? value - 1 : value) & ((1u << size) - 1);

        private static void Put(ref Writer writer, uint bits, int count)
        {
            writer.Bits = (writer.Bits << count) | bits;
            writer.Count += count;
            if (writer.Count >= 32) Flush(ref writer);
        }

        private static void Flush(ref Writer writer)
        {
            if (writer.End - writer.At < 16)
            {
                writer.Full = true;
                writer.Count = 0;
                return;
            }
            while (writer.Count >= 8)
            {
                writer.Count -= 8;
                byte value = (byte)(writer.Bits >> writer.Count);
                *writer.At++ = value;
                if (value == 0xFF) *writer.At++ = 0;
            }
        }
    }
}

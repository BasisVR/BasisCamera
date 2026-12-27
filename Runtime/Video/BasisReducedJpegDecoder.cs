using System;

namespace Basis
{
    /// <summary>
    /// Decodes a baseline JPEG at an eighth, a quarter, half or all of its size, off the main thread.
    /// The engine only decodes on the main thread and only at full size. Rows come out top first.
    /// Keeps its buffers, so use one per thread.
    /// </summary>
    public sealed class BasisReducedJpegDecoder
    {
        private const int FastBits = 9;

        private static readonly byte[] ZigZag =
        {
            0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
            35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63
        };

        private sealed class HuffmanTable
        {
            public readonly ushort[] Fast = new ushort[1 << FastBits];
            public readonly int[] MaxCode = new int[18], Offset = new int[17];
            public readonly byte[] Symbols = new byte[256];
            public bool Defined;
        }

        private struct Component
        {
            public int Id, Across, Down, Quantizer, Dc, Ac, Stride, Rows, Previous;
            public byte[] Plane;
        }

        private readonly int[][] quantizers = { new int[64], new int[64], new int[64], new int[64] };
        private readonly HuffmanTable[] dcTables = { new HuffmanTable(), new HuffmanTable(), new HuffmanTable(), new HuffmanTable() };
        private readonly HuffmanTable[] acTables = { new HuffmanTable(), new HuffmanTable(), new HuffmanTable(), new HuffmanTable() };
        private readonly Component[] components = new Component[3];
        private readonly float[] block = new float[64], rows = new float[64], basis = new float[64];
        private byte[] data;
        private int position, end, bitCount, componentCount, restartInterval, size;
        private uint bits;

        public int Width { get; private set; }
        public int Height { get; private set; }

        /// <summary>Size of a side once decoded with <paramref name="blockSize"/> pixels for every eight.</summary>
        public static int Reduced(int side, int blockSize) => (side * blockSize + 7) / 8;

        /// <summary>Decodes into <paramref name="rgba"/>, growing it when it is too small.</summary>
        /// <param name="blockSize">Pixels kept for every eight: 1, 2, 4 or 8.</param>
        public void Decode(byte[] jpeg, int length, int blockSize, ref byte[] rgba)
        {
            data = jpeg;
            position = 0;
            end = length;
            restartInterval = 0;
            componentCount = 0;
            SetBlockSize(blockSize);
            if (length < 4 || data[0] != 0xFF || data[1] != 0xD8)
            {
                throw new FormatException("Not a JPEG.");
            }
            position = 2;
            while (true)
            {
                int marker = NextMarker();
                if (marker == 0xD9)
                {
                    throw new FormatException("JPEG without a picture.");
                }
                int segment = ReadShort(), next = position + segment - 2;
                if (segment < 2 || next > end)
                {
                    throw new FormatException("JPEG segment runs past the end.");
                }
                switch (marker)
                {
                    case 0xC0:
                    case 0xC1:
                        ReadFrame();
                        break;
                    case 0xC4:
                        ReadHuffman(next);
                        break;
                    case 0xDB:
                        ReadQuantizers(next);
                        break;
                    case 0xDD:
                        restartInterval = ReadShort();
                        break;
                    case 0xDA:
                        ReadScanHeader();
                        position = next;
                        ReadScan();
                        Compose(ref rgba);
                        return;
                    default:
                        if (marker >= 0xC2 && marker <= 0xCF && marker != 0xC8 && marker != 0xCC)
                        {
                            throw new NotSupportedException("Only baseline JPEG is decoded.");
                        }
                        break;
                }
                position = next;
            }
        }

        private void SetBlockSize(int blockSize)
        {
            if (blockSize != 1 && blockSize != 2 && blockSize != 4 && blockSize != 8)
            {
                throw new ArgumentOutOfRangeException(nameof(blockSize));
            }
            size = blockSize;
            for (int x = 0; x < size; x++)
            {
                for (int u = 0; u < size; u++)
                {
                    double scale = u == 0 ? Math.Sqrt(1.0 / 8.0) : Math.Sqrt(2.0 / 8.0);
                    basis[x * size + u] = (float)(scale * Math.Cos((2 * x + 1) * u * Math.PI / (2 * size)));
                }
            }
        }

        private int ReadByte()
        {
            if (position >= end)
            {
                throw new FormatException("JPEG ends early.");
            }
            return data[position++];
        }
        private int ReadShort()
        {
            int high = ReadByte();
            return high << 8 | ReadByte();
        }
        private int NextMarker()
        {
            while (ReadByte() != 0xFF)
            {
            }
            int marker = ReadByte();
            while (marker == 0xFF)
            {
                marker = ReadByte();
            }
            return marker;
        }

        private void ReadQuantizers(int next)
        {
            while (position < next)
            {
                int info = ReadByte();
                int[] table = quantizers[info & 3];
                for (int Index = 0; Index < 64; Index++)
                {
                    table[Index] = info >> 4 != 0 ? ReadShort() : ReadByte();
                }
            }
        }
        private void ReadHuffman(int next)
        {
            Span<int> counts = stackalloc int[17];
            while (position < next)
            {
                int info = ReadByte(), total = 0;
                HuffmanTable table = (info >> 4 != 0 ? acTables : dcTables)[info & 3];
                for (int Length = 1; Length <= 16; Length++)
                {
                    counts[Length] = ReadByte();
                    total += counts[Length];
                }
                if (total > 256)
                {
                    throw new FormatException("JPEG Huffman table is too long.");
                }
                for (int Index = 0; Index < total; Index++)
                {
                    table.Symbols[Index] = (byte)ReadByte();
                }
                Array.Clear(table.Fast, 0, table.Fast.Length);
                int code = 0, symbol = 0;
                for (int Length = 1; Length <= 16; Length++)
                {
                    table.Offset[Length] = symbol - code;
                    for (int Index = 0; Index < counts[Length]; Index++, code++, symbol++)
                    {
                        if (code >= 1 << Length)
                        {
                            throw new FormatException("JPEG Huffman table is broken.");
                        }
                        if (Length > FastBits)
                        {
                            continue;
                        }
                        int first = code << (FastBits - Length), span = 1 << (FastBits - Length);
                        for (int Slot = 0; Slot < span; Slot++)
                        {
                            table.Fast[first + Slot] = (ushort)(Length << 8 | table.Symbols[symbol]);
                        }
                    }
                    table.MaxCode[Length] = code << (16 - Length);
                    code <<= 1;
                }
                table.MaxCode[17] = int.MaxValue;
                table.Defined = true;
            }
        }
        private void ReadFrame()
        {
            if (ReadByte() != 8)
            {
                throw new NotSupportedException("Only eight bit JPEG is decoded.");
            }
            Height = ReadShort();
            Width = ReadShort();
            componentCount = ReadByte();
            if (Width == 0 || Height == 0 || (componentCount != 1 && componentCount != 3))
            {
                throw new NotSupportedException("JPEG has an unsupported layout.");
            }
            for (int Index = 0; Index < componentCount; Index++)
            {
                ref Component component = ref components[Index];
                component.Id = ReadByte();
                int sampling = ReadByte();
                component.Across = componentCount == 1 ? 1 : sampling >> 4;
                component.Down = componentCount == 1 ? 1 : sampling & 15;
                component.Quantizer = ReadByte() & 3;
                if (component.Across < 1 || component.Across > 4 || component.Down < 1 || component.Down > 4)
                {
                    throw new FormatException("JPEG sampling is broken.");
                }
            }
        }
        private void ReadScanHeader()
        {
            if (componentCount == 0 || ReadByte() != componentCount)
            {
                throw new NotSupportedException("JPEG has more than one scan.");
            }
            for (int Index = 0; Index < componentCount; Index++)
            {
                int id = ReadByte(), tables = ReadByte();
                ref Component component = ref components[Index];
                component.Dc = tables >> 4 & 3;
                component.Ac = tables & 3;
                if (component.Id != id || !dcTables[component.Dc].Defined || !acTables[component.Ac].Defined)
                {
                    throw new FormatException("JPEG scan is broken.");
                }
            }
        }

        private void ReadScan()
        {
            int across = 1, down = 1;
            for (int Index = 0; Index < componentCount; Index++)
            {
                across = Math.Max(across, components[Index].Across);
                down = Math.Max(down, components[Index].Down);
            }
            int unitsWide = (Width + across * 8 - 1) / (across * 8), unitsHigh = (Height + down * 8 - 1) / (down * 8);
            for (int Index = 0; Index < componentCount; Index++)
            {
                ref Component component = ref components[Index];
                component.Stride = unitsWide * component.Across * size;
                component.Rows = unitsHigh * component.Down * size;
                if (component.Plane == null || component.Plane.Length < component.Stride * component.Rows)
                {
                    component.Plane = new byte[component.Stride * component.Rows];
                }
            }
            ResetEntropy();
            int untilRestart = restartInterval;
            for (int unitY = 0; unitY < unitsHigh; unitY++)
            {
                for (int unitX = 0; unitX < unitsWide; unitX++)
                {
                    if (restartInterval > 0 && untilRestart-- == 0)
                    {
                        int marker = NextMarker();
                        if (marker < 0xD0 || marker > 0xD7)
                        {
                            throw new FormatException("JPEG restart marker is missing.");
                        }
                        ResetEntropy();
                        untilRestart = restartInterval - 1;
                    }
                    for (int Index = 0; Index < componentCount; Index++)
                    {
                        ref Component component = ref components[Index];
                        for (int blockY = 0; blockY < component.Down; blockY++)
                        {
                            for (int blockX = 0; blockX < component.Across; blockX++)
                            {
                                bool flat = ReadBlock(ref component);
                                WriteBlock(component.Plane, ((unitY * component.Down + blockY) * component.Stride + unitX * component.Across + blockX) * size, component.Stride, flat);
                            }
                        }
                    }
                }
            }
        }
        private void ResetEntropy()
        {
            bits = 0;
            bitCount = 0;
            for (int Index = 0; Index < componentCount; Index++)
            {
                components[Index].Previous = 0;
            }
        }

        private void FillBits()
        {
            while (bitCount <= 24)
            {
                uint value = 0;
                if (position < end)
                {
                    value = data[position];
                    if (value != 0xFF)
                    {
                        position++;
                    }
                    else if (position + 1 < end && data[position + 1] == 0)
                    {
                        position += 2;
                    }
                    else
                    {
                        // A marker ends the data. Zeros stand in for whatever is read past it.
                        value = 0;
                    }
                }
                bits |= value << (24 - bitCount);
                bitCount += 8;
            }
        }
        private int ReadSymbol(HuffmanTable table)
        {
            if (bitCount < 16)
            {
                FillBits();
            }
            int fast = table.Fast[bits >> (32 - FastBits)], length;
            if (fast != 0)
            {
                length = fast >> 8;
                bits <<= length;
                bitCount -= length;
                return fast & 255;
            }
            int look = (int)(bits >> 16);
            length = FastBits + 1;
            while (look >= table.MaxCode[length])
            {
                length++;
            }
            if (length > 16)
            {
                throw new FormatException("JPEG data is broken.");
            }
            int symbol = table.Symbols[(look >> (16 - length)) + table.Offset[length] & 255];
            bits <<= length;
            bitCount -= length;
            return symbol;
        }
        private int ReadValue(int length)
        {
            if (bitCount < length)
            {
                FillBits();
            }
            int value = (int)(bits >> (32 - length));
            bits <<= length;
            bitCount -= length;
            return value < 1 << (length - 1) ? value - (1 << length) + 1 : value;
        }
        /// <summary>Reads one block, keeping only what this size needs. True when it is a single flat value.</summary>
        private bool ReadBlock(ref Component component)
        {
            Array.Clear(block, 0, size * size);
            int[] quantizer = quantizers[component.Quantizer];
            int length = ReadSymbol(dcTables[component.Dc]) & 15;
            if (length > 0)
            {
                component.Previous += ReadValue(length);
            }
            block[0] = component.Previous * quantizer[0];
            bool flat = true;
            HuffmanTable table = acTables[component.Ac];
            for (int Index = 1; Index < 64; Index++)
            {
                int symbol = ReadSymbol(table);
                length = symbol & 15;
                if (length == 0)
                {
                    if (symbol != 0xF0)
                    {
                        break;
                    }
                    Index += 15;
                    continue;
                }
                Index += symbol >> 4;
                if (Index > 63)
                {
                    throw new FormatException("JPEG data is broken.");
                }
                int value = ReadValue(length), at = ZigZag[Index], column = at & 7, row = at >> 3;
                if (column < size && row < size)
                {
                    block[row * size + column] = value * quantizer[Index];
                    flat = false;
                }
            }
            return flat;
        }
        private void WriteBlock(byte[] plane, int at, int stride, bool flat)
        {
            if (flat)
            {
                byte value = ToByte(block[0] * 0.125f + 128.5f);
                for (int y = 0; y < size; y++, at += stride)
                {
                    for (int x = 0; x < size; x++)
                    {
                        plane[at + x] = value;
                    }
                }
                return;
            }
            for (int row = 0; row < size; row++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sum = 0f;
                    for (int u = 0; u < size; u++)
                    {
                        sum += basis[x * size + u] * block[row * size + u];
                    }
                    rows[row * size + x] = sum;
                }
            }
            for (int y = 0; y < size; y++, at += stride)
            {
                for (int x = 0; x < size; x++)
                {
                    float sum = 0f;
                    for (int v = 0; v < size; v++)
                    {
                        sum += basis[y * size + v] * rows[v * size + x];
                    }
                    plane[at + x] = ToByte(sum + 128.5f);
                }
            }
        }
        private static byte ToByte(float value) => value <= 0f ? (byte)0 : value >= 255f ? (byte)255 : (byte)value;

        private void Compose(ref byte[] rgba)
        {
            int width = Reduced(Width, size), height = Reduced(Height, size), to = 0;
            if (rgba == null || rgba.Length < width * height * 4)
            {
                rgba = new byte[width * height * 4];
            }
            if (componentCount == 1)
            {
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++, to += 4)
                    {
                        rgba[to] = rgba[to + 1] = rgba[to + 2] = components[0].Plane[y * components[0].Stride + x];
                        rgba[to + 3] = 255;
                    }
                }
                return;
            }
            Component light = components[0], blue = components[1], red = components[2];
            int across = Math.Max(light.Across, Math.Max(blue.Across, red.Across)), down = Math.Max(light.Down, Math.Max(blue.Down, red.Down));
            for (int y = 0; y < height; y++)
            {
                int lightRow = y * light.Down / down * light.Stride, blueRow = y * blue.Down / down * blue.Stride, redRow = y * red.Down / down * red.Stride;
                for (int x = 0; x < width; x++, to += 4)
                {
                    float l = light.Plane[lightRow + x * light.Across / across] + 0.5f, b = blue.Plane[blueRow + x * blue.Across / across] - 128f, r = red.Plane[redRow + x * red.Across / across] - 128f;
                    rgba[to] = ToByte(l + 1.402f * r);
                    rgba[to + 1] = ToByte(l - 0.344136f * b - 0.714136f * r);
                    rgba[to + 2] = ToByte(l + 1.772f * b);
                    rgba[to + 3] = 255;
                }
            }
        }
    }
}

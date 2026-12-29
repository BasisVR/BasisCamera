using System;

/// <summary>The noise the film grain is drawn with: soft grains of one size, the same at every edge so that it can be repeated.</summary>
public static class BasisCameraGrainNoise
{
    public const int Size = 512;

    /// <summary>How far the grain moves a mid grey at full strength, before the response takes some of it back.</summary>
    public const float Spread = 0.13f;
    private const int Passes = 3;

    /// <summary>One byte per texel around 128, with grains <paramref name="sigma"/> texels wide.</summary>
    public static byte[] Make(float sigma, uint seed)
    {
        const int Count = Size * Size;
        float[] noise = new float[Count], swap = new float[Count];
        uint state = seed | 1u;
        for (int Index = 0; Index < Count; Index++)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            noise[Index] = (state >> 8) * (1f / 16777216f) - 0.5f;
        }

        // Three running means are close to a bell curve and cost the same at any width.
        float width = (float)Math.Sqrt(12f * sigma * sigma / Passes + 1f);
        int radius = (int)((width - 1f) * 0.5f);
        float edge = (width - (2 * radius + 1)) * 0.5f;
        for (int Pass = 0; Pass < Passes * 2; Pass++)
        {
            Blur(noise, swap, radius, edge);
            (noise, swap) = (swap, noise);
        }

        double sum = 0, squares = 0;
        for (int Index = 0; Index < Count; Index++)
        {
            sum += noise[Index];
            squares += (double)noise[Index] * noise[Index];
        }
        float mean = (float)(sum / Count), scale = 127.5f * Spread / (float)Math.Sqrt(squares / Count - (double)mean * mean);
        byte[] bytes = new byte[Count];
        for (int Index = 0; Index < Count; Index++)
        {
            bytes[Index] = (byte)Math.Max(0f, Math.Min(255f, 128f + (noise[Index] - mean) * scale));
        }
        return bytes;
    }

    /// <summary>Along the rows, and turned over on the way out: twice makes it both ways.</summary>
    private static void Blur(float[] from, float[] to, int radius, float edge)
    {
        const int Mask = Size - 1;
        for (int Row = 0; Row < Size; Row++)
        {
            int start = Row * Size;
            float sum = 0f;
            for (int Offset = -radius; Offset <= radius; Offset++)
            {
                sum += from[start + (Offset & Mask)];
            }
            for (int Column = 0; Column < Size; Column++)
            {
                float next = from[start + ((Column + radius + 1) & Mask)];
                to[Column * Size + Row] = sum + (from[start + ((Column - radius - 1) & Mask)] + next) * edge;
                sum += next - from[start + ((Column - radius) & Mask)];
            }
        }
    }
}

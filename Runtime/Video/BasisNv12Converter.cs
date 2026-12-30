using System;
using Unity.Burst;

namespace Basis
{
    /// <summary>
    /// The picture as encoders want it: brightness for every pixel and colour for every four (BT.709, 16 to 235). Rows arrive bottom up and leave
    /// top down; an odd row or column at the edge is left out.
    /// </summary>
    [BurstCompile]
    public static unsafe class BasisNv12Converter
    {
        public static void FromRgba(byte[] rgba, int width, int height, byte[] nv12, int evenWidth, int evenHeight)
        {
            if (rgba.Length < width * height * 4 || nv12.Length < evenWidth * evenHeight * 3 / 2) throw new ArgumentException("The picture does not have the size it should.");
            fixed (byte* source = rgba)
            fixed (byte* target = nv12)
            {
                Convert(source, width, height, target, evenWidth, evenHeight);
            }
        }

        /// <summary>The picture back again, at any size, for the rare case that no encoder is left for it.</summary>
        public static void ToRgba(byte[] nv12, int evenWidth, int evenHeight, byte[] rgba, int width, int height)
        {
            for (int Row = 0; Row < height; Row++)
            {
                int from = (int)((long)Row * evenHeight / height), at = (height - 1 - Row) * width * 4;
                for (int X = 0; X < width; X++, at += 4)
                {
                    int across = (int)((long)X * evenWidth / width), colour = evenWidth * (evenHeight + from / 2) + (across & ~1);
                    float y = 1.16438f * (nv12[from * evenWidth + across] - 16), blue = nv12[colour] - 128, red = nv12[colour + 1] - 128;
                    rgba[at] = (byte)Math.Max(0f, Math.Min(255f, y + 1.79274f * red + 0.5f));
                    rgba[at + 1] = (byte)Math.Max(0f, Math.Min(255f, y - 0.21325f * blue - 0.53291f * red + 0.5f));
                    rgba[at + 2] = (byte)Math.Max(0f, Math.Min(255f, y + 2.11240f * blue + 0.5f));
                    rgba[at + 3] = 255;
                }
            }
        }

        /// <summary>A smaller picture from a larger one, up to half its size with nothing left out.</summary>
        public static void Shrink(byte[] rgba, int width, int height, byte[] target, int toWidth, int toHeight)
        {
            if (rgba.Length < width * height * 4 || target.Length < toWidth * toHeight * 4) throw new ArgumentException("The picture does not have the size it should.");
            fixed (byte* from = rgba)
            fixed (byte* to = target)
            {
                ShrinkRows(from, width, height, to, toWidth, toHeight);
            }
        }

        [BurstCompile]
        private static void ShrinkRows([NoAlias] byte* from, int width, int height, [NoAlias] byte* to, int toWidth, int toHeight)
        {
            for (int Row = 0; Row < toHeight; Row++)
            {
                long down = Math.Max(0, ((2L * Row + 1) * height * 128 / toHeight) - 128);
                int top = (int)(down >> 8), low = (int)(down & 255);
                byte* upper = from + (long)top * width * 4, lower = from + (long)Math.Min(top + 1, height - 1) * width * 4, at = to + (long)Row * toWidth * 4;
                for (int X = 0; X < toWidth; X++, at += 4)
                {
                    long along = Math.Max(0, ((2L * X + 1) * width * 128 / toWidth) - 128);
                    int left = (int)(along >> 8), near = (int)(along & 255), right = Math.Min(left + 1, width - 1);
                    for (int Channel = 0; Channel < 4; Channel++)
                    {
                        int above = upper[left * 4 + Channel] * (256 - near) + upper[right * 4 + Channel] * near;
                        int below = lower[left * 4 + Channel] * (256 - near) + lower[right * 4 + Channel] * near;
                        at[Channel] = (byte)((above * (256 - low) + below * low + 32768) >> 16);
                    }
                }
            }
        }

        [BurstCompile]
        private static void Convert([NoAlias] byte* rgba, int width, int height, [NoAlias] byte* nv12, int evenWidth, int evenHeight)
        {
            for (int Row = 0; Row < evenHeight; Row++)
            {
                uint* from = (uint*)rgba + (long)(height - 1 - Row) * width;
                byte* to = nv12 + (long)Row * evenWidth;
                for (int X = 0; X < evenWidth; X++)
                {
                    uint pixel = from[X];
                    int r = (int)(pixel & 255), g = (int)((pixel >> 8) & 255), b = (int)((pixel >> 16) & 255);
                    to[X] = (byte)((11966 * r + 40254 * g + 4064 * b + 1081344) >> 16);
                }
            }
            for (int Row = 0; Row < evenHeight / 2; Row++)
            {
                uint* upper = (uint*)rgba + (long)(height - 1 - Row * 2) * width;
                uint* lower = upper - width;
                byte* to = nv12 + (long)evenWidth * (evenHeight + Row);
                for (int X = 0; X < evenWidth; X += 2)
                {
                    uint one = upper[X], two = upper[X + 1], three = lower[X], four = lower[X + 1];
                    int r = (int)((one & 255) + (two & 255) + (three & 255) + (four & 255));
                    int g = (int)(((one >> 8) & 255) + ((two >> 8) & 255) + ((three >> 8) & 255) + ((four >> 8) & 255));
                    int b = (int)(((one >> 16) & 255) + ((two >> 16) & 255) + ((three >> 16) & 255) + ((four >> 16) & 255));
                    to[X] = (byte)((-6596 * r - 22189 * g + 28784 * b + 33685504) >> 18);
                    to[X + 1] = (byte)((28784 * r - 26145 * g - 2640 * b + 33685504) >> 18);
                }
            }
        }
    }
}

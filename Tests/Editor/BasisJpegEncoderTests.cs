using System;
using Basis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Basis.Tests.Camera
{
    public class BasisJpegEncoderTests
    {
        private static byte[] Picture(int width, int height, bool smooth)
        {
            var random = new System.Random(7);
            var rgba = new byte[width * height * 4];
            for (int Y = 0; Y < height; Y++)
            {
                for (int X = 0; X < width; X++)
                {
                    int at = (Y * width + X) * 4;
                    rgba[at] = smooth ? (byte)(X * 255 / width) : (byte)random.Next(256);
                    rgba[at + 1] = smooth ? (byte)(Y * 255 / height) : (byte)random.Next(256);
                    rgba[at + 2] = smooth ? (byte)90 : (byte)random.Next(256);
                    rgba[at + 3] = 255;
                }
            }
            return rgba;
        }

        private static Color32[] Decode(byte[] jpeg, int length, int width, int height)
        {
            var exact = new byte[length];
            Array.Copy(jpeg, exact, length);
            var texture = new Texture2D(2, 2);
            Assert.That(texture.LoadImage(exact), Is.True);
            Assert.That((texture.width, texture.height), Is.EqualTo((width, height)));
            Color32[] pixels = texture.GetPixels32();
            UnityEngine.Object.DestroyImmediate(texture);
            return pixels;
        }

        private static double Error(byte[] rgba, Color32[] decoded)
        {
            double sum = 0;
            for (int Index = 0; Index < decoded.Length; Index++)
            {
                int red = rgba[Index * 4] - decoded[Index].r, green = rgba[Index * 4 + 1] - decoded[Index].g, blue = rgba[Index * 4 + 2] - decoded[Index].b;
                sum += red * red + green * green + blue * blue;
            }
            return Math.Sqrt(sum / (decoded.Length * 3));
        }

        [TestCase(640, 360)]
        [TestCase(641, 363)]
        [TestCase(17, 9)]
        [TestCase(1, 1)]
        public void APicture_ComesBackTheRightWayUp(int width, int height)
        {
            byte[] rgba = Picture(width, height, true), jpeg = null;
            using var encoder = new BasisJpegEncoder(width, height, 95);
            int length = encoder.Encode(rgba, ref jpeg);
            Assert.That(Error(rgba, Decode(jpeg, length, width, height)), Is.LessThan(width < 32 ? 12.0 : 2.5));
        }

        [TestCase(30)]
        [TestCase(80)]
        [TestCase(90)]
        [TestCase(100)]
        public void Quality_MatchesTheEnginesEncoder(int quality)
        {
            byte[] rgba = Picture(320, 192, false), jpeg = null;
            using var encoder = new BasisJpegEncoder(320, 192, quality);
            int length = encoder.Encode(rgba, ref jpeg);
            byte[] engine = ImageConversion.EncodeArrayToJPG(rgba, GraphicsFormat.R8G8B8A8_SRGB, 320, 192, 0, quality);
            double own = Error(rgba, Decode(jpeg, length, 320, 192)), theirs = Error(rgba, Decode(engine, engine.Length, 320, 192));
            Assert.That(own, Is.LessThan(theirs * 1.03 + 0.5));
            Assert.That(length, Is.LessThan(engine.Length * 1.1));
        }

        [Test]
        public void ABufferThatIsTooSmall_IsReplaced_AndAGoodOneIsKept()
        {
            byte[] rgba = Picture(320, 192, false), jpeg = new byte[1];
            using var encoder = new BasisJpegEncoder(320, 192, 100);
            int length = encoder.Encode(rgba, ref jpeg);
            Assert.That(jpeg.Length, Is.GreaterThanOrEqualTo(length));
            byte[] kept = jpeg;
            Assert.That(encoder.Encode(rgba, ref jpeg), Is.EqualTo(length));
            Assert.That(jpeg, Is.SameAs(kept));
        }

        [Test]
        public void ASmallPictureOrADisposedEncoder_IsRefused()
        {
            byte[] jpeg = null;
            var encoder = new BasisJpegEncoder(32, 32, 90);
            Assert.Throws<ArgumentException>(() => encoder.Encode(new byte[16], ref jpeg));
            encoder.Dispose();
            encoder.Dispose();
            Assert.Throws<ObjectDisposedException>(() => encoder.Encode(new byte[32 * 32 * 4], ref jpeg));
        }
    }
}

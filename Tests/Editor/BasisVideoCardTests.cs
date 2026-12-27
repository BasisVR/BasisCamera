using System;
using System.IO;
using System.Threading;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Basis.Tests.Camera
{
    /// <summary>Turning a recorded video into the GIF an image card carries, and the JPEG decoder that does the reading.</summary>
    public class BasisVideoCardTests
    {
        private static byte[] Picture(int width, int height, int shift)
        {
            byte[] rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int at = (y * width + x) * 4;
                    rgba[at] = (byte)(127 + 110 * Math.Sin((x + shift) * 0.03));
                    rgba[at + 1] = (byte)(255 * y / height);
                    rgba[at + 2] = (byte)(127 + 100 * Math.Cos((x + y) * 0.02));
                    rgba[at + 3] = 255;
                }
            }
            return rgba;
        }

        [TestCase(1, 100)]
        [TestCase(2, 80)]
        [TestCase(4, 80)]
        [TestCase(8, 80)]
        [TestCase(8, 30)]
        public void Decoder_MatchesThePictureThatWasEncoded(int blockSize, int quality)
        {
            const int Width = 333, Height = 187;
            byte[] source = Picture(Width, Height, 0), decoded = null;
            byte[] jpeg = ImageConversion.EncodeArrayToJPG(source, GraphicsFormat.R8G8B8A8_SRGB, Width, Height, 0, quality);
            BasisReducedJpegDecoder decoder = new BasisReducedJpegDecoder();
            decoder.Decode(jpeg, jpeg.Length, blockSize, ref decoded);

            Assert.That(decoder.Width, Is.EqualTo(Width));
            Assert.That(decoder.Height, Is.EqualTo(Height));
            int wide = Width * blockSize / 8, high = Height * blockSize / 8, stride = BasisReducedJpegDecoder.Reduced(Width, blockSize), cell = 8 / blockSize;
            double error = 0;
            for (int y = 0; y < high; y++)
            {
                for (int x = 0; x < wide; x++)
                {
                    for (int channel = 0; channel < 3; channel++)
                    {
                        int sum = 0;
                        for (int row = 0; row < cell; row++)
                        {
                            for (int column = 0; column < cell; column++)
                            {
                                // The engine takes its rows bottom first.
                                sum += source[((Height - 1 - (y * cell + row)) * Width + x * cell + column) * 4 + channel];
                            }
                        }
                        error += Math.Abs(sum / (double)(cell * cell) - decoded[(y * stride + x) * 4 + channel]);
                    }
                }
            }
            Assert.That(error / (wide * high * 3), Is.LessThan(quality < 50 || blockSize == 1 ? 6.0 : 3.0));
        }

        [Test]
        public void Decoder_RefusesBrokenData()
        {
            byte[] jpeg = ImageConversion.EncodeArrayToJPG(Picture(64, 64, 0), GraphicsFormat.R8G8B8A8_SRGB, 64, 64, 0, 80), decoded = null;
            BasisReducedJpegDecoder decoder = new BasisReducedJpegDecoder();
            Assert.Throws<FormatException>(() => decoder.Decode(new byte[] { 1, 2, 3, 4 }, 4, 2, ref decoded));
            Assert.Throws<FormatException>(() => decoder.Decode(jpeg, 40, 2, ref decoded));
            System.Random random = new System.Random(7);
            for (int Round = 0; Round < 500; Round++)
            {
                byte[] broken = (byte[])jpeg.Clone();
                for (int Index = 0; Index < 6; Index++)
                {
                    broken[random.Next(broken.Length)] = (byte)random.Next(256);
                }
                // A header can claim any size, so keep the picture's own.
                Array.Copy(jpeg, broken, 180);
                try
                {
                    decoder.Decode(broken, broken.Length, 2, ref decoded);
                }
                catch (Exception e) when (e is FormatException || e is NotSupportedException)
                {
                }
            }
        }

        [Test]
        public void Video_BecomesAGifOfTheSameLength()
        {
            const int Width = 1920, Height = 1080, Frames = 45, Rate = 30;
            string path = Path.Combine(Path.GetTempPath(), $"BasisVideoCardTest_{Guid.NewGuid():N}.avi");
            BasisVideoRecorderSession session = new BasisVideoRecorderSession(Width, Height, 80, Rate, path);
            Assert.That(session.Start(), Is.True);
            try
            {
                for (int Index = 0; Index < Frames; Index++)
                {
                    using NativeArray<byte> frame = new NativeArray<byte>(Picture(Width, Height, Index * 8), Allocator.Temp);
                    session.TryAddFrame(frame, Index / (double)Rate);
                }
                session.CompleteAdding();
                Assert.That(SpinWait.SpinUntil(() => session.IsFinished, 60000), Is.True);

                BasisVideoCardJob job = new BasisVideoCardJob(path, Path.GetTempPath());
                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                job.Start();
                Assert.That(SpinWait.SpinUntil(() => job.IsFinished, 60000), Is.True);
                TestContext.WriteLine($"{watch.ElapsedMilliseconds} ms for {Frames / (double)Rate} s of 1080p, {job.Gif?.Length} bytes");

                Assert.That(job.Failure, Is.Null);
                Assert.That(job.Progress, Is.EqualTo(1f));
                Assert.That(System.Text.Encoding.ASCII.GetString(job.Gif, 0, 6), Is.EqualTo("GIF89a"));
                Assert.That(job.Gif[6] | job.Gif[7] << 8, Is.EqualTo(480));
                Assert.That(job.Gif[8] | job.Gif[9] << 8, Is.EqualTo(270));
                Assert.That(Directory.GetFiles(Path.GetTempPath(), "BasisVideoCard_*.gif"), Is.Empty);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void MissingVideo_FailsWithoutAGif()
        {
            BasisVideoCardJob job = new BasisVideoCardJob(Path.Combine(Path.GetTempPath(), "BasisNoSuchVideo.avi"), Path.GetTempPath());
            job.Start();
            Assert.That(SpinWait.SpinUntil(() => job.IsFinished, 10000), Is.True);
            Assert.That(job.Gif, Is.Null);
            Assert.That(job.Failure, Is.Not.Null);
        }
    }
}

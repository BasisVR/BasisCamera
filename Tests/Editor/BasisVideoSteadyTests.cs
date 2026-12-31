using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace Basis.Tests.Camera
{
    /// <summary>The even beat of a recording, its sound against the pictures' clock, and the headers of the newer codecs. None of it needs an encoder.</summary>
    public sealed class BasisVideoSteadyTests
    {
        [Test]
        public void APictureStandsOnTheBeatAndAGapIsCounted()
        {
            BasisSteadyPictures steady = default;
            double[] times = { 5.0, 5.0 + 1.3 / 60, 5.0 + 1.8 / 60, 5.0 + 6.1 / 60, 5.0 + 6.2 / 60, 5.0 + 7 / 60.0 };
            int[] missing = { 0, 0, 0, 3, -1, 0 };
            long[] beats = { 0, 1, 2, 6, 7, 7 };
            for (int Index = 0; Index < times.Length; Index++)
            {
                Assert.AreEqual(missing[Index], steady.Place(times[Index], 60, out long beat), "picture " + Index);
                Assert.AreEqual(beats[Index], beat, "picture " + Index);
            }
            Assert.AreEqual(5.1, steady.TimeOf(6, 60), 1e-9);
            Assert.AreEqual(5.1, steady.TimeOf(6, 60), 1e-9);
        }

        /// <summary>An encoder and a file that only note what they were given.</summary>
        private sealed class Notes : IBasisVideoBackend, IBasisPictureEncoder, IBasisVideoContainer
        {
            public readonly List<byte> Bright = new List<byte>();
            public readonly List<long> Times = new List<long>();
            public BasisEncodedPicture Encoded { get; set; }
            public BasisVideoCodec Codec => BasisVideoCodec.H264;
            public bool KeepsQuality => true;
            public bool PlaysUnfinished => true;
            public long FullAtBytes => long.MaxValue;

            public void Prepare() { }
            public IBasisPictureEncoder OpenEncoder(int width, int height, int frameRate, in BasisVideoEncoding encoding, ref int choice, out string reason)
            {
                reason = null;
                return this;
            }
            public IBasisVideoContainer OpenContainer(string path, BasisVideoCodec codec, byte[] firstPicture, int width, int height, int frameRate, int bitRate, int audioSampleRate, int audioChannels)
            {
                File.WriteAllBytes(path, new byte[1]);
                return this;
            }
            public void Encode(byte[] nv12, long time, long duration) => Encoded(new[] { nv12[0] }, time, duration);
            public void Drain() { }
            public void WriteVideo(ReadOnlySpan<byte> data, long time, long duration, bool key)
            {
                Bright.Add(data[0]);
                Times.Add(time);
            }
            public void WriteAudio(byte[] pcm, int bytes) { }
            public void Finish() { }
            public void Dispose() { }
        }

        [Test]
        public void AGapShowsTheLastPictureAgainInTheFile()
        {
            string folder = Path.Combine(Path.GetTempPath(), "BasisVideoSteadyTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                Notes notes = new Notes();
                BasisEncodedVideoSession session = new BasisEncodedVideoSession(notes, 32, 16, 90, 60, Path.Combine(folder, "clip.mkv"));
                Assert.IsTrue(session.Start());
                double[] times = { 5.0, 5.0 + 1.3 / 60, 5.0 + 1.8 / 60, 5.0 + 6.1 / 60, 5.0 + 7 / 60.0 };
                for (int Index = 0; Index < times.Length; Index++)
                {
                    Assert.IsTrue(session.TryRentFrameBuffer(out byte[] picture));
                    Array.Fill(picture, (byte)(Index * 10));
                    Assert.IsTrue(session.TrySubmitFrameBuffer(picture, times[Index]));
                    Assert.IsTrue(SpinWait.SpinUntil(() => session.FramesQueued == 0, 10000));
                }
                session.CompleteAdding();
                Assert.IsTrue(SpinWait.SpinUntil(() => session.IsFinished, 10000));
                Assert.IsNull(session.FailureMessage);
                CollectionAssert.AreEqual(Enumerable.Range(0, 8).Select(beat => (long)Math.Round(beat * 10000000.0 / 60)), notes.Times);
                byte[] seen = notes.Bright.ToArray();
                CollectionAssert.AreEqual(new[] { seen[0], seen[1], seen[2], seen[2], seen[2], seen[2], seen[6], seen[7] }, seen);
                Assert.AreEqual(5, seen.Distinct().Count());
                Assert.AreEqual(3, session.FramesRepeated);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestCase(24, 90)]
        [TestCase(48, 120)]
        [TestCase(60, 90)]
        [TestCase(60, 57)]
        public void AnHourKeepsItsLengthAtEveryRate(int rate, int gameRate)
        {
            BasisSteadyPictures steady = default;
            BasisStreamFramePacer pacer = default;
            var random = new Random(1);
            long last = -1;
            double now = 100.0, first = double.NaN;
            while (now < 3700.0)
            {
                double step = (0.7 + 0.6 * random.NextDouble()) / gameRate;
                now += step;
                if (!pacer.AllowThisFrame((float)step, rate, true, true) || steady.Place(now, rate, out long beat) < 0)
                {
                    continue;
                }
                if (double.IsNaN(first))
                {
                    first = now;
                }
                last = beat;
            }
            Assert.AreEqual(now - first, last / (double)rate, 0.1);
        }

        private static double Sound(double seconds, double speed, double standsFrom, double standsUntil)
        {
            const int rate = 48000;
            var buffer = new BasisRecordingAudioBuffer(rate);
            var bytes = new byte[1 << 20];
            long read = 0, given = 0;
            double lost = 0;
            buffer.Mark(100.0);
            for (double now = 1 / 60.0; now < seconds; now += 1 / 60.0)
            {
                if (now > standsFrom && now < standsUntil)
                {
                    lost += 1 / 60.0;
                    continue;
                }
                long blocks = (long)((now - lost) * rate * speed / 1024) * 1024;
                buffer.Write(new float[(blocks - given) * 2], 2);
                given = blocks;
                buffer.Mark(100.0 + now);
                read += buffer.Read(bytes);
            }
            return read / 4.0 / rate;
        }

        [TestCase(1.0)]
        [TestCase(1.0002)]
        [TestCase(0.9998)]
        public void SoundStaysWithThePicturesHoweverTheSoundCardRuns(double speed) => Assert.AreEqual(1199.99, Sound(1200, speed, 0, 0), 0.03);

        /// <summary>Sound comes in blocks, so what is there is always a little ahead or behind. That is no drift, and nothing is put in or left out for it.</summary>
        [Test]
        public void BlocksThatComeUnevenlyAreNoDrift()
        {
            const int rate = 48000;
            var buffer = new BasisRecordingAudioBuffer(rate);
            var bytes = new byte[1 << 20];
            long given = 0, most = 0;
            buffer.Mark(100.0);
            for (double now = 1 / 60.0; now < 120; now += 1 / 60.0)
            {
                long blocks = (long)(now * rate / 1024) * 1024;
                buffer.Write(new float[(blocks - given) * 2], 2);
                given = blocks;
                buffer.Mark(100.0 + now);
                buffer.Read(bytes);
                most = Math.Max(most, Math.Abs(buffer.Repaired));
            }
            Assert.AreEqual(0, most);
        }

        [Test]
        public void SoundLostWhileTheGameStoodStillIsSilence() => Assert.AreEqual(59.99, Sound(60, 1.0, 20, 23), 0.03);

        [Test]
        public void SilenceStandsWhereTheSoundIsMissing()
        {
            var buffer = new BasisRecordingAudioBuffer(1000);
            var loud = new float[200];
            Array.Fill(loud, 0.5f);
            buffer.Mark(10.0);
            buffer.Write(loud, 2);
            buffer.Mark(10.5);
            buffer.Write(loud, 2);
            var bytes = new byte[8000];
            Assert.AreEqual(600 * 4, buffer.Read(bytes));
            for (int Frame = 0; Frame < 600; Frame++)
            {
                Assert.AreEqual(Frame < 100 || Frame >= 500, BitConverter.ToInt16(bytes, Frame * 4) != 0, "frame " + Frame);
            }
        }

        [Test]
        public void TheNamedLevelsGetWorseInOrderOnEveryScale()
        {
            foreach ((BasisVideoCodec codec, int most) in new[] { (BasisVideoCodec.H264, 51), (BasisVideoCodec.Hevc, 51), (BasisVideoCodec.Av1, 63), (BasisVideoCodec.Av1, 255) })
            {
                int before = -1;
                foreach (BasisVideoQualityLevel level in Enum.GetValues(typeof(BasisVideoQualityLevel)))
                {
                    int number = BasisVideoEncoding.QuantizerFor(codec, BasisVideoEncoding.QuantizerOf(level), 0, most);
                    Assert.Greater(number, before);
                    before = number;
                }
            }
            Assert.AreEqual(16, BasisVideoEncoding.QuantizerFor(BasisVideoCodec.H264, 14, 16, 51));
        }

        [Test]
        public void AnHevcStreamGivesItsRecordAndItsUnits()
        {
            byte[] stream =
            {
                0, 0, 0, 1, 0x46, 1, 0x50, 0, 0, 0, 1, 0x40, 1, 0x0C, 0, 0, 0, 1,
                0x42, 0x01, 0x01, 0x01, 0x60, 0x00, 0x00, 0x03, 0x00, 0x90, 0x00, 0x00, 0x03, 0x00, 0x00, 0x03, 0x00, 0x7B, 0xA0, 0x03, 0xC0, 0x80, 0x11, 0x07, 0xCB, 0x96,
                0, 0, 0, 1, 0x44, 1, 0xC1, 0, 0, 1, 0x26, 1, 0xAF, 9
            };
            byte[] output = null;
            int length = BasisHevcStream.ToLengths(stream, ref output, out bool key);
            Assert.IsTrue(key);
            CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 4, 0x26, 1, 0xAF, 9 }, output.AsSpan(0, length).ToArray());
            byte[] record = BasisHevcStream.Configuration(stream);
            CollectionAssert.AreEqual(new byte[] { 1, 0x01, 0x60, 0, 0, 0, 0x90, 0, 0, 0, 0, 0, 0x7B }, record.AsSpan(0, 13).ToArray());
            CollectionAssert.AreEqual(new byte[] { 0xFD, 0xF8, 0xF8, 0, 0, 0x0F, 3 }, record.AsSpan(16, 7).ToArray());
            Assert.IsNull(BasisHevcStream.Configuration(new byte[] { 0, 0, 1, 0x26, 1, 0xAF, 9 }));
        }

        [Test]
        public void AnAv1StreamLosesItsSeparatorsAndPicturesAreToldApart()
        {
            byte[] output = null;
            int length = BasisAv1Stream.ToUnits(new byte[] { 0x12, 0, 0x32, 3, 0x10, 7, 8 }, ref output, out bool key);
            Assert.IsTrue(key);
            CollectionAssert.AreEqual(new byte[] { 0x32, 3, 0x10, 7, 8 }, output.AsSpan(0, length).ToArray());
            BasisAv1Stream.ToUnits(new byte[] { 0x12, 0, 0x30, 0x30, 7 }, ref output, out key);
            Assert.IsFalse(key);
            CollectionAssert.AreEqual(new byte[] { 0x32, 2, 0x30, 7 }, output.AsSpan(0, 4).ToArray());
            Assert.IsNull(BasisAv1Stream.Configuration(new byte[] { 0x32, 3, 0x10, 7, 8 }));
        }

        [TestCase(true, 200, true, 200, 60, BasisVideoCodec.Av1)]
        [TestCase(true, 68, true, 200, 60, BasisVideoCodec.Hevc)] // it writes AV1, only too slowly
        [TestCase(false, 0, true, 200, 60, BasisVideoCodec.Hevc)]
        [TestCase(false, 0, true, 58, 60, BasisVideoCodec.H264)]
        [TestCase(false, 0, true, 58, 30, BasisVideoCodec.Hevc)]
        [TestCase(false, 0, false, 0, 24, BasisVideoCodec.H264)]
        public void AutoTakesTheBestCodecTheCardIsFastEnoughFor(bool av1, double av1Speed, bool hevc, double hevcSpeed, int rate, BasisVideoCodec best)
        {
            Assert.That(BasisVideoFormats.Best(codec => codec == BasisVideoCodec.Av1 ? av1 : hevc, codec => codec == BasisVideoCodec.Av1 ? av1Speed : hevcSpeed, rate), Is.EqualTo(best));
        }

        [Test]
        public void ANumberIsTheLevelItStandsForOrOneOfItsOwn()
        {
            for (int Index = 0; Index < BasisVideoEncoding.Levels; Index++)
            {
                BasisVideoQualityLevel level = (BasisVideoQualityLevel)Index;
                Assert.That(BasisVideoEncoding.LevelOf(BasisVideoEncoding.QuantizerOf(level)), Is.EqualTo((BasisVideoQualityLevel?)level));
            }
            Assert.That(BasisVideoEncoding.LevelOf(21), Is.Null);
        }

        [TestCase(0f, 60, new[] { 24, 30, 48, 60, 90, 120 })]
        [TestCase(0f, 50, new[] { 24, 30, 48, 60, 90, 120, 50 })] // chosen in an older version
        [TestCase(72f, 60, new[] { 24, 30, 48, 60, 90, 120, 36, 72 })]
        [TestCase(90f, 60, new[] { 24, 30, 48, 60, 90, 120, 45 })]
        public void TheUsualFrameRatesKeepTheirPlaces(float headsetHz, int saved, int[] rates)
        {
            Assert.That(BasisVideoMenu.RatesFor(headsetHz, saved), Is.EqualTo(rates));
            Assert.That(BasisVideoMenu.IsEven(45, 90f) && BasisVideoMenu.IsEven(30, 89.9f) && !BasisVideoMenu.IsEven(60, 90f) && !BasisVideoMenu.IsEven(30, 0f), Is.True);
        }

        [Test]
        public void ARecordingTellsItsTimeAndHowLongTheDiskLasts()
        {
            Assert.That(BasisVideoMenu.Clock(3725), Is.EqualTo("01:02:05"));
            Assert.That(BasisVideoMenu.SizeName(3840), Is.EqualTo("2160p"));
            Assert.That(BasisVideoMenu.SizeName(1600), Is.Null);
            // 90 GB at 150 MB a minute.
            Assert.That(BasisVideoMenu.Lasts(BasisRecordingDisk.SecondsLeft(90000000000, 150f)), Is.EqualTo((true, 10)));
            Assert.That(BasisVideoMenu.Lasts(BasisRecordingDisk.SecondsLeft(9000000000, 150f)), Is.EqualTo((false, 60)));
            Assert.That(BasisRecordingDisk.SecondsLeft(-1, 150f), Is.LessThan(0));
        }
    }
}

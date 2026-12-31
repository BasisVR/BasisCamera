using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Basis;
using NUnit.Framework;

namespace Basis.Tests.Camera
{
    public class BasisVideoFormatTests
    {
        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "BasisVideoFormatTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(folder, true);

        private static int AviPictures(string path) => BitConverter.ToInt32(File.ReadAllBytes(path), 48);

        /// <summary>What one encoder of the made-up system does. It may keep some pictures inside before it gives any back.</summary>
        private sealed class Plan
        {
            public int FailsAtPicture = -1, Holds, WidestPicture = int.MaxValue;
            public bool GivesNothing;
        }

        /// <summary>Writes the brightness of every picture as one byte, or fails where a test wants it to.</summary>
        private sealed class FakeBackend : IBasisVideoBackend
        {
            public readonly List<Plan> Plans = new List<Plan>();
            public readonly List<int> Opened = new List<int>();
            public readonly List<FakeContainer> Files = new List<FakeContainer>();
            public bool Missing;

            public FakeBackend(params Plan[] plans)
            {
                Plans.AddRange(plans);
            }

            public void Prepare()
            {
                if (Missing) throw new DllNotFoundException("mfplat.dll");
            }

            public IBasisPictureEncoder OpenEncoder(int width, int height, int frameRate, in BasisVideoEncoding encoding, ref int choice, out string reason)
            {
                reason = "too large";
                for (; choice < Plans.Count; choice++)
                {
                    if (width > Plans[choice].WidestPicture) continue;
                    Opened.Add(choice);
                    return new FakeEncoder(Plans[choice]);
                }
                return null;
            }

            public IBasisVideoContainer OpenContainer(string path, BasisVideoCodec codec, byte[] firstPicture, int width, int height, int frameRate, int bitRate, int audioSampleRate, int audioChannels)
            {
                Files.Add(new FakeContainer(path));
                return Files[Files.Count - 1];
            }
        }

        private sealed class FakeEncoder : IBasisPictureEncoder
        {
            private readonly Plan plan;
            private readonly Queue<(byte Bright, long Time)> inside = new Queue<(byte, long)>();
            private int pictures;
            public BasisEncodedPicture Encoded { get; set; }
            public BasisVideoCodec Codec => BasisVideoCodec.H264;
            public bool KeepsQuality => true;

            public FakeEncoder(Plan plan)
            {
                this.plan = plan;
            }

            public void Encode(byte[] nv12, long time, long duration)
            {
                if (pictures++ == plan.FailsAtPicture) throw new InvalidOperationException("the driver went away");
                inside.Enqueue((nv12[0], time));
                Give(plan.Holds);
            }

            private void Give(int keep)
            {
                while (inside.Count > keep && !plan.GivesNothing)
                {
                    var one = inside.Dequeue();
                    Encoded(new[] { one.Bright }, one.Time, 0);
                }
            }

            public void Drain() => Give(0);
            public void Dispose()
            {
            }
        }

        private sealed class FakeContainer : IBasisVideoContainer
        {
            private readonly FileStream file;
            public readonly List<byte> Sound = new List<byte>();
            public bool Finished;
            public bool PlaysUnfinished => false;
            public long FullAtBytes => long.MaxValue;

            public FakeContainer(string path)
            {
                file = new FileStream(path, FileMode.Create);
            }

            public void WriteVideo(ReadOnlySpan<byte> data, long time, long duration, bool key) => file.Write(data);
            public void WriteAudio(byte[] pcm, int bytes) => Sound.AddRange(pcm.AsSpan(0, bytes).ToArray());
            public void Finish() => Finished = true;
            public void Dispose() => file.Dispose();
        }

        /// <summary>Every picture is a little brighter than the one before, so that a file tells which ones it holds.</summary>
        private BasisEncodedVideoSession Record(FakeBackend backend, int pictures, BasisRecordingAudioBuffer sound = null, BasisVideoPartNames names = null)
        {
            var session = new BasisEncodedVideoSession(backend, 32, 16, 90, 30, Path.Combine(folder, "clip.mp4"), sound, 5.0, names);
            Assert.IsTrue(session.Start());
            for (int Index = 0; Index < pictures; Index++)
            {
                var picture = new byte[32 * 16 * 4];
                Array.Fill(picture, (byte)(Index * 10));
                Assert.IsTrue(session.TrySubmitFrameBuffer(picture, 5.0 + Index / 30.0));
            }
            session.CompleteAdding();
            Assert.IsTrue(SpinWait.SpinUntil(() => session.IsFinished, 10000));
            Assert.IsNull(session.FailureMessage);
            return session;
        }

        /// <summary>Which pictures a file of the made-up system holds.</summary>
        private int[] Pictures(string file) => Array.ConvertAll(File.ReadAllBytes(Path.Combine(folder, file)), bright => (int)Math.Round((bright - 16) / 0.859 / 10));
        private string[] Files() => Array.ConvertAll(Directory.GetFiles(folder), path => Path.GetFileName(path));

        [Test]
        public void AGoodEncoder_WritesOneFile()
        {
            var backend = new FakeBackend(new Plan());
            BasisEncodedVideoSession session = Record(backend, 6);
            Assert.IsNull(session.SwitchedBecause);
            Assert.IsNull(session.MovedOnBecause);
            Assert.IsTrue(backend.Files[0].Finished);
            Assert.AreEqual(6, session.FramesEncoded);
            Assert.AreEqual(new[] { "clip.mp4" }, Files());
            Assert.AreEqual(new[] { 0, 1, 2, 3, 4, 5 }, Pictures("clip.mp4"));
        }

        [Test]
        public void WithoutTheSystemsParts_OrAnyEncoder_EverythingIsInOneAvi()
        {
            foreach (FakeBackend backend in new[] { new FakeBackend(new Plan()) { Missing = true }, new FakeBackend() })
            {
                BasisEncodedVideoSession session = Record(backend, 6);
                Assert.IsNotNull(session.SwitchedBecause);
                Assert.AreEqual(new[] { "clip.avi" }, Files());
                Assert.AreEqual(6, AviPictures(session.FinalPath));
                File.Delete(session.FinalPath);
            }
        }

        /// <summary>The graphics card's encoder opens and then gives nothing: that once made the whole video an AVI.</summary>
        [Test]
        public void AnEncoderThatFailsAtItsFirstPicture_IsFollowedByTheNext_InTheSameFile()
        {
            foreach (Plan broken in new[] { new Plan { FailsAtPicture = 0 }, new Plan { GivesNothing = true }, new Plan { FailsAtPicture = 3, Holds = 5 } })
            {
                var backend = new FakeBackend(broken, new Plan());
                BasisEncodedVideoSession session = Record(backend, 6);
                Assert.IsNull(session.SwitchedBecause);
                Assert.IsNotNull(session.MovedOnBecause);
                Assert.IsNull(session.MovedOnTo);
                Assert.AreEqual(new[] { 0, 1 }, backend.Opened.ToArray());
                Assert.AreEqual(new[] { "clip.mp4" }, Files());
                Assert.AreEqual(new[] { 0, 1, 2, 3, 4, 5 }, Pictures("clip.mp4"));
                File.Delete(session.FinalPath);
            }
        }

        [Test]
        public void AnEncoderThatStopsOnTheWay_LosesNoPicture_AndTheNextPartGoesOn()
        {
            var backend = new FakeBackend(new Plan { FailsAtPicture = 6, Holds = 3 }, new Plan { Holds = 2 });
            BasisEncodedVideoSession session = Record(backend, 10);
            Assert.IsNull(session.SwitchedBecause);
            Assert.AreEqual("the driver went away", session.MovedOnBecause);
            Assert.AreEqual("clip_part002.mp4", Path.GetFileName(session.MovedOnTo));
            Assert.AreEqual("clip.mp4", Path.GetFileName(session.FinalPath));
            Assert.AreEqual(new[] { 0, 1, 2 }, Pictures("clip.mp4"));
            Assert.AreEqual(new[] { 3, 4, 5, 6, 7, 8, 9 }, Pictures("clip_part002.mp4"));
            Assert.AreEqual(2, Files().Length);
            Assert.AreEqual(10, session.FramesEncoded);
        }

        /// <summary>One that ran for a second gets another chance; the best encoder is not given up for one fault.</summary>
        [Test]
        public void AnEncoderThatRanWell_IsAskedAgainFirst()
        {
            var backend = new FakeBackend(new Plan { FailsAtPicture = 30 }, new Plan());
            BasisEncodedVideoSession session = Record(backend, 40);
            Assert.AreEqual(new[] { 0, 0 }, backend.Opened.ToArray());
            Assert.AreEqual(30, Pictures("clip.mp4").Length);
            Assert.AreEqual(10, Pictures("clip_part002.mp4").Length);
            Assert.IsNull(session.SwitchedBecause);
        }

        /// <summary>One that fails again and again does not cut the recording into many short files.</summary>
        [Test]
        public void AnEncoderThatKeepsFailing_GetsOneMoreChance()
        {
            var backend = new FakeBackend(new Plan { FailsAtPicture = 30 }, new Plan());
            BasisEncodedVideoSession session = Record(backend, 200);
            Assert.AreEqual(new[] { 0, 0, 1 }, backend.Opened.ToArray());
            Assert.AreEqual(new[] { 30, 30, 140 }, new[] { Pictures("clip.mp4").Length, Pictures("clip_part002.mp4").Length, Pictures("clip_part003.mp4").Length });
            Assert.IsNull(session.SwitchedBecause);
        }

        [Test]
        public void WhenEveryEncoderStops_TheAviHoldsTheRest_WithWhatWasStillInside()
        {
            BasisEncodedVideoSession session = Record(new FakeBackend(new Plan { FailsAtPicture = 6, Holds = 3 }, new Plan { FailsAtPicture = 0 }), 10);
            Assert.AreEqual("the driver went away", session.SwitchedBecause);
            Assert.AreEqual(new[] { 0, 1, 2 }, Pictures("clip.mp4"));
            Assert.AreEqual(7, AviPictures(Path.Combine(folder, "clip_rest.avi")));
            Assert.AreEqual(10, session.FramesEncoded);
        }

        [Test]
        public void ASizeNoEncoderTakes_BecomesTheLargestOneThatWorks()
        {
            BasisEncodedVideoSession session = Record(new FakeBackend(new Plan { WidestPicture = 25 }), 3);
            Assert.AreEqual((24, 12), (session.EncodedWidth, session.EncodedHeight));
            Assert.IsNull(session.SwitchedBecause);
            Assert.AreEqual(new[] { 0, 1, 2 }, Pictures("clip.mp4"));
        }

        /// <summary>The next part begins with pictures whose sound is in the part before: silence stands there, and what follows is in step.</summary>
        [Test]
        public void TheSoundOfTheNextPart_StaysInStep()
        {
            const int rate = 3000, bytesAPicture = rate / 30 * 4;
            var sound = new BasisRecordingAudioBuffer(rate);
            var loud = new float[rate * 2 * 10 / 30];
            Array.Fill(loud, 0.5f);
            sound.Write(loud, 2);
            var backend = new FakeBackend(new Plan { FailsAtPicture = 6, Holds = 3 }, new Plan());
            Record(backend, 10, sound);
            Assert.AreEqual(10 * bytesAPicture, backend.Files[0].Sound.Count);
            Assert.AreEqual(7 * bytesAPicture, backend.Files[1].Sound.Count);
            Assert.IsTrue(backend.Files[1].Sound.TrueForAll(value => value == 0));
        }

        [Test]
        public void TheFilesOfARecording_AreNumberedInTheOrderTheyBegin()
        {
            var single = new BasisVideoPartNames("clip", ".mkv", false);
            Assert.AreEqual(new[] { "clip.mkv", "clip_part002.mkv", "clip_part003.mkv" }, new[] { single.Next(), single.Next(), single.Next() });
            Assert.AreEqual("clip_part001.mkv", new BasisVideoPartNames("clip", ".mkv", true).Next());
        }

        /// <summary>A clip's encoder is opened ahead: it gets its file and the beginning of its sound later, and leaves nothing when no clip comes.</summary>
        [Test]
        public void ASessionOpenedAhead_WaitsForItsFile_AndLeavesNoneWithoutAClip()
        {
            var names = new BasisVideoPartNames(Path.Combine(folder, "run"), ".mp4", true);
            var unused = new BasisEncodedVideoSession(new FakeBackend(new Plan()), 32, 16, 90, 30, string.Empty, null, 0, names);
            Assert.IsTrue(unused.Start());
            Assert.IsTrue(SpinWait.SpinUntil(() => unused.IsReady, 10000));
            unused.CompleteAdding();
            Assert.IsTrue(SpinWait.SpinUntil(() => unused.IsFinished, 10000));
            Assert.IsTrue(Files().Length == 0);

            var used = new BasisEncodedVideoSession(new FakeBackend(new Plan()), 32, 16, 90, 30, string.Empty, null, 0, names);
            Assert.IsTrue(used.Start());
            Assert.IsTrue(SpinWait.SpinUntil(() => used.IsReady, 10000));
            used.Begin(names.Next(), 5.0);
            Assert.IsTrue(used.TrySubmitFrameBuffer(new byte[32 * 16 * 4], 5.0));
            used.CompleteAdding();
            Assert.IsTrue(SpinWait.SpinUntil(() => used.IsFinished, 10000));
            Assert.AreEqual(new[] { "run_part001.mp4" }, Files());
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WithoutAnyEncoder_ASessionOpenedAhead_WaitsForItsFileToo(bool clipComes)
        {
            var session = new BasisEncodedVideoSession(new FakeBackend { Missing = true }, 32, 16, 90, 30, string.Empty);
            Assert.IsTrue(session.Start());
            Assert.IsTrue(SpinWait.SpinUntil(() => session.IsReady, 10000));
            Thread.Sleep(50);
            Assert.IsTrue(!session.IsFinished);
            if (clipComes)
            {
                session.Begin(Path.Combine(folder, "run.mp4"), 5.0);
                Assert.IsTrue(session.TrySubmitFrameBuffer(new byte[32 * 16 * 4], 5.0));
            }
            session.CompleteAdding();
            Assert.IsTrue(SpinWait.SpinUntil(() => session.IsFinished, 10000));
            Assert.AreEqual(clipComes ? new[] { "run.avi" } : new string[0], Files());
        }

        [Test]
        public void ASmallerPicture_AndOneMadeBackFromVideo_KeepTheirColours()
        {
            var rgba = new byte[32 * 16 * 4];
            for (int Pixel = 0; Pixel < 32 * 16; Pixel++)
            {
                bool upper = Pixel < 32 * 8;
                rgba[Pixel * 4] = (byte)(upper ? 200 : 40);
                rgba[Pixel * 4 + 1] = 90;
                rgba[Pixel * 4 + 2] = (byte)(upper ? 30 : 160);
                rgba[Pixel * 4 + 3] = 255;
            }
            var small = new byte[24 * 12 * 4];
            BasisNv12Converter.Shrink(rgba, 32, 16, small, 24, 12);
            var nv12 = new byte[24 * 12 * 3 / 2];
            BasisNv12Converter.FromRgba(small, 24, 12, nv12, 24, 12);
            var back = new byte[32 * 16 * 4];
            BasisNv12Converter.ToRgba(nv12, 24, 12, back, 32, 16);
            foreach (int Pixel in new[] { 0, 31, 32 * 5 + 9, 32 * 11 + 4, 32 * 16 - 1 })
            {
                for (int Channel = 0; Channel < 4; Channel++)
                {
                    Assert.IsTrue(Math.Abs(rgba[Pixel * 4 + Channel] - back[Pixel * 4 + Channel]) <= 3);
                }
            }
        }

        [Test]
        public void AnH264Stream_LosesItsStartCodes_AndGivesItsParameters()
        {
            byte[] stream = { 0, 0, 0, 1, 9, 16, 0, 0, 0, 1, 0x67, 100, 0, 40, 1, 0, 0, 1, 0x68, 7, 8, 0, 0, 1, 0x65, 1, 2, 3 };
            byte[] output = null;
            int length = BasisH264Stream.ToLengths(stream, ref output, out bool key);
            Assert.That(key, Is.True);
            Assert.That(output.AsSpan(0, length).ToArray(), Is.EqualTo(new byte[] { 0, 0, 0, 4, 0x65, 1, 2, 3 }));
            byte[] record = BasisH264Stream.Configuration(stream);
            Assert.That(record[1], Is.EqualTo(100));
            Assert.That(record.AsSpan(8, 5).ToArray(), Is.EqualTo(new byte[] { 0x67, 100, 0, 40, 1 }));
            Assert.That(BasisH264Stream.Configuration(new byte[] { 0, 0, 1, 0x65, 1 }), Is.Null);
        }

        [Test]
        public void ColoursOfAVideoPicture_AreRight()
        {
            byte[] white = new byte[16], nv12 = new byte[6];
            Array.Fill(white, (byte)255);
            BasisNv12Converter.FromRgba(white, 2, 2, nv12, 2, 2);
            Assert.That(nv12, Is.EqualTo(new byte[] { 235, 235, 235, 235, 128, 128 }).Within(1));
            byte[] red = { 255, 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255 };
            BasisNv12Converter.FromRgba(red, 2, 2, nv12, 2, 2);
            Assert.That(nv12, Is.EqualTo(new byte[] { 63, 63, 63, 63, 102, 240 }).Within(1));
        }

#if UNITY_EDITOR_WIN
        private sealed class PoorSystem : BasisWindowsMedia.ISystem
        {
            public string WithoutLibrary, WithoutFunction;
            public IntPtr Open(string library) => library == WithoutLibrary ? IntPtr.Zero : new IntPtr(1);
            public IntPtr Find(IntPtr library, string function) => function == WithoutFunction ? IntPtr.Zero : new IntPtr(1);
        }

        [Test]
        public void AMissingLibraryOrFunction_IsNamed_AndNothingIsCalled()
        {
            Assert.That(BasisWindowsMedia.Load(new PoorSystem { WithoutLibrary = "mfplat.dll" }), Is.EqualTo("mfplat.dll"));
            Assert.That(BasisWindowsMedia.Load(new PoorSystem { WithoutLibrary = "mfreadwrite.dll" }), Is.EqualTo("mfreadwrite.dll"));
            Assert.That(BasisWindowsMedia.Load(new PoorSystem { WithoutFunction = "MFTEnumEx" }), Is.EqualTo("MFTEnumEx"));
        }

        /// <summary>An encoder may answer yes to a quality and keep its own. One that says it keeps the quality must write more for a better one.</summary>
        [Test]
        public void WindowsOwnEncoder_FollowsTheQualityItWasGiven([Values(BasisVideoCodec.H264, BasisVideoCodec.Hevc, BasisVideoCodec.Av1)] BasisVideoCodec codec)
        {
            IBasisVideoBackend backend = BasisVideoFormats.Backend(BasisVideoFormat.Mkv);
            try
            {
                backend.Prepare();
            }
            catch (System.Exception e)
            {
                Assert.Ignore(e.Message);
            }
            byte[] picture = new byte[640 * 360 * 3 / 2];
            new System.Random(1).NextBytes(picture);
            long[] bytes = new long[2];
            BasisVideoQualityLevel[] levels = { BasisVideoQualityLevel.Maximum, BasisVideoQualityLevel.SmallerFiles };
            for (int Index = 0; Index < levels.Length; Index++)
            {
                BasisVideoEncoding encoding = BasisVideoEncoding.Usual;
                encoding.Codec = codec;
                encoding.Control = BasisVideoRateControl.Quality;
                encoding.Quantizer = BasisVideoEncoding.QuantizerOf(levels[Index]);
                encoding.BitRate = 8000000;
                int choice = 0, at = Index;
                using (IBasisPictureEncoder encoder = backend.OpenEncoder(640, 360, 30, encoding, ref choice, out string _))
                {
                    if (encoder == null || !encoder.KeepsQuality)
                    {
                        Assert.Ignore("No encoder here keeps a quality.");
                    }
                    encoder.Encoded = (data, time, length) => bytes[at] += data.Length;
                    for (int Frame = 0; Frame < 20; Frame++)
                    {
                        encoder.Encode(picture, Frame * 333333L, 333333L);
                    }
                    encoder.Drain();
                }
            }
            Assert.That(bytes[0], Is.GreaterThan(bytes[1] * 1.2));
        }

        [Test]
        public void WindowsOwnEncoder_WritesBothFormats([Values(BasisVideoFormat.Mp4, BasisVideoFormat.Mkv)] BasisVideoFormat format)
        {
            BasisVideoFormatState state = BasisVideoFormatState.Unknown;
            SpinWait.SpinUntil(() => (state = BasisVideoFormats.Check(format, 640, 360, 30)) != BasisVideoFormatState.Unknown, 30000);
            if (state == BasisVideoFormatState.NoSystemParts || state == BasisVideoFormatState.NoEncoder) Assert.Ignore($"This computer has no encoder: {state}.");
            Assert.That(state, Is.EqualTo(BasisVideoFormatState.Good));
        }
#endif
    }
}

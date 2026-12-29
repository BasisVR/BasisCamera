using System;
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

        /// <summary>Writes any bytes as pictures, or fails where a test wants it to.</summary>
        private sealed class FakeBackend : IBasisVideoBackend, IBasisPictureEncoder, IBasisVideoContainer
        {
            public string RefusesWith;
            public int FailsAtPicture = -1;
            public bool Missing, Finished;
            private int pictures;
            private FileStream file;
            public BasisEncodedPicture Encoded { get; set; }
            public bool PlaysUnfinished => false;
            public long FullAtBytes => long.MaxValue;
            public void Prepare()
            {
                if (Missing) throw new DllNotFoundException("mfplat.dll");
            }
            public IBasisPictureEncoder OpenEncoder(int width, int height, int frameRate, int bitRate, out string reason)
            {
                reason = RefusesWith;
                return RefusesWith == null ? this : null;
            }
            public IBasisVideoContainer OpenContainer(string path, byte[] firstPicture, int width, int height, int frameRate, int bitRate, int audioSampleRate, int audioChannels)
            {
                file = new FileStream(path, FileMode.Create);
                return this;
            }
            public void Encode(byte[] nv12, long time, long duration)
            {
                if (pictures++ == FailsAtPicture) throw new InvalidOperationException("the driver went away");
                Encoded(new byte[] { 1, 2, 3 }, time, duration);
            }
            public void Drain() { }
            public void WriteVideo(ReadOnlySpan<byte> data, long time, long duration, bool key) => file.Write(data);
            public void WriteAudio(byte[] pcm, int bytes) { }
            public void Finish() => Finished = true;
            public void Dispose() => file?.Dispose();
        }

        private BasisEncodedVideoSession Record(FakeBackend backend, int pictures)
        {
            var session = new BasisEncodedVideoSession(backend, 32, 16, 90, 30, Path.Combine(folder, "clip.mp4"));
            Assert.That(session.Start(), Is.True);
            for (int Index = 0; Index < pictures; Index++)
            {
                Assert.That(session.TryRentFrameBuffer(out byte[] picture), Is.True);
                Assert.That(session.TrySubmitFrameBuffer(picture, 5.0 + Index / 30.0), Is.True);
                Thread.Sleep(5);
            }
            session.CompleteAdding();
            Assert.That(SpinWait.SpinUntil(() => session.IsFinished, 10000), Is.True);
            return session;
        }

        private static int AviPictures(string path) => BitConverter.ToInt32(File.ReadAllBytes(path), 48);

        [Test]
        public void AGoodEncoder_WritesOneFile()
        {
            var backend = new FakeBackend();
            BasisEncodedVideoSession session = Record(backend, 6);
            Assert.That(session.FailureMessage, Is.Null);
            Assert.That(session.SwitchedBecause, Is.Null);
            Assert.That(backend.Finished, Is.True);
            Assert.That(session.FramesEncoded, Is.EqualTo(6));
            Assert.That(Directory.GetFiles(folder).Length, Is.EqualTo(1));
        }

        [Test]
        public void WithoutTheSystemsParts_OrAnEncoder_EverythingIsInTheAvi()
        {
            foreach (FakeBackend backend in new[] { new FakeBackend { Missing = true }, new FakeBackend { RefusesWith = "too large" } })
            {
                BasisEncodedVideoSession session = Record(backend, 6);
                Assert.That(session.FailureMessage, Is.Null);
                Assert.That(session.SwitchedBecause, Is.Not.Null);
                Assert.That(session.FinalPath, Does.EndWith(".avi"));
                Assert.That(AviPictures(session.FinalPath), Is.EqualTo(6));
                Assert.That(Directory.GetFiles(folder).Length, Is.EqualTo(1));
                File.Delete(session.FinalPath);
            }
        }

        [Test]
        public void AnEncoderThatStops_KeepsWhatIsThere_AndTheRestIsAnAvi()
        {
            var backend = new FakeBackend { FailsAtPicture = 4 };
            BasisEncodedVideoSession session = Record(backend, 10);
            Assert.That(session.FailureMessage, Is.Null);
            Assert.That(session.SwitchedBecause, Is.EqualTo("the driver went away"));
            Assert.That(backend.Finished, Is.True);
            Assert.That(File.Exists(Path.Combine(folder, "clip.mp4")), Is.True);
            Assert.That(AviPictures(Path.Combine(folder, "clip_rest.avi")), Is.EqualTo(6));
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

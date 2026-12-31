using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using Unity.Scripting.LifecycleManagement;

namespace Basis
{
    /// <summary>What a video is saved as. Numbered as saved.</summary>
    public enum BasisVideoFormat
    {
        Avi = 0,
        Mp4 = 1,
        Mkv = 2
    }

    public enum BasisVideoFormatState
    {
        /// <summary>Being tried right now.</summary>
        Unknown,
        Good,
        /// <summary>The system has no media features, or a part of them is missing.</summary>
        NoSystemParts,
        NoEncoder,
        /// <summary>There is an encoder, but not for this size and rate.</summary>
        Refused
    }

    /// <summary>
    /// Which formats this computer can write. AVI needs nothing. The others use the encoder of the operating system, so each is tried once for every
    /// size and rate, with a few pictures and on a thread of its own, and the answer is kept until
    /// somebody asks again.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class BasisVideoFormats
    {
        private readonly struct Key : IEquatable<Key>
        {
            private readonly int format, codec, width, height, rate;
            public Key(BasisVideoFormat format, BasisVideoCodec codec, int width, int height, int rate)
            {
                this.format = (int)format;
                this.codec = (int)codec;
                this.width = width;
                this.height = height;
                this.rate = rate;
            }
            public bool Equals(Key other) => format == other.format && codec == other.codec && width == other.width && height == other.height && rate == other.rate;
            public override bool Equals(object other) => other is Key key && Equals(key);
            public override int GetHashCode() => HashCode.Combine(format, codec, width, height, rate);
        }

        public static readonly string[] NameKeys = { "camera.video.format.avi", "camera.video.format.mp4", "camera.video.format.mkv" };

        /// <summary>What a try said, and the size it wrote: the one asked for, or the largest one an encoder takes.</summary>
        private sealed class Answer
        {
            public readonly BasisVideoFormatState State;
            public readonly int Width, Height;
            public readonly BasisVideoCodec Codec;
            public Answer(BasisVideoFormatState state, int width, int height, BasisVideoCodec codec = BasisVideoCodec.Auto)
            {
                Codec = codec;
                State = state;
                Width = width;
                Height = height;
            }
        }

        private static readonly ConcurrentDictionary<Key, Answer> known = new ConcurrentDictionary<Key, Answer>();
        private static readonly object oneAtATime = new object();
        private static int onCard;
        private static int trials;

        /// <summary>Whether what writes this codec is part of the graphics card. Known once a try with it is over.</summary>
        public static bool OnGraphicsCard(BasisVideoCodec codec) => (Volatile.Read(ref onCard) & 1 << (int)codec) != 0;

        /// <summary>Whether this platform has anything besides AVI at all.</summary>
        public static bool HasChoice
        {
            get
            {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                return true;
#else
                return false;
#endif
            }
        }

        public static BasisVideoFormat Sanitize(int value) => value >= 0 && value < NameKeys.Length ? (BasisVideoFormat)value : BasisVideoFormat.Avi;
        public static string Extension(BasisVideoFormat format) => format == BasisVideoFormat.Mp4 ? ".mp4" : format == BasisVideoFormat.Mkv ? ".mkv" : ".avi";

        /// <summary>The kept answer. Asks in the background when there is none yet.</summary>
        public static BasisVideoFormatState Check(BasisVideoFormat format, int width, int height, int frameRate, BasisVideoCodec codec = BasisVideoCodec.H264)
        {
            if (format == BasisVideoFormat.Avi) return BasisVideoFormatState.Good;
            if (!HasChoice) return BasisVideoFormatState.NoSystemParts;
            Key key = KeyOf(format, width, height, frameRate, codec);
            if (known.TryGetValue(key, out Answer answer)) return answer.State;
            known[key] = new Answer(BasisVideoFormatState.Unknown, width, height);
            int rate = RateOf(frameRate);
            new Thread(() =>
            {
                lock (oneAtATime)
                {
                    // Both hold the same pictures. What is left of MKV is our own and works everywhere.
                    bool tried = format == BasisVideoFormat.Mkv & codec == BasisVideoCodec.H264 & known.TryGetValue(KeyOf(BasisVideoFormat.Mp4, width, height, rate, codec), out Answer other) && other.State == BasisVideoFormatState.Good;
                    known[key] = tried ? other : Try(format, width, height, rate, codec);
                }
            }) { IsBackground = true, Name = "BasisVideoTrial" }.Start();
            return BasisVideoFormatState.Unknown;
        }

        private static int RateOf(int frameRate) => frameRate <= 30 ? 30 : frameRate <= 60 ? 60 : 120;
        private static Key KeyOf(BasisVideoFormat format, int width, int height, int frameRate, BasisVideoCodec codec = BasisVideoCodec.H264) => new Key(format, format == BasisVideoFormat.Mp4 ? BasisVideoCodec.H264 : codec, width, height, RateOf(frameRate));

        /// <summary>
        /// What a wish for a codec comes out as in an MKV here: the wish itself, or what is used in its place. <see cref="BasisVideoCodec.Auto"/>
        /// while it is not known; <see cref="Check"/> asks.
        /// </summary>
        public static BasisVideoCodec CodecOf(BasisVideoCodec wanted, int width, int height, int frameRate) =>
            known.TryGetValue(KeyOf(BasisVideoFormat.Mkv, width, height, frameRate, wanted), out Answer answer) && answer.State == BasisVideoFormatState.Good ? answer.Codec : BasisVideoCodec.Auto;

        /// <summary>
        /// What a video is recorded as. Only a system without any encoder makes the wish an AVI: a recording asks every encoder itself, and one that
        /// failed in a try may work now.
        /// </summary>
        public static BasisVideoFormat Usable(BasisVideoFormat wanted, int width, int height, int frameRate, BasisVideoCodec codec = BasisVideoCodec.H264)
        {
            if (!HasChoice) return BasisVideoFormat.Avi;
            BasisVideoFormatState state = known.TryGetValue(KeyOf(wanted, width, height, frameRate, codec), out Answer answer) ? answer.State : BasisVideoFormatState.Unknown;
            return state == BasisVideoFormatState.NoSystemParts || state == BasisVideoFormatState.NoEncoder ? BasisVideoFormat.Avi : wanted;
        }

        /// <summary>Makes the size the largest one an encoder takes, where a try found that to be smaller. True when it did.</summary>
        public static bool Fit(BasisVideoFormat format, int frameRate, ref int width, ref int height, BasisVideoCodec codec = BasisVideoCodec.H264)
        {
            if (!known.TryGetValue(KeyOf(format, width, height, frameRate, codec), out Answer answer) || answer.State != BasisVideoFormatState.Good || answer.Width == width && answer.Height == height) return false;
            width = answer.Width;
            height = answer.Height;
            return true;
        }

        /// <summary>A recording in this format came out well, whatever a try had said.</summary>
        public static void Worked(BasisVideoFormat format, int width, int height, int frameRate, BasisVideoCodec codec = BasisVideoCodec.H264, BasisVideoCodec written = BasisVideoCodec.H264)
        {
            Key key = KeyOf(format, width, height, frameRate, codec);
            if (known.TryGetValue(key, out Answer answer) && answer.State == BasisVideoFormatState.Refused) known[key] = new Answer(BasisVideoFormatState.Good, width, height, written);
        }

        /// <summary>Lets every refused format be tried again. An encoder may have been busy.</summary>
        public static void AskAgain()
        {
            foreach (var each in known)
            {
                if (each.Value.State == BasisVideoFormatState.Refused) known.TryRemove(each.Key, out _);
            }
        }

        public static IBasisVideoBackend Backend(BasisVideoFormat format)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (format != BasisVideoFormat.Avi) return new BasisWindowsVideoBackend(format == BasisVideoFormat.Mp4);
#endif
            return null;
        }

        private static Answer Try(BasisVideoFormat format, int width, int height, int frameRate, BasisVideoCodec codec)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                if (!BasisWindowsMedia.TryLoad(out string missing))
                {
                    BasisDebug.LogWarning($"Only AVI videos on this computer: Windows' media features have no {missing}.", BasisDebug.LogTag.Camera);
                    return new Answer(BasisVideoFormatState.NoSystemParts, width, height);
                }
                if (!BasisWindowsMedia.HasTransform(BasisWindowsMedia.VideoEncoders, BasisWindowsMedia.Video, BasisWindowsMedia.H264) ||
                    format == BasisVideoFormat.Mp4 && !BasisWindowsMedia.HasTransform(BasisWindowsMedia.AudioEncoders, BasisWindowsMedia.Audio, BasisWindowsMedia.Aac))
                {
                    return new Answer(BasisVideoFormatState.NoEncoder, width, height);
                }
            }
            catch (Exception e)
            {
                BasisDebug.LogWarning($"Only AVI videos on this computer: {e.Message}", BasisDebug.LogTag.Camera);
                return new Answer(BasisVideoFormatState.NoSystemParts, width, height);
            }
            if (codec == BasisVideoCodec.Auto)
            {
                codec = Best(each => Writes(each, width, height, frameRate), each => BasisWindowsVideoEncoder.PicturesASecond(each, width, height, frameRate, Wish(each)), frameRate);
            }
#endif
            int fitWidth = width, fitHeight = height;
            string problem = Record(Backend(format), format, ref fitWidth, ref fitHeight, frameRate, ref codec);
            for (int Again = 0; problem == BasisMediaException.NoAnswer && Again < 2; Again++)
            {
                problem = Record(Backend(format), format, ref fitWidth, ref fitHeight, frameRate, ref codec);
            }
            if (problem == null)
            {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                if (BasisWindowsVideoEncoder.HasHardware(codec))
                {
                    int now = Volatile.Read(ref onCard), before;
                    do
                    {
                        before = now;
                        now = Interlocked.CompareExchange(ref onCard, before | 1 << (int)codec, before);
                    }
                    while (now != before);
                }
#endif
                return new Answer(BasisVideoFormatState.Good, fitWidth, fitHeight, codec);
            }
            BasisDebug.LogWarning($"No {format} videos at {width}x{height} and {frameRate} pictures a second: {problem}", BasisDebug.LogTag.Camera);
            return new Answer(BasisVideoFormatState.Refused, width, height);
        }

        /// <summary>
        /// What Auto stands for: the first of AV1 and HEVC that this computer writes and that is quicker than the recording needs, else H.264, which
        /// every encoder gets through fastest.
        /// </summary>
        public static BasisVideoCodec Best(Func<BasisVideoCodec, bool> writes, Func<BasisVideoCodec, double> picturesASecond, int frameRate)
        {
            foreach (BasisVideoCodec each in new[] { BasisVideoCodec.Av1, BasisVideoCodec.Hevc })
            {
                if (writes(each) && picturesASecond(each) >= frameRate * RoomToSpare)
                {
                    return each;
                }
            }
            return BasisVideoCodec.H264;
        }

        /// <summary>An encoder shares its card with a game, and what it was tried with is lighter than some scenes.</summary>
        internal const double RoomToSpare = 1.15;

        private static bool Writes(BasisVideoCodec codec, int width, int height, int frameRate)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (!BasisWindowsVideoEncoder.HasHardware(codec))
            {
                return false;
            }
#endif
            int fitWidth = width, fitHeight = height;
            BasisVideoCodec written = codec;
            return Record(Backend(BasisVideoFormat.Mkv), BasisVideoFormat.Mkv, ref fitWidth, ref fitHeight, frameRate, ref written) == null && written == codec && fitWidth == width && fitHeight == height;
        }

        private static BasisVideoEncoding Wish(BasisVideoCodec codec)
        {
            BasisVideoEncoding wish = BasisVideoEncoding.Usual;
            (wish.Codec, wish.Control, wish.Quantizer) = (codec, BasisVideoRateControl.Quality, BasisVideoEncoding.UsualQuantizer);
            (wish.Care, wish.BitRate) = (BasisVideoEncoding.CareOf(BasisVideoPreset.Quality), 20000000);
            return wish;
        }

        /// <summary>A few black pictures with silence, in the temporary folder. Null when the file came out, with the size that is in it.</summary>
        internal static string Record(IBasisVideoBackend backend, BasisVideoFormat format, ref int width, ref int height, int frameRate, ref BasisVideoCodec codec)
        {
            string path = Path.Combine(Path.GetTempPath(), $"BasisVideoTrial_{System.Diagnostics.Process.GetCurrentProcess().Id}_{Environment.TickCount}_{Interlocked.Increment(ref trials)}{Extension(format)}");
            string written = null, more = null;
            try
            {
                var audio = new BasisRecordingAudioBuffer(48000, 1f);
                audio.Write(new float[9600], 2);
                var session = new BasisEncodedVideoSession(backend, width, height, 30, frameRate, path, audio, encoding: Wish(codec));
                if (!session.Start()) return session.FailureMessage;
                for (int Index = 0; Index < 6; Index++)
                {
                    if (session.TryRentFrameBuffer(out byte[] picture)) session.TrySubmitFrameBuffer(picture, Index / (double)frameRate);
                }
                session.CompleteAdding();
                // No limit: on a busy computer this takes a while, and an answer made up early would be kept.
                while (!session.IsFinished)
                {
                    Thread.Sleep(10);
                }
                written = session.FinalPath;
                codec = session.Codec;
                more = session.MovedOnTo;
                if (session.EncodedWidth < width - 1)
                {
                    width = session.EncodedWidth;
                    height = session.EncodedHeight;
                }
                return session.SwitchedBecause ?? session.FailureMessage;
            }
            catch (Exception e)
            {
                return e.Message;
            }
            finally
            {
                try
                {
                    if (written != null) File.Delete(written);
                    if (more != null) File.Delete(more);
                    File.Delete(path);
                }
                catch (Exception)
                {
                }
            }
        }
    }
}

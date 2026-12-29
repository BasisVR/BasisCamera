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
    /// size and rate, with a few pictures and on a thread of its own, and the answer is kept.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class BasisVideoFormats
    {
        private readonly struct Key : IEquatable<Key>
        {
            private readonly int format, width, height, rate;
            public Key(BasisVideoFormat format, int width, int height, int rate)
            {
                this.format = (int)format;
                this.width = width;
                this.height = height;
                this.rate = rate;
            }
            public bool Equals(Key other) => format == other.format && width == other.width && height == other.height && rate == other.rate;
            public override bool Equals(object other) => other is Key key && Equals(key);
            public override int GetHashCode() => HashCode.Combine(format, width, height, rate);
        }

        public static readonly string[] NameKeys = { "camera.video.format.avi", "camera.video.format.mp4", "camera.video.format.mkv" };

        private static readonly ConcurrentDictionary<Key, BasisVideoFormatState> known = new ConcurrentDictionary<Key, BasisVideoFormatState>();
        private static readonly object oneAtATime = new object();
        private static int trials;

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
        public static BasisVideoFormatState Check(BasisVideoFormat format, int width, int height, int frameRate)
        {
            if (format == BasisVideoFormat.Avi) return BasisVideoFormatState.Good;
            if (!HasChoice) return BasisVideoFormatState.NoSystemParts;
            int rate = frameRate <= 30 ? 30 : frameRate <= 60 ? 60 : 120;
            Key key = new Key(format, width, height, rate);
            if (known.TryGetValue(key, out BasisVideoFormatState state)) return state;
            known[key] = BasisVideoFormatState.Unknown;
            new Thread(() =>
            {
                lock (oneAtATime)
                {
                    // Both hold the same pictures. What is left of MKV is our own and works everywhere.
                    bool tried = format == BasisVideoFormat.Mkv && known.TryGetValue(new Key(BasisVideoFormat.Mp4, width, height, rate), out BasisVideoFormatState other) && other == BasisVideoFormatState.Good;
                    known[key] = tried ? BasisVideoFormatState.Good : Try(format, width, height, rate);
                }
            }) { IsBackground = true, Name = "BasisVideoTrial" }.Start();
            return BasisVideoFormatState.Unknown;
        }

        /// <summary>What a video is really saved as. While the answer is open the wish stands, since a recording goes on as an AVI by itself.</summary>
        public static BasisVideoFormat Usable(BasisVideoFormat wanted, int width, int height, int frameRate)
        {
            BasisVideoFormatState state = Check(wanted, width, height, frameRate);
            return state == BasisVideoFormatState.Good || state == BasisVideoFormatState.Unknown ? wanted : BasisVideoFormat.Avi;
        }

        public static IBasisVideoBackend Backend(BasisVideoFormat format)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (format != BasisVideoFormat.Avi) return new BasisWindowsVideoBackend(format == BasisVideoFormat.Mp4);
#endif
            return null;
        }

        private static BasisVideoFormatState Try(BasisVideoFormat format, int width, int height, int frameRate)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                if (!BasisWindowsMedia.TryLoad(out string missing))
                {
                    BasisDebug.LogWarning($"Only AVI videos on this computer: Windows' media features have no {missing}.", BasisDebug.LogTag.Camera);
                    return BasisVideoFormatState.NoSystemParts;
                }
                if (!BasisWindowsMedia.HasTransform(BasisWindowsMedia.VideoEncoders, BasisWindowsMedia.Video, BasisWindowsMedia.H264) ||
                    format == BasisVideoFormat.Mp4 && !BasisWindowsMedia.HasTransform(BasisWindowsMedia.AudioEncoders, BasisWindowsMedia.Audio, BasisWindowsMedia.Aac))
                {
                    return BasisVideoFormatState.NoEncoder;
                }
            }
            catch (Exception e)
            {
                BasisDebug.LogWarning($"Only AVI videos on this computer: {e.Message}", BasisDebug.LogTag.Camera);
                return BasisVideoFormatState.NoSystemParts;
            }
#endif
            string problem = Record(Backend(format), format, width, height, frameRate);
            for (int Again = 0; problem == BasisMediaException.NoAnswer && Again < 2; Again++)
            {
                problem = Record(Backend(format), format, width, height, frameRate);
            }
            if (problem == null) return BasisVideoFormatState.Good;
            BasisDebug.LogWarning($"No {format} videos at {width}x{height} and {frameRate} pictures a second: {problem}", BasisDebug.LogTag.Camera);
            return BasisVideoFormatState.Refused;
        }

        /// <summary>A few black pictures with silence, in the temporary folder. Null when the file came out as asked.</summary>
        internal static string Record(IBasisVideoBackend backend, BasisVideoFormat format, int width, int height, int frameRate)
        {
            string path = Path.Combine(Path.GetTempPath(), $"BasisVideoTrial_{System.Diagnostics.Process.GetCurrentProcess().Id}_{Environment.TickCount}_{Interlocked.Increment(ref trials)}{Extension(format)}");
            string written = null;
            try
            {
                var audio = new BasisRecordingAudioBuffer(48000, 1f);
                audio.Write(new float[9600], 2);
                var session = new BasisEncodedVideoSession(backend, width, height, 30, frameRate, path, audio);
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
                    File.Delete(path);
                }
                catch (Exception)
                {
                }
            }
        }
    }
}

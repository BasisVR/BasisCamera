using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Unity.Collections;
using Unity.Scripting.LifecycleManagement;

namespace Basis
{
    public delegate void BasisEncodedPicture(ReadOnlySpan<byte> stream, long time, long duration);

    internal sealed class BasisMediaException : Exception
    {
        internal const string NoAnswer = "the encoder stopped answering";

        public BasisMediaException(string step, int code) : base($"{step} 0x{code:X8}") => HResult = code;
        public BasisMediaException(string message) : base(message) { }
    }

    /// <summary>Times are in units of 100 ns. Every call comes from the thread that opened it.</summary>
    public interface IBasisPictureEncoder : IDisposable
    {
        BasisEncodedPicture Encoded { get; set; }
        BasisVideoCodec Codec { get; }

        /// <summary>Whether it keeps the quality of every picture and not a bit rate.</summary>
        bool KeepsQuality { get; }
        void Encode(byte[] nv12, long time, long duration);

        /// <summary>Delivers what is still inside.</summary>
        void Drain();
    }

    /// <summary>The file the encoded pictures and the sound go to. Made when the first picture is there, since only then its parameters are known.</summary>
    public interface IBasisVideoContainer : IDisposable
    {
        /// <summary>Whether the file plays although <see cref="Finish"/> never ran.</summary>
        bool PlaysUnfinished { get; }

        /// <summary>From here on the recording belongs in a new file.</summary>
        long FullAtBytes { get; }
        void WriteVideo(ReadOnlySpan<byte> data, long time, long duration, bool key);
        void WriteAudio(byte[] pcm, int bytes);
        void Finish();
    }

    /// <summary>What a format is made of. Both parts are opened on the encode thread and may throw or, for the encoder, return null with a reason.</summary>
    public interface IBasisVideoBackend
    {
        /// <summary>Throws when the system has not what the format needs.</summary>
        void Prepare();
        /// <summary>
        /// The first encoder from <paramref name="choice"/> on that takes this size, best first; the choice then says which one it is. Null with a
        /// reason when none is left.
        /// </summary>
        IBasisPictureEncoder OpenEncoder(int width, int height, int frameRate, in BasisVideoEncoding encoding, ref int choice, out string reason);
        IBasisVideoContainer OpenContainer(string path, BasisVideoCodec codec, byte[] firstPicture, int width, int height, int frameRate, int bitRate, int audioSampleRate, int audioChannels);
    }

    /// <summary>
    /// A recording made by an encoder of the system. Pictures stand on the even beat of the video: where the game had none the last one stands
    /// again, and the rest stays in step with the sound.
    /// When an encoder cannot start or fails on the way, the next one gets every picture it still owed: in the same file while nothing is written,
    /// else in the next part. Only when none is left does the rest go on as an AVI.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class BasisEncodedVideoSession : IBasisFrameRecorderSession, IBasisMeasuredSession
    {
        private const int LeastSixteenths = 4;

        /// <summary>With this many pictures waiting the encoder is behind, and showing the last one again would only add to it.</summary>
        private const int BehindAt = 4;

        private struct QueuedFrame
        {
            public byte[] Rgba;
            public double Timestamp;
        }

        /// <summary>A picture ready for an encoder, kept until the encoder has given it back.</summary>
        private sealed class Picture
        {
            public Pixels Pixels;
            public double Timestamp;
            public long Time;
            public bool Again;
        }

        /// <summary>What a picture shows. One that stands again shares it.</summary>
        private sealed class Pixels
        {
            public byte[] Nv12 = Array.Empty<byte>();
            public int Uses;
        }

        private static readonly ConcurrentDictionary<BasisEncodedVideoSession, bool> running = new ConcurrentDictionary<BasisEncodedVideoSession, bool>();

        private readonly ConcurrentQueue<QueuedFrame> pendingFrames = new ConcurrentQueue<QueuedFrame>();
        private readonly ConcurrentStack<byte[]> bufferPool = new ConcurrentStack<byte[]>();
        private readonly AutoResetEvent frameReady = new AutoResetEvent(false);
        private readonly object handOver = new object();
        private readonly IBasisVideoBackend backend;
        private readonly int width, height, quality, frameRate;
        private readonly BasisRecordingAudioBuffer audio;

        /// <summary>What the encoder at work has not given back, oldest first. The first <see cref="handed"/> of them are inside it.</summary>
        private readonly List<Picture> owed = new List<Picture>();
        private readonly Stack<Pixels> spare = new Stack<Pixels>();
        private readonly BasisVideoEncoding encoding;
        private BasisSteadyPictures steady;
        private Pixels lastShown;
        private long repeatFrom, repeatUntil;
        private QueuedFrame? held;
        private long heldBeat;
        private int picturesRepeated, codec;
        private int handed;

        private int evenWidth, evenHeight, bitRate;
        private string finalPath, partPath;
        private BasisVideoPartNames names;
        private double audioStartTime;
        private byte[] smaller;
        private IBasisVideoContainer container;
        private volatile BasisVideoRecorderSession fallback;
        private byte[] audioScratch;
        private long audioSkipBytes, audioBytesRead, lastTime = -1, bytesWritten;
        private double firstTimestamp, startedAt, lastTimestamp;
        private int framesQueued, framesEncoded, picturesWritten, picturesInPart;
        private bool anyOpened;
        private volatile bool completeAdding, finished, full, ready, begun;
        private volatile float measuredFrameRate;
        private volatile string failureMessage, switchedBecause, movedOnBecause, movedOnTo, restPath;

        public string FinalPath => Volatile.Read(ref picturesWritten) > 0 || fallback == null ? finalPath : restPath ?? finalPath;
        public int FramesQueued => Volatile.Read(ref framesQueued) + (fallback?.FramesQueued ?? 0);
        public int FramesEncoded => Volatile.Read(ref framesEncoded) + (fallback?.FramesEncoded ?? 0);
        public bool IsFinished => finished;
        public bool IsReady => ready || finished;
        public bool IsFull => fallback != null ? fallback.IsFull : full;
        public float MeasuredFrameRate => measuredFrameRate > 0f ? measuredFrameRate : fallback?.MeasuredFrameRate ?? 0f;
        public string FailureMessage => failureMessage;

        /// <summary>Why the recording went on as an AVI, null while it did not.</summary>
        public string SwitchedBecause => switchedBecause;

        /// <summary>Why the last encoder that failed was left for the next one, null while none was.</summary>
        public string MovedOnBecause => movedOnBecause;

        /// <summary>The file the recording went on in after an encoder stopped, null while it is in one.</summary>
        public string MovedOnTo => movedOnTo;

        /// <summary>Pictures that stand once more because the game had none in time.</summary>
        public int FramesRepeated => Volatile.Read(ref picturesRepeated);

        /// <summary>What the pictures are written as; <see cref="BasisVideoCodec.Auto"/> until an encoder is open.</summary>
        public BasisVideoCodec Codec => (BasisVideoCodec)Volatile.Read(ref codec);

        /// <summary>The size in the file, smaller than asked for when no encoder takes that.</summary>
        public int EncodedWidth => evenWidth;
        public int EncodedHeight => evenHeight;

        public BasisEncodedVideoSession(IBasisVideoBackend backend, int width, int height, int quality, int frameRate, string finalPath, BasisRecordingAudioBuffer audio = null, double audioStartTime = 0, BasisVideoPartNames names = null, BasisVideoEncoding? encoding = null)
        {
            this.backend = backend;
            this.width = width;
            this.height = height;
            this.quality = quality;
            this.frameRate = Math.Max(1, frameRate);
            this.audio = audio;
            this.encoding = encoding ?? BasisVideoEncoding.Usual;
            SetSize(16);
            this.finalPath = partPath = finalPath;
            this.names = names ?? NamesAfter(finalPath);
            this.audioStartTime = audioStartTime;
            begun = finalPath.Length > 0;
        }

        private static BasisVideoPartNames NamesAfter(string path)
        {
            var after = new BasisVideoPartNames(Path.ChangeExtension(path, null), Path.GetExtension(path), false);
            after.Next();
            return after;
        }

        /// <summary>For a session that was opened ahead of its clip, without a path: where it goes and when its sound begins. Before the first picture.</summary>
        public void Begin(string path, double soundFrom)
        {
            finalPath = partPath = path;
            audioStartTime = soundFrom;
            begun = true;
            frameReady.Set();
        }

        private string TemporaryPath => partPath + ".tmp" + Path.GetExtension(partPath);

        private void SetSize(int sixteenths)
        {
            evenWidth = Math.Max(2, width * sixteenths / 16 & ~1);
            evenHeight = Math.Max(2, height * sixteenths / 16 & ~1);
            bitRate = encoding.Control == BasisVideoRateControl.Quality ? BitRate(evenWidth, evenHeight, frameRate, BasisVideoEncoding.SliderFor(encoding.Quantizer))
                : encoding.BitRate > 0 ? encoding.BitRate : BitRate(evenWidth, evenHeight, frameRate, quality);
        }

        private IBasisPictureEncoder Ask(ref int choice, out string refused)
        {
            BasisVideoEncoding wish = encoding;
            wish.BitRate = bitRate;
            return backend.OpenEncoder(evenWidth, evenHeight, frameRate, wish, ref choice, out refused);
        }

        /// <summary>Bits a second for the quality slider, which was made for JPEG. Larger pictures and higher rates need less for each pixel.</summary>
        public static int BitRate(int width, int height, int frameRate, int quality)
        {
            double slider = Math.Max(1, Math.Min(100, quality));
            double each = slider <= 80 ? 0.03 + 0.09 * slider / 80 : slider <= 90 ? 0.12 + 0.08 * (slider - 80) / 10 : 0.2 + 0.3 * (slider - 90) / 10;
            double pixels = width * (double)height * Math.Max(1, frameRate);
            double rate = each * pixels * Math.Pow(Math.Max(1.0, pixels / (1920.0 * 1080.0 * 60.0)), -0.25);
            return (int)Math.Max(500000, Math.Min(200000000, rate));
        }

        public bool Start()
        {
            try
            {
                running[this] = true;
                new Thread(WorkerLoop) { IsBackground = true, Name = "BasisVideoEncoder" }.Start();
                return true;
            }
            catch (Exception e)
            {
                running.TryRemove(this, out _);
                failureMessage = $"Could not start the encode worker ({e.GetType().Name}: {e.Message})";
                finished = true;
                return false;
            }
        }

        public bool TryAddFrame(NativeArray<byte> rgba, double timestamp)
        {
            if (rgba.Length != width * height * 4 || !TryRentFrameBuffer(out byte[] buffer)) return false;
            rgba.CopyTo(buffer);
            return TrySubmitFrameBuffer(buffer, timestamp);
        }

        public bool TryRentFrameBuffer(out byte[] buffer)
        {
            buffer = null;
            if (completeAdding || failureMessage != null) return false;
            if (fallback != null) return fallback.TryRentFrameBuffer(out buffer);
            if (!bufferPool.TryPop(out buffer)) buffer = new byte[width * height * 4];
            return true;
        }

        public bool TrySubmitFrameBuffer(byte[] buffer, double timestamp)
        {
            if (completeAdding || failureMessage != null || buffer == null || buffer.Length != width * height * 4)
            {
                ReturnFrameBuffer(buffer);
                return false;
            }
            lock (handOver)
            {
                if (fallback != null) return fallback.TrySubmitFrameBuffer(buffer, timestamp);
                pendingFrames.Enqueue(new QueuedFrame { Rgba = buffer, Timestamp = timestamp });
                Interlocked.Increment(ref framesQueued);
            }
            frameReady.Set();
            return true;
        }

        public void ReturnFrameBuffer(byte[] buffer)
        {
            if (buffer != null) bufferPool.Push(buffer);
        }

        public void CompleteAdding()
        {
            completeAdding = true;
            frameReady.Set();
        }

        private void WorkerLoop()
        {
            string problem = null;
            try
            {
                backend.Prepare();
                problem = Record();
            }
            catch (Exception e)
            {
                problem = e.Message;
            }
            try
            {
                ready = true;
                if (problem != null) FinishAsAvi(problem);
                else if (picturesWritten == 0) failureMessage = movedOnBecause ?? "No frames were captured.";
            }
            catch (Exception e)
            {
                failureMessage = $"{e.GetType().Name}: {e.Message}";
            }
            finished = true;
            running.TryRemove(this, out _);
        }

        /// <summary>The program is closing: ends what still records and gives it a moment to write its index, without which an MP4 does not play.</summary>
        public static void FinishAll(int milliseconds)
        {
            foreach (var session in running)
            {
                session.Key.CompleteAdding();
            }
            for (int Waited = 0; !running.IsEmpty && Waited < milliseconds; Waited += 5)
            {
                Thread.Sleep(5);
            }
        }

        /// <summary>Null when the recording ran to its end, else what stopped the last encoder there was. Every file is finished either way.</summary>
        private string Record()
        {
            string problem = null;
            int choice = 0;
            while (true)
            {
                IBasisPictureEncoder encoder;
                string refused;
                try
                {
                    encoder = Open(ref choice, out refused);
                }
                finally
                {
                    ready = true;
                }
                if (encoder == null)
                {
                    return problem ?? refused ?? "no encoder";
                }
                int before = picturesWritten;
                problem = Write(encoder);
                if (problem == null)
                {
                    return null;
                }
                // One that ran for a second may do so again, once. After that only one that ran for a minute, or the recording would fall into many short files.
                choice = picturesWritten - before >= frameRate * (movedOnBecause == null ? 1 : 60) ? 0 : choice + 1;
                movedOnBecause = problem;
                Warn($"A video encoder stopped after {picturesWritten - before} pictures ({problem}), {owed.Count} go to the next one.");
            }
        }

        /// <summary>The next encoder that takes the size. While none ever did, the largest size one takes.</summary>
        private IBasisPictureEncoder Open(ref int choice, out string refused)
        {
            IBasisPictureEncoder encoder = Ask(ref choice, out refused);
            if (encoder == null && !anyOpened)
            {
                for (int Sixteenths = 15; encoder == null && Sixteenths >= LeastSixteenths; Sixteenths--)
                {
                    SetSize(Sixteenths);
                    choice = 0;
                    encoder = Ask(ref choice, out _);
                }
                if (encoder == null)
                {
                    SetSize(16);
                }
                else
                {
                    Warn($"No video encoder takes {width}x{height} at {frameRate} pictures a second ({refused}): {evenWidth}x{evenHeight}.");
                }
            }
            anyOpened |= encoder != null;
            if (encoder != null)
            {
                Volatile.Write(ref codec, (int)encoder.Codec);
                if (encoding.Control == BasisVideoRateControl.Quality && !encoder.KeepsQuality)
                {
                    Warn($"The {encoder.Codec} encoder has no constant quality: about {bitRate / 1000000f:0.#} Mbit/s.");
                }
            }
            return encoder;
        }

        /// <summary>One encoder's share of the recording and its file. Null when nothing is left to do, else what stopped it.</summary>
        private string Write(IBasisPictureEncoder encoder)
        {
            string problem = null;
            int before = picturesWritten;
            handed = 0;
            lastTime = -1;
            try
            {
                encoder.Encoded = TakePicture;
                while (handed < owed.Count || NextPicture())
                {
                    Picture picture = owed[handed];
                    if (lastTime < 0)
                    {
                        firstTimestamp = picture.Timestamp;
                        if (audio != null) audioSkipBytes = (long)Math.Round((firstTimestamp - SoundFrom) * audio.SampleRate) * BasisRecordingAudioBuffer.BytesPerSampleFrame;
                    }
                    picture.Time = Math.Max(lastTime + 1, (long)Math.Round((picture.Timestamp - firstTimestamp) * 10000000.0));
                    lastTime = picture.Time;
                    handed++;
                    encoder.Encode(picture.Pixels.Nv12, picture.Time, 10000000L / frameRate);
                    DrainAudio();
                }
                if (lastTime >= 0)
                {
                    encoder.Drain();
                    if (picturesWritten == before) throw new BasisMediaException("the encoder gave no picture back");
                }
                DrainAudio();
            }
            catch (Exception e)
            {
                problem = e.Message;
            }
            try
            {
                encoder.Dispose();
            }
            catch (Exception e)
            {
                problem ??= e.Message;
            }
            string unfinished = FinishPart();
            return problem ?? unfinished;
        }

        /// <summary>The next picture on the beat, made ready: the last one again where the game had none. False when no more come.</summary>
        private bool NextPicture()
        {
            if (repeatFrom < repeatUntil && pendingFrames.Count < BehindAt)
            {
                Owe(lastShown, repeatFrom++, true);
                Interlocked.Increment(ref picturesRepeated);
                return true;
            }
            repeatFrom = repeatUntil;
            if (held is { } waiting)
            {
                held = null;
                Show(waiting, heldBeat);
                return true;
            }
            while (true)
            {
                QueuedFrame frame;
                while (!pendingFrames.TryDequeue(out frame))
                {
                    if (completeAdding && pendingFrames.IsEmpty)
                    {
                        return false;
                    }
                    frameReady.WaitOne(100);
                    DrainAudio(); // the game may stand still while its sound goes on
                }
                if (encoding.Uneven)
                {
                    Show(frame, 0);
                    return true;
                }
                int missing = steady.Place(frame.Timestamp, frameRate, out long beat);
                if (missing < 0)
                {
                    ReturnFrameBuffer(frame.Rgba);
                    Interlocked.Decrement(ref framesQueued);
                    Interlocked.Increment(ref framesEncoded);
                    continue;
                }
                if (missing > 0 && lastShown != null)
                {
                    (repeatFrom, repeatUntil) = (beat - missing, beat);
                    (held, heldBeat) = (frame, beat);
                    return NextPicture();
                }
                Show(frame, beat);
                return true;
            }
        }

        private void Owe(Pixels pixels, long beat, bool again)
        {
            pixels.Uses++;
            owed.Add(new Picture { Pixels = pixels, Timestamp = steady.TimeOf(beat, frameRate), Again = again });
        }

        private void LetGo(Pixels pixels)
        {
            if (pixels != null && --pixels.Uses == 0)
            {
                spare.Push(pixels);
            }
        }

        private void Show(QueuedFrame frame, long beat)
        {
            Pixels picture = spare.Count > 0 ? spare.Pop() : new Pixels { Nv12 = new byte[evenWidth * evenHeight * 3 / 2] };
            LetGo(lastShown);
            lastShown = picture;
            picture.Uses = 1;
            Owe(picture, beat, false);
            if (encoding.Uneven)
            {
                owed[owed.Count - 1].Timestamp = frame.Timestamp;
            }
            if (evenWidth == (width & ~1) && evenHeight == (height & ~1))
            {
                BasisNv12Converter.FromRgba(frame.Rgba, width, height, picture.Nv12, evenWidth, evenHeight);
            }
            else
            {
                smaller ??= new byte[evenWidth * evenHeight * 4];
                BasisNv12Converter.Shrink(frame.Rgba, width, height, smaller, evenWidth, evenHeight);
                BasisNv12Converter.FromRgba(smaller, evenWidth, evenHeight, picture.Nv12, evenWidth, evenHeight);
            }
            ReturnFrameBuffer(frame.Rgba);
            Interlocked.Decrement(ref framesQueued);
            if (framesEncoded == 0) startedAt = frame.Timestamp;
            lastTimestamp = frame.Timestamp;
            int encoded = Interlocked.Increment(ref framesEncoded);
            if (lastTimestamp > startedAt) measuredFrameRate = (float)((encoded - 1) / (lastTimestamp - startedAt));
        }

        /// <summary>The moment the next sound out of the buffer belongs to.</summary>
        private double SoundFrom => audio == null ? 0 : audioStartTime + audioBytesRead / (double)(audio.SampleRate * BasisRecordingAudioBuffer.BytesPerSampleFrame);

        private void TakePicture(ReadOnlySpan<byte> stream, long time, long duration)
        {
            if (stream.IsEmpty) return;
            if (container == null)
            {
                if (picturesWritten > 0)
                {
                    partPath = names.Next();
                    movedOnTo = partPath;
                }
                container = backend.OpenContainer(TemporaryPath, Codec, stream.ToArray(), evenWidth, evenHeight, frameRate, bitRate, audio?.SampleRate ?? 0, audio != null ? BasisRecordingAudioBuffer.Channels : 0);
                if (audio != null) audioScratch ??= new byte[audio.SampleRate / 10 * BasisRecordingAudioBuffer.BytesPerSampleFrame];
            }
            container.WriteVideo(stream, time, duration, false);
            while (handed > 0 && owed[0].Time <= time + duration / 2)
            {
                LetGo(owed[0].Pixels);
                owed.RemoveAt(0);
                handed--;
            }
            picturesInPart++;
            picturesWritten++;
            bytesWritten += stream.Length;
            if (bytesWritten > container.FullAtBytes) full = true;
        }

        /// <summary>Ends the file at work and gives it its name. What went wrong with it, or null.</summary>
        private string FinishPart()
        {
            if (container == null) return null;
            string problem = null;
            try
            {
                container.Finish();
            }
            catch (Exception e)
            {
                problem = e.Message;
                if (!container.PlaysUnfinished)
                {
                    picturesWritten -= picturesInPart;
                    picturesInPart = 0;
                }
            }
            finally
            {
                container.Dispose();
                container = null;
            }
            try
            {
                if (picturesInPart > 0) File.Move(TemporaryPath, partPath);
                else if (File.Exists(TemporaryPath)) File.Delete(TemporaryPath);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                problem ??= e.Message;
            }
            picturesInPart = 0;
            bytesWritten = 0;
            return problem;
        }

        /// <summary>Sound that is read before the first picture of a file is left out; where it begins later there is silence.</summary>
        private void DrainAudio()
        {
            if (audio == null || audioScratch == null || container == null) return;
            if (audioSkipBytes < 0)
            {
                Array.Clear(audioScratch, 0, audioScratch.Length);
                while (audioSkipBytes < 0)
                {
                    int silent = (int)Math.Min(-audioSkipBytes, audioScratch.Length);
                    container.WriteAudio(audioScratch, silent);
                    audioSkipBytes += silent;
                }
            }
            int bytes;
            while ((bytes = audio.Read(audioScratch)) > 0)
            {
                audioBytesRead += bytes;
                int skipped = (int)Math.Min(audioSkipBytes, bytes);
                audioSkipBytes -= skipped;
                bytes -= skipped;
                if (bytes <= 0) continue;
                if (skipped > 0) Buffer.BlockCopy(audioScratch, skipped, audioScratch, 0, bytes);
                container.WriteAudio(audioScratch, bytes);
            }
        }

        private void FinishAsAvi(string problem)
        {
            while (!begun && !completeAdding)
            {
                frameReady.WaitOne(100); // opened ahead: the clip has no file yet
            }
            if (!begun)
            {
                failureMessage = problem;
                return;
            }
            restPath = Path.ChangeExtension(finalPath, null) + (picturesWritten > 0 ? "_rest.avi" : ".avi");
            var rest = new BasisVideoRecorderSession(width, height, quality, frameRate, restPath, audio, SoundFrom);
            Warn($"No video encoder is left ({problem}), {(picturesWritten > 0 ? "the rest" : "all of it")} becomes an AVI.");
            switchedBecause = problem;
            lock (handOver)
            {
                bool started = rest.Start();
                foreach (Picture picture in owed)
                {
                    if (picture.Again)
                    {
                        continue; // an AVI repeats pictures by itself
                    }
                    Interlocked.Decrement(ref framesEncoded);
                    var rgba = new byte[width * height * 4];
                    BasisNv12Converter.ToRgba(picture.Pixels.Nv12, evenWidth, evenHeight, rgba, width, height);
                    rest.TrySubmitFrameBuffer(rgba, picture.Timestamp);
                }
                owed.Clear();
                if (held is { } waiting)
                {
                    held = null;
                    rest.TrySubmitFrameBuffer(waiting.Rgba, waiting.Timestamp);
                }
                while (pendingFrames.TryDequeue(out QueuedFrame frame))
                {
                    rest.TrySubmitFrameBuffer(frame.Rgba, frame.Timestamp);
                }
                Volatile.Write(ref framesQueued, 0);
                if (started) fallback = rest;
            }
            while (!completeAdding && !rest.IsFinished)
            {
                frameReady.WaitOne(100);
            }
            rest.CompleteAdding();
            while (!rest.IsFinished)
            {
                Thread.Sleep(5);
            }
            if (rest.FailureMessage != null && picturesWritten == 0) failureMessage = $"{problem}. {rest.FailureMessage}";
        }

        private static void Warn(string text) => BasisDebug.LogWarning(text, BasisDebug.LogTag.Camera);
    }

    /// <summary>The file names of one recording in the order its files begin. The camera and an encode thread may both ask.</summary>
    public sealed class BasisVideoPartNames
    {
        private readonly string stem, extension;
        private readonly bool numbered;
        private int given;

        /// <param name="stem">The whole path without what tells the files apart.</param>
        /// <param name="numbered">Whether the first one carries its number too.</param>
        public BasisVideoPartNames(string stem, string extension, bool numbered)
        {
            this.stem = stem;
            this.extension = extension;
            this.numbered = numbered;
        }

        public string Next()
        {
            int part = Interlocked.Increment(ref given);
            return numbered || part > 1 ? $"{stem}_part{part:000}{extension}" : stem + extension;
        }
    }
}

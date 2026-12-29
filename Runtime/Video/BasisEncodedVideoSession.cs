using System;
using System.Collections.Concurrent;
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
        IBasisPictureEncoder OpenEncoder(int width, int height, int frameRate, int bitRate, out string reason);
        IBasisVideoContainer OpenContainer(string path, byte[] firstPicture, int width, int height, int frameRate, int bitRate, int audioSampleRate, int audioChannels);
    }

    /// <summary>
    /// A recording made by an encoder of the system. Pictures keep the moment they were taken, so dropped ones leave the rest in step with the sound.
    /// When the encoder cannot start or fails on the way, what is there is finished and everything after it goes on as an AVI.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class BasisEncodedVideoSession : IBasisFrameRecorderSession, IBasisMeasuredSession
    {
        private struct QueuedFrame
        {
            public byte[] Rgba;
            public double Timestamp;
        }

        private static readonly ConcurrentDictionary<BasisEncodedVideoSession, bool> running = new ConcurrentDictionary<BasisEncodedVideoSession, bool>();

        private readonly ConcurrentQueue<QueuedFrame> pendingFrames = new ConcurrentQueue<QueuedFrame>();
        private readonly ConcurrentStack<byte[]> bufferPool = new ConcurrentStack<byte[]>();
        private readonly AutoResetEvent frameReady = new AutoResetEvent(false);
        private readonly object handOver = new object();
        private readonly IBasisVideoBackend backend;
        private readonly int width, height, evenWidth, evenHeight, quality, frameRate, bitRate;
        private readonly string finalPath, temporaryPath, fallbackPath;
        private readonly BasisRecordingAudioBuffer audio;
        private readonly double audioStartTime;
        private readonly byte[] nv12;

        private IBasisVideoContainer container;
        private BasisVideoRecorderSession fallback;
        private byte[] audioScratch;
        private long audioSkipBytes, audioBytesRead, lastTime = -1, bytesWritten;
        private double firstTimestamp, lastTimestamp;
        private int framesQueued, framesEncoded, picturesWritten;
        private volatile bool completeAdding, finished, full;
        private volatile float measuredFrameRate;
        private volatile string failureMessage, switchedBecause;

        public string FinalPath => Volatile.Read(ref picturesWritten) > 0 || fallback == null ? finalPath : fallbackPath;
        public int FramesQueued => Volatile.Read(ref framesQueued) + (fallback?.FramesQueued ?? 0);
        public int FramesEncoded => Volatile.Read(ref framesEncoded) + (fallback?.FramesEncoded ?? 0);
        public bool IsFinished => finished;
        public bool IsFull => fallback != null ? fallback.IsFull : full;
        public float MeasuredFrameRate => measuredFrameRate > 0f ? measuredFrameRate : fallback?.MeasuredFrameRate ?? 0f;
        public string FailureMessage => failureMessage;

        /// <summary>Why the recording went on as an AVI, null while it did not.</summary>
        public string SwitchedBecause => switchedBecause;

        public BasisEncodedVideoSession(IBasisVideoBackend backend, int width, int height, int quality, int frameRate, string finalPath, BasisRecordingAudioBuffer audio = null, double audioStartTime = 0)
        {
            this.backend = backend;
            this.width = width;
            this.height = height;
            this.quality = quality;
            this.frameRate = Math.Max(1, frameRate);
            this.finalPath = finalPath;
            this.audio = audio;
            this.audioStartTime = audioStartTime;
            temporaryPath = finalPath + ".tmp" + Path.GetExtension(finalPath);
            fallbackPath = Path.ChangeExtension(finalPath, null) + "_rest.avi";
            evenWidth = Math.Max(2, width & ~1);
            evenHeight = Math.Max(2, height & ~1);
            bitRate = BitRate(evenWidth, evenHeight, this.frameRate, quality);
            nv12 = new byte[evenWidth * evenHeight * 3 / 2];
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
                if (picturesWritten > 0) File.Move(temporaryPath, finalPath);
                else if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                if (problem != null) FinishAsAvi(problem);
                else if (picturesWritten == 0) failureMessage = "No frames were captured.";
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

        /// <summary>Null when the recording ran to its end, else what stopped the encoder. The file is finished either way.</summary>
        private string Record()
        {
            string problem = null;
            IBasisPictureEncoder encoder = null;
            try
            {
                encoder = backend.OpenEncoder(evenWidth, evenHeight, frameRate, bitRate, out string reason);
                if (encoder == null) return reason ?? "no encoder";
                encoder.Encoded = TakePicture;
                while (true)
                {
                    if (!pendingFrames.TryPeek(out QueuedFrame frame))
                    {
                        if (completeAdding && pendingFrames.IsEmpty) break;
                        frameReady.WaitOne(100);
                        continue;
                    }
                    if (lastTime < 0)
                    {
                        firstTimestamp = frame.Timestamp;
                        if (audio != null) audioSkipBytes = (long)Math.Max(0, Math.Round((firstTimestamp - audioStartTime) * audio.SampleRate)) * BasisRecordingAudioBuffer.BytesPerSampleFrame;
                    }
                    long time = Math.Max(lastTime + 1, (long)Math.Round((frame.Timestamp - firstTimestamp) * 10000000.0));
                    BasisNv12Converter.FromRgba(frame.Rgba, width, height, nv12, evenWidth, evenHeight);
                    encoder.Encode(nv12, time, 10000000L / frameRate);
                    lastTime = time;
                    lastTimestamp = frame.Timestamp;
                    if (pendingFrames.TryDequeue(out frame)) bufferPool.Push(frame.Rgba);
                    Interlocked.Decrement(ref framesQueued);
                    int encoded = Interlocked.Increment(ref framesEncoded);
                    if (lastTimestamp > firstTimestamp) measuredFrameRate = (float)((encoded - 1) / (lastTimestamp - firstTimestamp));
                    DrainAudio();
                }
                encoder.Drain();
                DrainAudio();
            }
            catch (Exception e)
            {
                problem = e.Message;
            }
            finally
            {
                try
                {
                    encoder?.Dispose();
                }
                catch (Exception e)
                {
                    problem ??= e.Message;
                }
            }
            if (container == null) return problem;
            try
            {
                container.Finish();
            }
            catch (Exception e)
            {
                problem ??= e.Message;
                if (!container.PlaysUnfinished) picturesWritten = 0;
            }
            finally
            {
                container.Dispose();
                container = null;
            }
            return problem;
        }

        private void TakePicture(ReadOnlySpan<byte> stream, long time, long duration)
        {
            if (stream.IsEmpty) return;
            if (container == null)
            {
                container = backend.OpenContainer(temporaryPath, stream.ToArray(), evenWidth, evenHeight, frameRate, bitRate, audio?.SampleRate ?? 0, audio != null ? BasisRecordingAudioBuffer.Channels : 0);
                if (audio != null) audioScratch = new byte[audio.SampleRate / 10 * BasisRecordingAudioBuffer.BytesPerSampleFrame];
            }
            container.WriteVideo(stream, time, duration, false);
            picturesWritten++;
            bytesWritten += stream.Length;
            if (bytesWritten > container.FullAtBytes) full = true;
        }

        private void DrainAudio()
        {
            if (audio == null || container == null) return;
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
            double soundFrom = audio == null ? 0 : audioStartTime + audioBytesRead / (double)(audio.SampleRate * BasisRecordingAudioBuffer.BytesPerSampleFrame);
            var rest = new BasisVideoRecorderSession(width, height, quality, frameRate, fallbackPath, audio, soundFrom);
            switchedBecause = problem;
            lock (handOver)
            {
                bool started = rest.Start();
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
    }
}

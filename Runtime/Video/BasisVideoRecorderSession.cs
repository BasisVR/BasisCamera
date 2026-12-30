using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Unity.Collections;
namespace Basis
{
    public sealed class BasisVideoRecorderSession : IBasisFrameRecorderSession, IBasisMeasuredSession
    {
        private const double GridSlack = 0.75;
        private static readonly int EncodeThreads = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));
        private sealed class EncodeSlot
        {
            public readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
            public byte[] Rgba, Jpeg;
            public int JpegLength;
            public BasisJpegEncoder Encoder;
            public double Timestamp;
            public volatile string Error;
        }
        private struct QueuedFrame
        {
            public byte[] Rgba;
            public double Timestamp;
        }
        private readonly ConcurrentStack<EncodeSlot> slotPool = new ConcurrentStack<EncodeSlot>();
        private readonly ConcurrentQueue<QueuedFrame> pendingFrames = new ConcurrentQueue<QueuedFrame>();
        private readonly ConcurrentStack<byte[]> bufferPool = new ConcurrentStack<byte[]>();
        private readonly AutoResetEvent frameReady = new AutoResetEvent(false);
        private readonly int width, height, quality, nominalFrameRate;
        private readonly string temporaryPath;
        private readonly BasisRecordingAudioBuffer audio;
        private readonly double audioStartTime;
        private long audioSkipBytes;
        private byte[] audioScratch;
        private Thread worker;
        private int framesQueued, framesEncoded;
        private volatile bool completeAdding, finished, full;
        private volatile float measuredFrameRate;
        private byte[] lastJpeg;
        private int lastJpegLength;
        private volatile string failureMessage;
        public string FinalPath { get; }
        public int FramesQueued => Volatile.Read(ref framesQueued);
        public int FramesEncoded => Volatile.Read(ref framesEncoded);
        public bool IsFinished => finished;
        public bool IsFull => full;
        public float MeasuredFrameRate => measuredFrameRate;
        public string FailureMessage => failureMessage;
        public BasisVideoRecorderSession(int width, int height, int quality, int frameRate, string finalPath, BasisRecordingAudioBuffer audio = null, double audioStartTime = 0)
        {
            this.width = width;
            this.height = height;
            this.quality = quality;
            nominalFrameRate = frameRate;
            FinalPath = finalPath;
            temporaryPath = finalPath + ".tmp";
            this.audio = audio;
            this.audioStartTime = audioStartTime;
        }
        public bool Start()
        {
            try
            {
                worker = new Thread(WorkerLoop) { IsBackground = true, Name = "BasisVideoEncoder" };
                worker.Start();
                return true;
            }
            catch (Exception e)
            {
                failureMessage = $"Could not start the encode worker ({e.GetType().Name}: {e.Message})";
                finished = true;
                return false;
            }
        }
        public bool TryAddFrame(NativeArray<byte> rgba, double timestamp)
        {
            if (completeAdding || failureMessage != null || rgba.Length != width * height * 4) return false;

            if (!bufferPool.TryPop(out byte[] buffer) || buffer.Length != rgba.Length) buffer = new byte[rgba.Length];
            rgba.CopyTo(buffer);

            pendingFrames.Enqueue(new QueuedFrame { Rgba = buffer, Timestamp = timestamp });
            Interlocked.Increment(ref framesQueued);
            frameReady.Set();
            return true;
        }
        public bool TryRentFrameBuffer(out byte[] buffer)
        {
            buffer = null;
            if (completeAdding || failureMessage != null) return false;
            int length = width * height * 4;
            if (!bufferPool.TryPop(out buffer) || buffer.Length != length) buffer = new byte[length];
            return true;
        }
        public bool TrySubmitFrameBuffer(byte[] buffer, double timestamp)
        {
            if (completeAdding || failureMessage != null || buffer == null || buffer.Length != width * height * 4)
            {
                ReturnFrameBuffer(buffer);
                return false;
            }
            pendingFrames.Enqueue(new QueuedFrame { Rgba = buffer, Timestamp = timestamp });
            Interlocked.Increment(ref framesQueued);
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
            FileStream file = null;
            bool success = false;
            var inFlight = new Queue<EncodeSlot>();
            try
            {
                file = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None);
                var writer = new BasisMjpegAviWriter(file, width, height, nominalFrameRate, audio != null ? audio.SampleRate : 0, audio != null ? BasisRecordingAudioBuffer.Channels : 0);
                if (audio != null) audioScratch = new byte[audio.SampleRate * BasisRecordingAudioBuffer.BytesPerSampleFrame];

                double firstTimestamp = 0, lastTimestamp = 0;

                while (failureMessage == null)
                {
                    bool dispatched = false;
                    while (inFlight.Count < EncodeThreads && pendingFrames.TryDequeue(out QueuedFrame frame))
                    {
                        Interlocked.Decrement(ref framesQueued);
                        inFlight.Enqueue(DispatchEncode(frame));
                        dispatched = true;
                    }

                    if (inFlight.Count == 0)
                    {
                        if (completeAdding && pendingFrames.IsEmpty) break;
                        if (!dispatched) frameReady.WaitOne(100);
                        continue;
                    }

                    EncodeSlot ready = inFlight.Dequeue();
                    ready.Done.Wait();
                    if (ready.Error != null)
                    {
                        failureMessage = ready.Error;
                        break;
                    }

                    if (writer.FrameCount == 0)
                    {
                        firstTimestamp = ready.Timestamp;
                        if (audio != null) audioSkipBytes = (long)Math.Round((ready.Timestamp - audioStartTime) * audio.SampleRate) * BasisRecordingAudioBuffer.BytesPerSampleFrame;
                    }
                    lastTimestamp = ready.Timestamp;

                    WriteOnGrid(writer, ready, ready.Timestamp - firstTimestamp);
                    if (writer.IsFull) full = true;
                    int encoded = Interlocked.Increment(ref framesEncoded);
                    if (lastTimestamp > firstTimestamp) measuredFrameRate = (float)((encoded - 1) / (lastTimestamp - firstTimestamp));
                    RecycleSlot(ready);
                    DrainAudio(writer);
                }

                DrainAudio(writer);

                if (failureMessage == null)
                {
                    writer.Finish();
                    file.Flush();
                    file.Dispose();
                    file = null;

                    if (writer.FrameCount == 0)
                    {
                        failureMessage = "No frames were captured.";
                    }
                    else
                    {
                        File.Move(temporaryPath, FinalPath);
                        success = true;
                    }
                }
            }
            catch (Exception e)
            {
                failureMessage = $"{e.GetType().Name}: {e.Message}";
            }
            finally
            {
                while (inFlight.Count > 0)
                {
                    EncodeSlot left = inFlight.Dequeue();
                    left.Done.Wait();
                    left.Encoder?.Dispose();
                }
                while (slotPool.TryPop(out EncodeSlot spare))
                {
                    spare.Encoder?.Dispose();
                }
                try { file?.Dispose(); } catch (Exception) { }
                if (!success)
                {
                    try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch (Exception) { }
                }
                while (pendingFrames.TryDequeue(out _)) { }
                finished = true;
            }
        }
        /// <summary>
        /// An AVI has one fixed rate, so a picture that came late is preceded by copies of the one before it, and one that has no place left
        /// in time is left out. A picture stays within three quarters of an interval of its real moment.
        /// </summary>
        private void WriteOnGrid(BasisMjpegAviWriter writer, EncodeSlot slot, double seconds)
        {
            double place = seconds * Math.Max(1, nominalFrameRate);
            if (lastJpeg != null)
            {
                while (place - writer.FrameCount > GridSlack && !writer.IsFull)
                {
                    writer.WriteFrame(lastJpeg, lastJpegLength);
                }
                if (writer.FrameCount - place > GridSlack)
                {
                    return;
                }
            }
            writer.WriteFrame(slot.Jpeg, slot.JpegLength);
            (lastJpeg, slot.Jpeg) = (slot.Jpeg, lastJpeg);
            lastJpegLength = slot.JpegLength;
        }
        private EncodeSlot DispatchEncode(QueuedFrame frame)
        {
            if (!slotPool.TryPop(out EncodeSlot slot)) slot = new EncodeSlot();
            slot.Rgba = frame.Rgba;
            slot.Timestamp = frame.Timestamp;
            slot.Error = null;
            slot.Done.Reset();
            ThreadPool.QueueUserWorkItem(EncodeSlotWork, slot);
            return slot;
        }
        private void EncodeSlotWork(object state)
        {
            var slot = (EncodeSlot)state;
            try
            {
                slot.Encoder ??= new BasisJpegEncoder(width, height, quality);
                slot.JpegLength = slot.Encoder.Encode(slot.Rgba, ref slot.Jpeg);
            }
            catch (Exception e)
            {
                slot.Error = $"{e.GetType().Name}: {e.Message}";
            }
            finally
            {
                slot.Done.Set();
            }
        }
        private void RecycleSlot(EncodeSlot slot)
        {
            bufferPool.Push(slot.Rgba);
            slot.Rgba = null;
            slotPool.Push(slot);
        }
        private void DrainAudio(BasisMjpegAviWriter writer)
        {
            if (audio == null) return;

            if (audioSkipBytes < 0) // the pictures begin before the sound
            {
                Array.Clear(audioScratch, 0, audioScratch.Length);
                while (audioSkipBytes < 0)
                {
                    int silent = (int)Math.Min(-audioSkipBytes, audioScratch.Length);
                    writer.WriteAudio(audioScratch, 0, silent);
                    audioSkipBytes += silent;
                }
            }
            int bytes;
            while ((bytes = audio.Read(audioScratch)) > 0)
            {
                int offset = 0;
                if (audioSkipBytes > 0)
                {
                    int skipped = (int)Math.Min(audioSkipBytes, bytes);
                    audioSkipBytes -= skipped;
                    offset = skipped;
                }
                if (bytes - offset > 0) writer.WriteAudio(audioScratch, offset, bytes - offset);
            }
        }
    }
}

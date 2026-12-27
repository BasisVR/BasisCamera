using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Basis.ImagePickup;

namespace Basis
{
    /// <summary>
    /// Turns a video this camera recorded into a GIF small enough for a shared image card, because a card
    /// cannot carry the video file itself. The card has no sound, and runs at a lower rate the longer the
    /// video is. Everything happens on worker threads.
    /// </summary>
    public sealed class BasisVideoCardJob
    {
        /// <summary>Pixels in one frame, 480 x 270 for a wide video. The most a card takes at its full number of frames.</summary>
        private const int CardPixels = 480 * 270;
        private const double MaxFrameRate = 12.0;
        private const int DecodeThreads = 2, MaxQueuedFrames = 8, Attempts = 3;

        private struct Frame
        {
            public long Offset;
            public int Length;
        }

        private sealed class Reader
        {
            public readonly BasisReducedJpegDecoder Decoder = new BasisReducedJpegDecoder();
            public byte[] Jpeg = Array.Empty<byte>(), Picture;
        }

        private readonly string videoPath, gifPath;
        private readonly List<Frame> frames = new List<Frame>();
        private double secondsPerFrame;
        private int framesWanted, framesDone;
        private volatile bool cancelled, finished;

        /// <summary>The finished GIF, or null when it failed.</summary>
        public byte[] Gif { get; private set; }
        public string Failure { get; private set; }
        public bool IsFinished => finished;
        public float Progress => framesWanted > 0 ? Math.Min(1f, Volatile.Read(ref framesDone) / (float)framesWanted) : 0f;

        public BasisVideoCardJob(string videoPath, string temporaryDirectory)
        {
            this.videoPath = videoPath;
            gifPath = Path.Combine(temporaryDirectory, $"BasisVideoCard_{Guid.NewGuid():N}.gif");
        }
        public void Start()
        {
            new Thread(Work) { IsBackground = true, Name = "BasisVideoCard", Priority = ThreadPriority.BelowNormal }.Start();
        }
        public void Cancel() => cancelled = true;

        private void Work()
        {
            try
            {
                using (FileStream file = new FileStream(videoPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    ReadIndex(file);
                }
                double pixels = CardPixels;
                for (int Attempt = 0; Attempt < Attempts && !cancelled; Attempt++, pixels *= 0.5)
                {
                    Convert(pixels);
                    if (!cancelled && new FileInfo(gifPath).Length <= BasisImagePickupSettings.MaxAnimationSourceBytes)
                    {
                        Gif = File.ReadAllBytes(gifPath);
                        break;
                    }
                    DeleteGif();
                }
                if (Gif == null)
                {
                    Failure = cancelled ? "Cancelled." : "The video is too large for an image card.";
                }
            }
            catch (Exception e)
            {
                Gif = null;
                Failure = $"{e.GetType().Name}: {(e.InnerException ?? e).Message}";
            }
            finally
            {
                DeleteGif();
                finished = true;
            }
        }
        private void DeleteGif()
        {
            try
            {
                File.Delete(gifPath);
            }
            catch (Exception)
            {
            }
        }

        private void ReadIndex(FileStream file)
        {
            BinaryReader reader = new BinaryReader(file);
            if (ReadName(reader) != "RIFF")
            {
                throw new FormatException("Not a video this camera recorded.");
            }
            file.Position = 12;
            long pictures = 0;
            while (file.Position + 8 <= file.Length)
            {
                string name = ReadName(reader);
                uint length = reader.ReadUInt32();
                long start = file.Position;
                if (name == "LIST")
                {
                    string list = ReadName(reader);
                    if (list == "hdrl")
                    {
                        file.Position += 8;
                        secondsPerFrame = reader.ReadInt32() / 1000000.0;
                    }
                    else if (list == "movi")
                    {
                        pictures = start;
                    }
                }
                else if (name == "idx1")
                {
                    for (uint Entry = 0; Entry < length / 16; Entry++)
                    {
                        bool picture = ReadName(reader) == "00dc";
                        reader.ReadInt32();
                        uint offset = reader.ReadUInt32();
                        int size = reader.ReadInt32();
                        if (picture)
                        {
                            frames.Add(new Frame { Offset = pictures + offset + 8, Length = size });
                        }
                    }
                }
                file.Position = start + length + (length & 1);
            }
            if (pictures == 0 || frames.Count == 0 || secondsPerFrame <= 0)
            {
                throw new FormatException("The video has no frames.");
            }
        }
        private static string ReadName(BinaryReader reader) => new string(new[] { (char)reader.ReadByte(), (char)reader.ReadByte(), (char)reader.ReadByte(), (char)reader.ReadByte() });

        private void Convert(double pixels)
        {
            double seconds = Math.Min(frames.Count * secondsPerFrame, BasisImagePickupSettings.MaxAnimationDurationMicroseconds / 1000000.0 - 1.0);
            double rate = Math.Min(Math.Min(MaxFrameRate, 1.0 / secondsPerFrame), BasisImagePickupSettings.MaxAnimationFrames / seconds);
            int count = Math.Max(1, Math.Min(BasisImagePickupSettings.MaxAnimationFrames, (int)(seconds * rate)));
            Volatile.Write(ref framesDone, 0);
            framesWanted = count;

            Reader[] readers = new Reader[DecodeThreads];
            byte[][] ready = new byte[DecodeThreads][];
            for (int Index = 0; Index < DecodeThreads; Index++)
            {
                readers[Index] = new Reader();
            }
            using FileStream file = new FileStream(videoPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            BasisReducedJpegDecoder first = readers[0].Decoder;
            Load(file, readers[0], frames[0]);
            first.Decode(readers[0].Jpeg, frames[0].Length, 1, ref readers[0].Picture);
            double scale = Math.Min(1.0, Math.Sqrt(pixels / ((double)first.Width * first.Height)));
            int width = Math.Max(16, (int)(first.Width * scale) & ~1), height = Math.Max(16, (int)(first.Height * scale) & ~1);
            // Never an eighth: the colour is stored at half size and would come out blocky.
            int blockSize = 2;
            while (blockSize < 8 && BasisReducedJpegDecoder.Reduced(first.Width, blockSize) < width)
            {
                blockSize *= 2;
            }

            BasisGifRecorderSession session = new BasisGifRecorderSession(width, height, true, false, (int)Math.Ceiling(rate), gifPath);
            if (!session.Start())
            {
                throw new InvalidOperationException(session.FailureMessage);
            }
            try
            {
                for (int start = 0; start < count && !cancelled && session.FailureMessage == null; start += DecodeThreads)
                {
                    int batch = Math.Min(DecodeThreads, count - start);
                    for (int Index = 0; Index < batch; Index++)
                    {
                        Load(file, readers[Index], FrameAt(start + Index, rate));
                        if (!session.TryRentFrameBuffer(out ready[Index]))
                        {
                            throw new InvalidOperationException(session.FailureMessage);
                        }
                    }
                    Parallel.For(0, batch, Index =>
                    {
                        Reader reader = readers[Index];
                        reader.Decoder.Decode(reader.Jpeg, FrameAt(start + Index, rate).Length, blockSize, ref reader.Picture);
                        Shrink(reader.Picture, BasisReducedJpegDecoder.Reduced(reader.Decoder.Width, blockSize), BasisReducedJpegDecoder.Reduced(reader.Decoder.Height, blockSize), ready[Index], width, height);
                    });
                    for (int Index = 0; Index < batch; Index++)
                    {
                        session.TrySubmitFrameBuffer(ready[Index], (start + Index) / rate);
                    }
                    Volatile.Write(ref framesDone, start + batch);
                    while (session.FramesQueued > MaxQueuedFrames && !session.IsFinished)
                    {
                        Thread.Sleep(2);
                    }
                }
            }
            finally
            {
                session.CompleteAdding();
                while (!session.IsFinished)
                {
                    Thread.Sleep(2);
                }
            }
            if (session.FailureMessage != null)
            {
                throw new InvalidOperationException(session.FailureMessage);
            }
        }
        private Frame FrameAt(int index, double rate) => frames[Math.Min(frames.Count - 1, (int)(index / rate / secondsPerFrame + 0.5))];

        private static void Load(FileStream file, Reader reader, Frame frame)
        {
            if (frame.Length <= 0 || frame.Offset + frame.Length > file.Length)
            {
                throw new FormatException("The video ends early.");
            }
            if (reader.Jpeg.Length < frame.Length)
            {
                reader.Jpeg = new byte[frame.Length + frame.Length / 4];
            }
            file.Position = frame.Offset;
            for (int read = 0; read < frame.Length;)
            {
                read += file.Read(reader.Jpeg, read, frame.Length - read);
            }
        }
        /// <summary>Averages the source pixels each target pixel covers.</summary>
        private static void Shrink(byte[] from, int fromWidth, int fromHeight, byte[] to, int width, int height)
        {
            if (fromWidth == width && fromHeight == height)
            {
                Buffer.BlockCopy(from, 0, to, 0, width * height * 4);
                return;
            }
            for (int y = 0, at = 0; y < height; y++)
            {
                int top = y * fromHeight / height, bottom = Math.Max(top + 1, (y + 1) * fromHeight / height);
                for (int x = 0; x < width; x++, at += 4)
                {
                    int left = x * fromWidth / width, right = Math.Max(left + 1, (x + 1) * fromWidth / width), r = 0, g = 0, b = 0;
                    for (int row = top; row < bottom; row++)
                    {
                        for (int column = left; column < right; column++)
                        {
                            int source = (row * fromWidth + column) * 4;
                            r += from[source];
                            g += from[source + 1];
                            b += from[source + 2];
                        }
                    }
                    int area = (bottom - top) * (right - left), half = area / 2;
                    to[at] = (byte)((r + half) / area);
                    to[at + 1] = (byte)((g + half) / area);
                    to[at + 2] = (byte)((b + half) / area);
                    to[at + 3] = 255;
                }
            }
        }
    }
}

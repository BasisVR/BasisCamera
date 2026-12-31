#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
namespace Basis
{
    /// <summary>
    /// One video encoder of the system, the graphics card's before the one that runs on the processor. Lives on the thread that made it. A picture
    /// goes in as NV12 and comes out, usually some calls later.
    /// </summary>
    internal sealed unsafe class BasisWindowsVideoEncoder : IBasisPictureEncoder
    {
        private const int NeedMoreInput = unchecked((int)0xC00D6D72), StreamChange = unchecked((int)0xC00D6D61), NoEventYet = unchecked((int)0xC00D3E80), NotAccepting = unchecked((int)0xC00D36B5);
        private const int EventNeedInput = 601, EventHaveOutput = 602, EventDrained = 603;
        private const uint HardwareFlags = 0x44, SoftwareFlags = 0x43;
        private const int StallMilliseconds = 5000;

        private static readonly Guid TransformId = new Guid("bf94c121-5b05-4e6f-8000-ba598961414d"), EventsId = new Guid("2cd0bd52-bcd5-4b89-b62c-eadc0c031e7d"), CodecId = new Guid("901db4c7-31ce-41a2-85dc-8fa0bf41b8da"), ShutdownId = new Guid("97ec2ea4-0e42-4937-97ac-9d6d328824e1"),
            RateControl = new Guid("1c0608e9-370c-4710-8a58-cb6181c42423"), MeanRate = new Guid("f7222374-2144-4815-b550-a37f8e12ee52"), MaxRate = new Guid("9651eae4-39b9-4ebf-85ef-d7f444ec7465"),
            BufferSize = new Guid("0db96574-b6a4-4c8b-8106-3773de0310cd"), KeyDistance = new Guid("95f31b26-95a4-41aa-9303-246a7fc6eef1"), TwoWayPictures = new Guid("8d390aac-dc5c-4200-b57f-814d04babab2"),
            QuantizerKey = new Guid("2cb5696b-23fb-4ce1-a0f9-ef5b90fd55ca"), QualityAgainstSpeed = new Guid("98332df8-03cd-476b-89fa-3f9e442dec9f");

        [StructLayout(LayoutKind.Sequential)]
        private struct OutputBuffer
        {
            public uint Stream;
            public void* Sample;
            public uint Status;
            public void* Events;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct OutputInfo
        {
            public uint Flags, Size, Alignment;
        }

        private readonly int width, height, frameRate;
        private void* transform, events;
        private uint inputStream, outputStream;
        private int wanted;
        private bool isAsync, givesSamples, drained;
        private int outputSize;
        private IntPtr timer;
        private bool noTimer;

        private const uint HighResolution = 2, TimerAccess = 0x100002;
        [DllImport("kernel32", ExactSpelling = true)] private static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, IntPtr name, uint flags, uint access);
        [DllImport("kernel32", ExactSpelling = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWaitableTimer(IntPtr timer, long* due, int period, IntPtr routine, IntPtr argument, int resume);
        [DllImport("kernel32", ExactSpelling = true)] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32", ExactSpelling = true)] private static extern int CloseHandle(IntPtr handle);

        public bool Hardware { get; }
        public BasisVideoCodec Codec { get; }

        /// <summary>Whether the encoder took the wish for the same quality in every picture. Without it, it goes by a bit rate.</summary>
        public bool KeepsQuality { get; private set; }

        /// <summary>The quality number it was given, on its own scale.</summary>
        public int Quantizer { get; private set; }
        public BasisEncodedPicture Encoded { get; set; }

        private BasisWindowsVideoEncoder(void* transform, BasisVideoCodec codec, int width, int height, int frameRate, in BasisVideoEncoding encoding, bool hardware)
        {
            this.transform = transform;
            Codec = codec;
            this.width = width;
            this.height = height;
            this.frameRate = frameRate;
            Hardware = hardware;
            try
            {
                Configure(encoding);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>
        /// The first encoder from <paramref name="choice"/> on that takes this size and rate, counted over the graphics card's for every codec in
        /// <paramref name="codecs"/> and then the processor's for H.264, the only one it is fast enough for. <paramref name="reason"/> holds what the
        /// last one said when none does.
        /// </summary>
        internal static BasisWindowsVideoEncoder Open(ReadOnlySpan<BasisVideoCodec> codecs, int width, int height, int frameRate, in BasisVideoEncoding encoding, bool allowHardware, ref int choice, out string reason)
        {
            reason = "no video encoder";
            int place = 0;
            for (int Pass = allowHardware ? 0 : codecs.Length; Pass <= codecs.Length; Pass++)
            {
                bool hardware = Pass < codecs.Length;
                BasisVideoCodec codec = hardware ? codecs[Pass] : BasisVideoCodec.H264;
                void** list = BasisWindowsMedia.Transforms(BasisWindowsMedia.VideoEncoders, hardware ? HardwareFlags : SoftwareFlags, BasisWindowsMedia.Video, FormatOf(codec), out int count);
                try
                {
                    for (int Index = 0; Index < count; Index++, place++)
                    {
                        if (place < choice) continue;
                        Guid id = TransformId;
                        void* made = null;
                        int result = ((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)BasisWindowsMedia.Table(list[Index])[33])(list[Index], &id, &made);
                        if (result < 0 || made == null)
                        {
                            reason = $"ActivateObject 0x{result:X8}";
                            continue;
                        }
                        try
                        {
                            choice = place;
                            return new BasisWindowsVideoEncoder(made, codec, width, height, frameRate, encoding, hardware);
                        }
                        catch (BasisMediaException e)
                        {
                            reason = e.Message;
                        }
                    }
                }
                finally
                {
                    BasisWindowsMedia.FreeTransforms(list, count);
                }
            }
            return null;
        }

        internal static Guid FormatOf(BasisVideoCodec codec) => codec == BasisVideoCodec.Av1 ? BasisWindowsMedia.Av1 : codec == BasisVideoCodec.Hevc ? BasisWindowsMedia.Hevc : BasisWindowsMedia.H264;

        /// <summary>Whether the graphics card brings an encoder for this. Only a try tells whether it works.</summary>
        internal static bool HasHardware(BasisVideoCodec codec)
        {
            void** list = BasisWindowsMedia.Transforms(BasisWindowsMedia.VideoEncoders, HardwareFlags, BasisWindowsMedia.Video, FormatOf(codec), out int count);
            BasisWindowsMedia.FreeTransforms(list, count);
            return count > 0;
        }

        /// <summary>How many pictures a second the graphics card's encoder for this gets through, 0 when it has none that works. An idle card is slow at
        /// first, so it gets up to five short rounds, and the best counts. Done as soon as that is enough for the frame rate.</summary>
        internal static double PicturesASecond(BasisVideoCodec codec, int width, int height, int frameRate, in BasisVideoEncoding encoding)
        {
            const int RunIn = 10, Counted = 40, Rounds = 5;
            int choice = 0, given = 0;
            using BasisWindowsVideoEncoder encoder = Open(new[] { codec }, width, height, frameRate, encoding, true, ref choice, out _);
            if (encoder == null || encoder.Codec != codec || !encoder.Hardware)
            {
                return 0;
            }
            var pictures = new byte[2][];
            for (int Index = 0; Index < pictures.Length; Index++)
            {
                pictures[Index] = new byte[width * height * 3 / 2];
                Speckle(pictures[Index], width * height, Index);
            }
            encoder.Encoded = (_, _, _) => given++;
            double best = 0;
            int at = 0;
            for (int Round = 0; Round < Rounds && best < frameRate * BasisVideoFormats.RoomToSpare; Round++)
            {
                long from = 0;
                for (int Index = 0; Index < RunIn + Counted; Index++, at++)
                {
                    if (Index == RunIn)
                    {
                        from = Stopwatch.GetTimestamp();
                    }
                    encoder.Encode(pictures[at & 1], at * 10000000L / frameRate, 10000000L / frameRate);
                }
                best = Math.Max(best, Counted * (double)Stopwatch.Frequency / Math.Max(1, Stopwatch.GetTimestamp() - from));
            }
            encoder.Drain();
            return given < Counted ? 0 : best;
        }

        /// <summary>Something with detail that moves, so that the encoder has as much to do as with a game.</summary>
        private static void Speckle(byte[] nv12, int pixels, int moved)
        {
            uint seed = 1;
            for (int Index = 0; Index < pixels; Index++)
            {
                seed = seed * 1664525 + 1013904223;
                nv12[Index] = (byte)(64 + ((Index / 8 + moved * 3) & 63) + (seed >> 28));
            }
            Array.Fill(nv12, (byte)128, pixels, nv12.Length - pixels);
        }

        /// <summary>The same quality in every picture: the mode first, then the number, on the scale the encoder says it has.</summary>
        private bool AskForQuality(void* codec, int quantizer)
        {
            if (!Tell(codec, RateControl, 3))
            {
                return false;
            }
            int least = 0, most = 51;
            Guid key = QuantizerKey;
            Variant low = default, high = default, step = default;
            if (((delegate* unmanaged[Stdcall]<void*, Guid*, Variant*, Variant*, Variant*, int>)BasisWindowsMedia.Table(codec)[5])(codec, &key, &low, &high, &step) >= 0 && (ushort)high.Number > (ushort)low.Number)
            {
                (least, most) = ((ushort)low.Number, (ushort)high.Number);
            }
            else if (Codec == BasisVideoCodec.Av1)
            {
                most = 255;
            }
            Quantizer = BasisVideoEncoding.QuantizerFor(Codec, quantizer, least, most);
            // One number for every kind of picture. With one for each kind an encoder may answer yes and keep its own, so the answer is read back.
            Variant all = new Variant { Kind = 21, Long = (ulong)Quantizer }, kept = default;
            return ((delegate* unmanaged[Stdcall]<void*, Guid*, Variant*, int>)BasisWindowsMedia.Table(codec)[9])(codec, &key, &all) >= 0
                && ((delegate* unmanaged[Stdcall]<void*, Guid*, Variant*, int>)BasisWindowsMedia.Table(codec)[8])(codec, &key, &kept) >= 0 && (ushort)kept.Number == Quantizer;
        }

        private void Configure(in BasisVideoEncoding encoding)
        {
            int bitRate = encoding.BitRate;
            void* attributes = null;
            if (((delegate* unmanaged[Stdcall]<void*, void**, int>)BasisWindowsMedia.Table(transform)[8])(transform, &attributes) >= 0 && attributes != null)
            {
                isAsync = BasisWindowsMedia.Get(attributes, BasisWindowsMedia.IsAsync, 0) != 0;
                if (isAsync) BasisWindowsMedia.Set(attributes, BasisWindowsMedia.UnlockAsync, 1);
                BasisWindowsMedia.Release(ref attributes);
            }
            uint first, second;
            if (((delegate* unmanaged[Stdcall]<void*, uint, uint*, uint, uint*, int>)BasisWindowsMedia.Table(transform)[5])(transform, 1, &first, 1, &second) >= 0)
            {
                inputStream = first;
                outputStream = second;
            }

            if (BasisWindowsMedia.Query(transform, CodecId, out void* codec))
            {
                // No pictures that need a later one. An encoder may refuse any of these and still work.
                KeepsQuality = encoding.Control == BasisVideoRateControl.Quality && AskForQuality(codec, encoding.Quantizer);
                if (!KeepsQuality)
                {
                    bool constant = encoding.Control == BasisVideoRateControl.Constant;
                    Tell(codec, RateControl, constant ? 0u : 1u);
                    Tell(codec, MeanRate, (uint)bitRate);
                    Tell(codec, MaxRate, (uint)(constant ? bitRate : encoding.MaxBitRate > bitRate ? encoding.MaxBitRate : Math.Min(int.MaxValue, bitRate * 3L / 2)));
                    Tell(codec, BufferSize, (uint)bitRate);
                }
                if (encoding.Care >= 0)
                {
                    Tell(codec, QualityAgainstSpeed, (uint)Math.Min(100, encoding.Care));
                }
                Tell(codec, TwoWayPictures, 0);
                Tell(codec, KeyDistance, (uint)encoding.PicturesBetweenKeys(frameRate));
                BasisWindowsMedia.Release(ref codec);
            }

            void* output = PictureType(FormatOf(Codec));
            void* input = null;
            try
            {
                BasisWindowsMedia.Set(output, BasisWindowsMedia.AverageBitRate, (uint)bitRate);
                BasisWindowsMedia.Set(output, BasisWindowsMedia.Profile, Codec == BasisVideoCodec.H264 ? 100u : 1u);
                BasisWindowsMedia.Check(((delegate* unmanaged[Stdcall]<void*, uint, void*, uint, int>)BasisWindowsMedia.Table(transform)[16])(transform, outputStream, output, 0), "SetOutputType");
                input = PictureType(BasisWindowsMedia.Nv12);
                BasisWindowsMedia.Check(((delegate* unmanaged[Stdcall]<void*, uint, void*, uint, int>)BasisWindowsMedia.Table(transform)[15])(transform, inputStream, input, 0), "SetInputType");
            }
            finally
            {
                BasisWindowsMedia.Release(ref output);
                BasisWindowsMedia.Release(ref input);
            }

            ReadOutputInfo();
            if (isAsync && !BasisWindowsMedia.Query(transform, EventsId, out events)) throw new BasisMediaException("IMFMediaEventGenerator");
            Message(0x10000000);
            Message(0x10000003);
        }

        public void Encode(byte[] nv12, long time, long duration)
        {
            int size = width * height * 3 / 2;
            void* sample = BasisWindowsMedia.NewSample(size, out void* buffer);
            try
            {
                Marshal.Copy(nv12, 0, (IntPtr)BasisWindowsMedia.Lock(buffer, out _), size);
                BasisWindowsMedia.Unlock(buffer);
                BasisWindowsMedia.SetLength(buffer, size);
                BasisWindowsMedia.SetTimes(sample, time, duration);
                if (isAsync)
                {
                    Pump(() => wanted > 0);
                    wanted--;
                    BasisWindowsMedia.Check(Input(sample), "ProcessInput");
                    Pump(null);
                    return;
                }
                int result = Input(sample);
                if (result == NotAccepting)
                {
                    TakeAll();
                    result = Input(sample);
                }
                BasisWindowsMedia.Check(result, "ProcessInput");
                TakeAll();
            }
            finally
            {
                BasisWindowsMedia.Release(ref buffer);
                BasisWindowsMedia.Release(ref sample);
            }
        }

        public void Drain()
        {
            Message(0x10000002);
            Message(1);
            if (isAsync) Pump(() => drained);
            else TakeAll();
        }

        /// <summary>
        /// A hardware encoder works on threads of its own. One of them may still be inside when it is told to stop, and nothing says when it has left.
        /// Freeing the encoder under it ends the process, so a stopped one keeps its last reference: five handles and next to no memory.
        /// </summary>
        public void Dispose()
        {
            if (timer != IntPtr.Zero)
            {
                CloseHandle(timer);
                timer = IntPtr.Zero;
            }
            if (transform != null && BasisWindowsMedia.Query(transform, ShutdownId, out void* shutdown))
            {
                ((delegate* unmanaged[Stdcall]<void*, int>)BasisWindowsMedia.Table(shutdown)[3])(shutdown);
                BasisWindowsMedia.Release(ref shutdown);
            }
            if (isAsync)
            {
                events = transform = null;
            }
            BasisWindowsMedia.Release(ref events);
            BasisWindowsMedia.Release(ref transform);
        }

        private int Input(void* sample) => ((delegate* unmanaged[Stdcall]<void*, uint, void*, uint, int>)BasisWindowsMedia.Table(transform)[24])(transform, inputStream, sample, 0);
        private void Message(uint message) => ((delegate* unmanaged[Stdcall]<void*, uint, void*, int>)BasisWindowsMedia.Table(transform)[23])(transform, message, null);

        private void* PictureType(Guid format)
        {
            void* type = BasisWindowsMedia.NewType(BasisWindowsMedia.Video, format);
            BasisWindowsMedia.Set(type, BasisWindowsMedia.Interlace, 2);
            BasisWindowsMedia.Set(type, BasisWindowsMedia.FrameSize, (uint)width, (uint)height);
            BasisWindowsMedia.Set(type, BasisWindowsMedia.FrameRate, (uint)frameRate, 1);
            BasisWindowsMedia.Set(type, BasisWindowsMedia.PixelAspect, 1, 1);
            BasisWindowsMedia.Set(type, BasisWindowsMedia.YuvMatrix, 1);
            BasisWindowsMedia.Set(type, BasisWindowsMedia.Primaries, 2);
            BasisWindowsMedia.Set(type, BasisWindowsMedia.Transfer, 5);
            BasisWindowsMedia.Set(type, BasisWindowsMedia.NominalRange, 2);
            return type;
        }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct Variant
        {
            [FieldOffset(0)] public ushort Kind;
            [FieldOffset(8)] public uint Number;
            [FieldOffset(8)] public ulong Long;
        }

        private static bool Tell(void* codec, Guid key, uint value)
        {
            Variant variant = new Variant { Kind = 19, Number = value };
            return ((delegate* unmanaged[Stdcall]<void*, Guid*, Variant*, int>)BasisWindowsMedia.Table(codec)[9])(codec, &key, &variant) >= 0;
        }

        private void ReadOutputInfo()
        {
            OutputInfo info;
            BasisWindowsMedia.Check(((delegate* unmanaged[Stdcall]<void*, uint, OutputInfo*, int>)BasisWindowsMedia.Table(transform)[7])(transform, outputStream, &info), "GetOutputStreamInfo");
            givesSamples = (info.Flags & 0x300) != 0;
            outputSize = (int)Math.Max(info.Size, (uint)(width * height * 3 / 2));
        }

        /// <summary>Works off what the encoder reports until <paramref name="done"/>, or all there is right now without it. An encoder that stays silent has failed.</summary>
        private void Pump(Func<bool> done)
        {
            long started = Stopwatch.GetTimestamp();
            while (done == null || !done())
            {
                void* report = null;
                int result = ((delegate* unmanaged[Stdcall]<void*, uint, void**, int>)BasisWindowsMedia.Table(events)[3])(events, 1, &report);
                if (result == NoEventYet)
                {
                    if (done == null) return;
                    if ((Stopwatch.GetTimestamp() - started) * 1000 / Stopwatch.Frequency > StallMilliseconds) throw new BasisMediaException(BasisMediaException.NoAnswer);
                    Rest();
                    continue;
                }
                BasisWindowsMedia.Check(result, "GetEvent");
                uint kind;
                int status;
                ((delegate* unmanaged[Stdcall]<void*, uint*, int>)BasisWindowsMedia.Table(report)[33])(report, &kind);
                ((delegate* unmanaged[Stdcall]<void*, int*, int>)BasisWindowsMedia.Table(report)[35])(report, &status);
                BasisWindowsMedia.Release(ref report);
                BasisWindowsMedia.Check(status, "encoder event");
                started = Stopwatch.GetTimestamp();
                if (kind == EventNeedInput) wanted++;
                else if (kind == EventHaveOutput) TakeOne();
                else if (kind == EventDrained) drained = true;
            }
        }

        /// <summary>
        /// Half a millisecond. Sleep(1) takes sixteen where nobody made the clock of Windows finer, and an encoder that is asked once for every
        /// picture then writes about sixty a second. Older versions of Windows do not have this timer and sleep.
        /// </summary>
        private void Rest()
        {
            if (timer == IntPtr.Zero && !noTimer)
            {
                timer = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, HighResolution, TimerAccess);
                noTimer = timer == IntPtr.Zero;
            }
            long due = -5000;
            if (noTimer || !SetWaitableTimer(timer, &due, 0, IntPtr.Zero, IntPtr.Zero, 0))
            {
                Thread.Sleep(1);
                return;
            }
            WaitForSingleObject(timer, 100);
        }

        private void TakeAll()
        {
            while (TakeOne())
            {
            }
        }

        private bool TakeOne()
        {
            OutputBuffer output = new OutputBuffer { Stream = outputStream };
            void* own = null;
            void* memory = null;
            try
            {
                if (!givesSamples)
                {
                    own = BasisWindowsMedia.NewSample(outputSize, out memory);
                    output.Sample = own;
                }
                uint status;
                int result = ((delegate* unmanaged[Stdcall]<void*, uint, uint, OutputBuffer*, uint*, int>)BasisWindowsMedia.Table(transform)[25])(transform, 0, 1, &output, &status);
                BasisWindowsMedia.Release(ref output.Events);
                if (result == NeedMoreInput) return false;
                if (result == StreamChange)
                {
                    void* type;
                    BasisWindowsMedia.Check(((delegate* unmanaged[Stdcall]<void*, uint, uint, void**, int>)BasisWindowsMedia.Table(transform)[14])(transform, outputStream, 0, &type), "GetOutputAvailableType");
                    result = ((delegate* unmanaged[Stdcall]<void*, uint, void*, uint, int>)BasisWindowsMedia.Table(transform)[16])(transform, outputStream, type, 0);
                    BasisWindowsMedia.Release(ref type);
                    BasisWindowsMedia.Check(result, "SetOutputType");
                    ReadOutputInfo();
                    return !isAsync;
                }
                BasisWindowsMedia.Check(result, "ProcessOutput");
                if (output.Sample == null) return true;
                long time, duration;
                ((delegate* unmanaged[Stdcall]<void*, long*, int>)BasisWindowsMedia.Table(output.Sample)[35])(output.Sample, &time);
                if (((delegate* unmanaged[Stdcall]<void*, long*, int>)BasisWindowsMedia.Table(output.Sample)[37])(output.Sample, &duration) < 0) duration = 10000000L / frameRate;
                void* bytes;
                BasisWindowsMedia.Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)BasisWindowsMedia.Table(output.Sample)[41])(output.Sample, &bytes), "ConvertToContiguousBuffer");
                try
                {
                    byte* start = BasisWindowsMedia.Lock(bytes, out int length);
                    try
                    {
                        Encoded?.Invoke(new ReadOnlySpan<byte>(start, length), time, duration);
                    }
                    finally
                    {
                        BasisWindowsMedia.Unlock(bytes);
                    }
                }
                finally
                {
                    BasisWindowsMedia.Release(ref bytes);
                }
                return true;
            }
            finally
            {
                if (output.Sample != own) BasisWindowsMedia.Release(ref output.Sample);
                BasisWindowsMedia.Release(ref memory);
                BasisWindowsMedia.Release(ref own);
            }
        }
    }
}
#endif

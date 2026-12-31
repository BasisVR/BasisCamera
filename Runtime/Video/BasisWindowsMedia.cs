#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.Runtime.InteropServices;

namespace Basis
{
    /// <summary>
    /// The media part of Windows, called without a single import that could throw at first use: every library is opened from the system folder and
    /// from nowhere else, and every function is looked up before the first call. Editions of Windows without the media features have none of it, and
    /// then <see cref="TryLoad"/> says what is missing.
    /// </summary>
    public static unsafe class BasisWindowsMedia
    {
        private const uint SearchSystemFolder = 0x800;
        private const int Version = 0x20070;

        /// <summary>Where a library and its functions come from. Tests put a poorer system here.</summary>
        public interface ISystem
        {
            IntPtr Open(string library);
            IntPtr Find(IntPtr library, string function);
        }

        private sealed class WindowsSystem : ISystem
        {
            [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern IntPtr LoadLibraryExW(string name, IntPtr file, uint flags);
            [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true)] private static extern IntPtr GetProcAddress(IntPtr module, string name);
            public IntPtr Open(string library) => LoadLibraryExW(library, IntPtr.Zero, SearchSystemFolder);
            public IntPtr Find(IntPtr library, string function) => GetProcAddress(library, function);
        }

        internal static delegate* unmanaged[Stdcall]<int, int, int> Startup;
        internal static delegate* unmanaged[Stdcall]<void**, int> CreateMediaType;
        internal static delegate* unmanaged[Stdcall]<void**, int, int> CreateAttributes;
        internal static delegate* unmanaged[Stdcall]<void**, int> CreateSample;
        internal static delegate* unmanaged[Stdcall]<int, void**, int> CreateMemoryBuffer;
        internal static delegate* unmanaged[Stdcall]<Guid, uint, void*, void*, void***, uint*, int> EnumerateTransforms;
        internal static delegate* unmanaged[Stdcall]<char*, void*, void*, void**, int> CreateFileWriter;
        internal static delegate* unmanaged[Stdcall]<void*, void> FreeCom;

        internal static readonly Guid MajorType = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
            AverageBitRate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), Interlace = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"),
            FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
            PixelAspect = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), Profile = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036"),
            SequenceHeader = new Guid("3c036de7-3ad0-4c9e-9216-ee6d6ac21cb3"), YuvMatrix = new Guid("3e23d450-2c75-4d25-a00e-b91670d12327"),
            Primaries = new Guid("dbfbe4d7-0740-4ee0-8192-850ab0e21935"), Transfer = new Guid("5fb0fce9-be5c-4935-a811-ec838f8eed93"),
            NominalRange = new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11"), AudioChannels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"),
            AudioRate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), AudioBytesPerSecond = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731"),
            AudioBlock = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d"), AudioBits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"),
            KeyPicture = new Guid("9cdf01d8-a0f0-43ba-b077-eaa06cbd728a"), Unthrottled = new Guid("08b845d8-2b74-4afe-9d53-be16d2d5ae4f"),
            IsAsync = new Guid("f81a699a-649a-497d-8c73-29f8fed6ad7a"), UnlockAsync = new Guid("e5666d6b-3422-4eb6-a421-da7db1f8e207"),
            VideoEncoders = new Guid("f79eac7d-e545-4387-bdee-d647d7bde42a"), AudioEncoders = new Guid("91c64bd0-f91e-4d8c-9276-db248279d975"),
            Video = FourCC("vids"), Audio = FourCC("auds"), H264 = FourCC("H264"), Hevc = FourCC("HEVC"), Av1 = FourCC("AV01"), Nv12 = FourCC("NV12"), Pcm = Format(1), Aac = Format(0x1610);

        private static readonly object gate = new object();
        private static bool tried;
        private static string missing;

        /// <summary>Opens everything once. The answer, null for good or what is missing, is kept.</summary>
        internal static bool TryLoad(out string reason)
        {
            lock (gate)
            {
                if (!tried)
                {
                    tried = true;
                    missing = Load(new WindowsSystem());
                }
                reason = missing;
                return missing == null;
            }
        }

        /// <summary>Null when every library and function is there. Nothing is called before all of them were found.</summary>
        public static string Load(ISystem system)
        {
            try
            {
                IntPtr platform = system.Open("mfplat.dll"), writer = system.Open("mfreadwrite.dll"), com = system.Open("ole32.dll");
                if (platform == IntPtr.Zero) return "mfplat.dll";
                if (writer == IntPtr.Zero) return "mfreadwrite.dll";
                if (com == IntPtr.Zero) return "ole32.dll";
                string absent = null;
                IntPtr Need(IntPtr library, string function)
                {
                    IntPtr found = system.Find(library, function);
                    if (found == IntPtr.Zero) absent ??= function;
                    return found;
                }
                IntPtr startup = Need(platform, "MFStartup"), type = Need(platform, "MFCreateMediaType"), attributes = Need(platform, "MFCreateAttributes"), sample = Need(platform, "MFCreateSample");
                IntPtr memory = Need(platform, "MFCreateMemoryBuffer"), enumerate = Need(platform, "MFTEnumEx"), file = Need(writer, "MFCreateSinkWriterFromURL");
                IntPtr keep = Need(com, "CoIncrementMTAUsage"), free = Need(com, "CoTaskMemFree");
                if (absent != null) return absent;
                Startup = (delegate* unmanaged[Stdcall]<int, int, int>)startup;
                CreateMediaType = (delegate* unmanaged[Stdcall]<void**, int>)type;
                CreateAttributes = (delegate* unmanaged[Stdcall]<void**, int, int>)attributes;
                CreateSample = (delegate* unmanaged[Stdcall]<void**, int>)sample;
                CreateMemoryBuffer = (delegate* unmanaged[Stdcall]<int, void**, int>)memory;
                EnumerateTransforms = (delegate* unmanaged[Stdcall]<Guid, uint, void*, void*, void***, uint*, int>)enumerate;
                CreateFileWriter = (delegate* unmanaged[Stdcall]<char*, void*, void*, void**, int>)file;
                FreeCom = (delegate* unmanaged[Stdcall]<void*, void>)free;
                // Kept for good. An encoder's own threads outlive it for a moment, and COM must not unload the driver under them when a worker thread ends.
                void* cookie;
                int result = ((delegate* unmanaged[Stdcall]<void**, int>)keep)(&cookie);
                if (result < 0) return $"CoIncrementMTAUsage 0x{result:X8}";
                result = Startup(Version, 0);
                return result < 0 ? $"MFStartup 0x{result:X8}" : null;
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException)
            {
                return e.GetType().Name;
            }
        }

        internal static Guid FourCC(string code) => Format((uint)(code[0] | code[1] << 8 | code[2] << 16 | code[3] << 24));
        internal static Guid Format(uint code) => new Guid(code, 0, 0x10, 0x80, 0, 0, 0xaa, 0, 0x38, 0x9b, 0x71);

        internal static void** Table(void* instance) => *(void***)instance;

        internal static void Check(int result, string step)
        {
            if (result < 0) throw new BasisMediaException(step, result);
        }

        internal static void Release(ref void* instance)
        {
            if (instance != null) ((delegate* unmanaged[Stdcall]<void*, uint>)Table(instance)[2])(instance);
            instance = null;
        }

        internal static bool Query(void* instance, Guid id, out void* found)
        {
            void* result = null;
            int code = ((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Table(instance)[0])(instance, &id, &result);
            found = code < 0 ? null : result;
            return found != null;
        }

        internal static void Set(void* attributes, Guid key, uint value) => Check(((delegate* unmanaged[Stdcall]<void*, Guid*, uint, int>)Table(attributes)[21])(attributes, &key, value), "SetUINT32");
        internal static void Set(void* attributes, Guid key, uint high, uint low) => Check(((delegate* unmanaged[Stdcall]<void*, Guid*, ulong, int>)Table(attributes)[22])(attributes, &key, (ulong)high << 32 | low), "SetUINT64");
        internal static void Set(void* attributes, Guid key, Guid value) => Check(((delegate* unmanaged[Stdcall]<void*, Guid*, Guid*, int>)Table(attributes)[24])(attributes, &key, &value), "SetGUID");

        internal static void Set(void* attributes, Guid key, ReadOnlySpan<byte> value)
        {
            fixed (byte* bytes = value)
            {
                Check(((delegate* unmanaged[Stdcall]<void*, Guid*, byte*, uint, int>)Table(attributes)[26])(attributes, &key, bytes, (uint)value.Length), "SetBlob");
            }
        }

        internal static uint Get(void* attributes, Guid key, uint otherwise)
        {
            uint value;
            return ((delegate* unmanaged[Stdcall]<void*, Guid*, uint*, int>)Table(attributes)[7])(attributes, &key, &value) < 0 ? otherwise : value;
        }

        internal static byte[] GetBytes(void* attributes, Guid key)
        {
            uint size;
            if (((delegate* unmanaged[Stdcall]<void*, Guid*, uint*, int>)Table(attributes)[14])(attributes, &key, &size) < 0 || size == 0) return null;
            var value = new byte[size];
            fixed (byte* bytes = value)
            {
                return ((delegate* unmanaged[Stdcall]<void*, Guid*, byte*, uint, uint*, int>)Table(attributes)[15])(attributes, &key, bytes, size, null) < 0 ? null : value;
            }
        }

        internal static void* NewType(Guid major, Guid subtype)
        {
            void* type;
            Check(CreateMediaType(&type), "MFCreateMediaType");
            Set(type, MajorType, major);
            Set(type, Subtype, subtype);
            return type;
        }

        internal static void* NewSample(int bytes, out void* buffer)
        {
            void* sample = null;
            void* memory;
            Check(CreateMemoryBuffer(bytes, &memory), "MFCreateMemoryBuffer");
            int result = CreateSample(&sample);
            if (result >= 0) result = ((delegate* unmanaged[Stdcall]<void*, void*, int>)Table(sample)[42])(sample, memory);
            if (result < 0)
            {
                Release(ref memory);
                Release(ref sample);
                Check(result, "MFCreateSample");
            }
            buffer = memory;
            return sample;
        }

        internal static void SetTimes(void* sample, long start, long duration)
        {
            Check(((delegate* unmanaged[Stdcall]<void*, long, int>)Table(sample)[36])(sample, start), "SetSampleTime");
            Check(((delegate* unmanaged[Stdcall]<void*, long, int>)Table(sample)[38])(sample, duration), "SetSampleDuration");
        }

        internal static byte* Lock(void* buffer, out int length)
        {
            byte* bytes;
            int current;
            Check(((delegate* unmanaged[Stdcall]<void*, byte**, int*, int*, int>)Table(buffer)[3])(buffer, &bytes, null, &current), "Lock");
            length = current;
            return bytes;
        }

        internal static void Unlock(void* buffer) => ((delegate* unmanaged[Stdcall]<void*, int>)Table(buffer)[4])(buffer);
        internal static void SetLength(void* buffer, int length) => Check(((delegate* unmanaged[Stdcall]<void*, int, int>)Table(buffer)[6])(buffer, length), "SetCurrentLength");

        /// <summary>The transforms that write a format, best first. Release every one and free the list.</summary>
        internal static void** Transforms(Guid category, uint flags, Guid major, Guid writes, out int count)
        {
            Guid* output = stackalloc Guid[2];
            output[0] = major;
            output[1] = writes;
            void** list = null;
            uint found = 0;
            count = EnumerateTransforms(category, flags, null, output, &list, &found) < 0 ? 0 : (int)found;
            return list;
        }

        internal static bool HasTransform(Guid category, Guid major, Guid writes)
        {
            void** list = Transforms(category, 0x3F, major, writes, out int count);
            FreeTransforms(list, count);
            return count > 0;
        }

        internal static void FreeTransforms(void** list, int count)
        {
            for (int Index = 0; Index < count; Index++)
            {
                Release(ref list[Index]);
            }
            if (list != null) FreeCom(list);
        }
    }
}
#endif

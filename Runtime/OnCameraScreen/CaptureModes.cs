using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Basis.HandheldCameraSystem
{
    /// <summary>The modes every handheld camera offers. Adding one with a name already in use replaces it.</summary>
    [NoAutoStaticsCleanup]
    public static class CaptureModes
    {
        private static readonly List<CaptureMode> modes = new List<CaptureMode>();

        public static readonly PhotoCaptureMode Photo = new PhotoCaptureMode();
        public static readonly VideoCaptureMode Video = new VideoCaptureMode();
        public static readonly GifCaptureMode Gif = new GifCaptureMode();

        /// <summary>Ready to hand to <see cref="CaptureMode.AddFeature"/> on a mode of your own.</summary>
        public static readonly CaptureFeature Selfie = new SelfieFeature(), Flight = new FlightFeature(), Grid = new GridFeature();

        /// <summary>Goes up whenever a mode or feature is added or removed.</summary>
        public static int Version { get; private set; }
        public static IReadOnlyList<CaptureMode> All => modes;

        static CaptureModes()
        {
            Photo.AddFeature(new TimerFeature());
            AddShared(Photo);
            Photo.AddFeature(new ResolutionFeature());
            AddShared(Video);
            Video.AddFeature(new VideoSizeFeature());
            Video.AddFeature(new VideoLengthFeature());
            AddShared(Gif);
            Gif.AddFeature(new GifSizeFeature());
            Gif.AddFeature(new GifLengthFeature());

            AddMode(Photo);
            AddMode(Video);
            AddMode(Gif);
        }

        private static void AddShared(CaptureMode mode)
        {
            mode.AddFeature(Selfie);
            mode.AddFeature(Flight);
            mode.AddFeature(Grid);
        }
        /// <summary>The mode with this name, or null.</summary>
        public static CaptureMode Find(string name)
        {
            for (int Index = 0; Index < modes.Count; Index++)
            {
                if (modes[Index].Name == name)
                {
                    return modes[Index];
                }
            }
            return null;
        }
        internal static bool IsBuiltIn(CaptureMode mode) => mode == Photo || mode == Video || mode == Gif;

        public static void AddMode(CaptureMode mode)
        {
            RemoveMode(mode.Name);
            int index = 0;
            while (index < modes.Count && modes[index].Order <= mode.Order)
            {
                index++;
            }
            modes.Insert(index, mode);
            MarkChanged();
        }
        public static void RemoveMode(string name)
        {
            for (int Index = modes.Count - 1; Index >= 0; Index--)
            {
                if (modes[Index].Name == name)
                {
                    modes.RemoveAt(Index);
                    MarkChanged();
                }
            }
        }
        internal static void MarkChanged() => Version++;
    }
}

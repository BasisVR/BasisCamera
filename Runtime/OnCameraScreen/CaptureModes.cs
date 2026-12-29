using System.Collections.Generic;
using Basis.BasisUI;
using Basis.Scripts.Device_Management;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>The modes every handheld camera offers. Adding one with a name already in use replaces it.</summary>
    [NoAutoStaticsCleanup]
    public static class CaptureModes
    {
        private static readonly List<CaptureMode> modes = new List<CaptureMode>();
        private static int photogrammetryTakes;

        public static readonly PhotoCaptureMode Photo = new PhotoCaptureMode();
        public static readonly VideoCaptureMode Video = new VideoCaptureMode();
        public static readonly GifCaptureMode Gif = new GifCaptureMode();
        public static readonly PhotogrammetryCaptureMode Photogrammetry = new PhotogrammetryCaptureMode();

        /// <summary>Ready to hand to <see cref="CaptureMode.AddFeature"/> on a mode of your own.</summary>
        public static readonly CaptureFeature Selfie = new SelfieFeature(), Rotate = new RotateFeature(), Flight = new FlightFeature(), Grid = new GridFeature();
        private static readonly CaptureFeature directToScreen = new DirectToScreenFeature();

        /// <summary>Goes up whenever a mode or feature is added or removed.</summary>
        public static int Version { get; private set; }
        public static IReadOnlyList<CaptureMode> All => modes;

        static CaptureModes()
        {
            Photo.AddFeature(new TimerFeature());
            Photo.AddFeature(new PhotoCountdownFeature());
            AddShared(Photo);
            Photo.AddFeature(new ResolutionFeature());
            AddShared(Video);
            Video.AddFeature(new VideoSizeFeature());
            Video.AddFeature(new VideoLengthFeature());
            AddShared(Gif);
            Gif.AddFeature(new GifSizeFeature());
            Gif.AddFeature(new GifLengthFeature());
            Photogrammetry.AddFeature(Flight);
            Photogrammetry.AddFeature(new PhotogrammetrySizeFeature());
            Photogrammetry.AddFeature(new PhotogrammetryDistanceFeature());
            Photogrammetry.AddFeature(new PhotogrammetryAngleFeature());
            Photogrammetry.AddFeature(new PhotogrammetryCaptureNowFeature());

            AddMode(Photo);
            AddMode(Video);
            AddMode(Gif);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            photogrammetryTakes = 0;
            BasisSettingsDefaults.ShowPhotogrammetryButton.OnChanged -= OnPhotogrammetryShown;
            BasisSettingsDefaults.ShowPhotogrammetryButton.OnChanged += OnPhotogrammetryShown;
            RefreshPhotogrammetry();
            BasisDeviceManagement.OnBootModeChanged -= OnBootModeChanged;
            BasisDeviceManagement.OnBootModeChanged += OnBootModeChanged;
            RefreshDirectToScreen();
        }
        private static void OnBootModeChanged(string mode) => RefreshDirectToScreen();
        private static void OnPhotogrammetryShown(bool shown) => RefreshPhotogrammetry();

        /// <summary>Offers photogrammetry while its setting is on. Turned off during a take, it stays until that is saved.</summary>
        internal static void RefreshPhotogrammetry()
        {
            bool shown = modes.Contains(Photogrammetry), offered = BasisSettingsDefaults.ShowPhotogrammetryButton.RawValue || (shown && photogrammetryTakes > 0);
            if (offered && Find(Photogrammetry.Name) == null)
            {
                AddMode(Photogrammetry);
            }
            else if (!offered && shown)
            {
                RemoveMode(Photogrammetry.Name);
            }
        }
        /// <summary>Offers Direct To Screen while the player is in VR.</summary>
        public static void RefreshDirectToScreen()
        {
            bool offered = BasisCameraDirectToScreen.IsSupported && BasisCameraDirectToScreen.IsInVR;
            OfferDirectToScreen(Photo, offered);
            OfferDirectToScreen(Video, offered);
            OfferDirectToScreen(Gif, offered);
            OfferDirectToScreen(Photogrammetry, offered);
        }
        private static void OfferDirectToScreen(CaptureMode mode, bool offered)
        {
            bool shown = false;
            for (int Index = 0; Index < mode.Features.Count; Index++)
            {
                shown |= mode.Features[Index] == directToScreen;
            }
            if (offered && !shown)
            {
                mode.AddFeature(directToScreen);
            }
            else if (!offered && shown)
            {
                mode.RemoveFeature(directToScreen.Name);
            }
        }
        internal static void PhotogrammetryStarted() => photogrammetryTakes++;
        internal static void PhotogrammetryEnded()
        {
            photogrammetryTakes = Mathf.Max(0, photogrammetryTakes - 1);
            RefreshPhotogrammetry();
        }

        private static void AddShared(CaptureMode mode)
        {
            mode.AddFeature(Selfie);
            mode.AddFeature(Rotate);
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
        internal static bool IsBuiltIn(CaptureMode mode) => mode == Photo || mode == Video || mode == Gif || mode == Photogrammetry;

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

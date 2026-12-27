using Basis.BasisUI;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>The presets from the settings panel. Each sets up the whole camera, not only the picture.</summary>
    internal sealed class PresetsDrawer : CameraDrawerPage
    {
        private const int PerColumn = 4;

        public override string Name => "Presets";
        public override int Order => -30;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.modePreset", spriteName = "Setting/Presets" };
        public override void Build(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            int added = 0;
            foreach (BasisCameraMode mode in BasisCameraModes.Ordered)
            {
                // Custom is what the camera is called once it matches no preset, so there is nothing to apply.
                if (mode == BasisCameraMode.Custom)
                {
                    continue;
                }
                if (added % PerColumn == 0)
                {
                    content.AddColumn();
                }
                added++;
                string title = BasisLocalization.Get(BasisCameraModes.Get(mode).TitleKey);
                content.AddWideButton(() => new FocusableButtonState { label = title, isFocused = camera.CameraMode == mode && camera.MatchesCameraMode(mode) }, () =>
                {
                    camera.ApplyCameraMode(mode);
                    content.Screen.ShowMessage(title);
                }, () => !camera.CaptureMode.IsBusy(camera));
            }
        }
    }

    /// <summary>What the camera can see. The same list as Render Layers in the settings panel.</summary>
    internal sealed class LayersDrawer : CameraDrawerPage
    {
        private const int LayerCount = 32;

        public override string Name => "Layers";
        public override int Order => -5;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.renderLayers", spriteName = "Setting/Layers" };
        public override void Build(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            for (int Index = 0; Index < LayerCount; Index++)
            {
                if (!BasisCameraCaptureLayers.IsUserTogglable(Index))
                {
                    continue;
                }
                int layer = Index;
                string title = BasisLocalization.GetLayerName(layer);
                content.AddWideButton(() => new FocusableButtonState { label = title, isFocused = camera.IsCaptureLayerEnabled(layer) }, () => camera.SetCaptureLayerEnabled(layer, !camera.IsCaptureLayerEnabled(layer)));
            }
        }
    }

    /// <summary>The grading controls people reach for while framing. The settings panel has the rest.</summary>
    internal sealed class ColourDrawer : CameraDrawerPage
    {
        private const float Range = 100f, Step = 5f;

        private readonly BasisHandHeldCameraUI.CameraSettings _defaults = new BasisHandHeldCameraUI.CameraSettings();

        public override string Name => "Colour";
        public override int Order => -20;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "camera.colour", spriteName = "Setting/Colour" };
        public override bool IsAvailable(BasisHandHeldCamera camera) => camera.MetaData.colorAdjustments != null;
        public override void Build(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            content.AddSlider("camera.contrast", -Range, Range, Step, () => Contrast(camera), value => camera.HandHeld.ChangeContrast(value), true);
            content.AddSlider("camera.saturation", -Range, Range, Step, () => Saturation(camera), value => camera.HandHeld.ChangeSaturation(value), true);
            content.AddSlider("camera.warmth", -Range, Range, Step, () => Warmth(camera), value => camera.HandHeld.ChangeWhiteBalanceTemperature(value), true);
            content.AddReset(() => Contrast(camera) != _defaults.contrast || Saturation(camera) != _defaults.saturation || Warmth(camera) != _defaults.whiteBalanceTemperature, () =>
            {
                camera.HandHeld.ChangeContrast(_defaults.contrast);
                camera.HandHeld.ChangeSaturation(_defaults.saturation);
                camera.HandHeld.ChangeWhiteBalanceTemperature(_defaults.whiteBalanceTemperature);
            });
        }
        private static float Contrast(BasisHandHeldCamera camera) => camera.MetaData.colorAdjustments != null ? camera.MetaData.colorAdjustments.contrast.value : 0f;
        private static float Saturation(BasisHandHeldCamera camera) => camera.MetaData.colorAdjustments != null ? camera.MetaData.colorAdjustments.saturation.value : 0f;
        private static float Warmth(BasisHandHeldCamera camera) => camera.MetaData.whiteBalance != null ? camera.MetaData.whiteBalance.temperature.value : 0f;
    }

    internal sealed class EffectsDrawer : CameraDrawerPage
    {
        private const float MostBloom = 5f, BloomStep = 0.1f, Percent = 100f, PercentStep = 5f;

        private readonly float _defaultBloom = new BasisHandHeldCameraUI.CameraSettings().bloomIntensity;

        public override string Name => "Effects";
        public override int Order => -10;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = "settings.perf.group.effects", spriteName = "Setting/Effects" };
        public override bool IsAvailable(BasisHandHeldCamera camera) => camera.MetaData.bloom != null;
        public override void Build(CameraDrawerContent content)
        {
            BasisHandHeldCamera camera = content.Camera;
            content.AddSlider("camera.section.bloom", 0f, MostBloom, BloomStep, () => Bloom(camera), value => camera.HandHeld.ChangeBloomIntensity(value));
            content.AddSlider("camera.section.vignette", 0f, Percent, PercentStep, () => Vignette(camera), value => camera.HandHeld.ChangeVignette(value / Percent), true);
            content.AddSlider("camera.section.filmGrain", 0f, Percent, PercentStep, () => Grain(camera), value => camera.HandHeld.ChangeFilmGrain(value / Percent), true);
            content.AddReset(() => Bloom(camera) != _defaultBloom || Vignette(camera) != 0f || Grain(camera) != 0f, () =>
            {
                camera.HandHeld.ChangeBloomIntensity(_defaultBloom);
                camera.HandHeld.ChangeVignette(0f);
                camera.HandHeld.ChangeFilmGrain(0f);
            });
        }
        private float Bloom(BasisHandHeldCamera camera) => camera.MetaData.bloom != null ? camera.MetaData.bloom.intensity.value : _defaultBloom;
        private static float Vignette(BasisHandHeldCamera camera) => camera.MetaData.vignette != null ? Mathf.Round(camera.MetaData.vignette.intensity.value * Percent) : 0f;
        private static float Grain(BasisHandHeldCamera camera) => camera.MetaData.filmGrain != null ? Mathf.Round(camera.MetaData.filmGrain.intensity.value * Percent) : 0f;
    }
}

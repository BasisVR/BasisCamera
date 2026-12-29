using Basis.BasisUI;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>What sits with the exposure slider: auto exposure, what it meters, the brightness it aims for, and the flash.</summary>
    public partial class HandheldCameraScreen
    {
        private const float Percent = 100f, TargetStep = 5f;
        private static readonly string[] MeteringKeys = { "camera.metering.average", "camera.metering.centre", "camera.metering.spot" };

        private CameraDrawerContent _exposureContent;

        private void BuildExposure()
        {
            Transform drawer = _exposure.transform.parent;
            if (_exposureContent != null)
            {
                Discard(_exposureContent.Root.gameObject);
            }
            RectTransform root = (RectTransform)new GameObject("Metering", typeof(RectTransform)) { layer = drawer.gameObject.layer }.transform;
            root.SetParent(drawer, false);
            _exposureParts.Keep(1);
            _exposureParts.AddColumn(root);

            BasisHandHeldCamera camera = _camera;
            BasisHandHeldCameraUI.CameraSettings defaults = new BasisHandHeldCameraUI.CameraSettings();
            CameraDrawerContent content = new CameraDrawerContent(camera, this, _exposureParts, root, _sliderPrefab, _drawerButtonPrefab);
            string auto = BasisLocalization.Get("camera.autoBrightness");
            content.AddWideButton(() => new FocusableButtonState { label = auto, isFocused = camera.autoBrightnessEnabled }, () => camera.SetAutoBrightnessEnabled(!camera.autoBrightnessEnabled),
                standard: ControlDefault.Switch("camera.autoBrightness", () => camera.autoBrightnessEnabled, defaults.autoBrightness, camera.SetAutoBrightnessEnabled));
            string Metering(int metering) => BasisLocalization.Get(MeteringKeys[Mathf.Clamp(metering, 0, MeteringKeys.Length - 1)]);
            ControlDefault meter = new ControlDefault("camera.autoBrightness.metering", () => Metering(camera.autoBrightnessMetering), () => Metering(defaults.autoBrightnessMetering), () => camera.SetAutoBrightnessMetering(defaults.autoBrightnessMetering));
            for (int Index = 0; Index < MeteringKeys.Length; Index++)
            {
                int metering = Index;
                string title = BasisLocalization.Get(MeteringKeys[Index]);
                content.AddWideButton(() => new FocusableButtonState { label = title, isFocused = camera.autoBrightnessEnabled && camera.autoBrightnessMetering == metering }, () => camera.SetAutoBrightnessMetering(metering), () => camera.autoBrightnessEnabled, standard: meter);
            }
            string flash = BasisLocalization.Get("camera.body.flash");
            content.AddWideButton(() => new FocusableButtonState { label = flash, isFocused = camera.FlashEnabled }, () => camera.SetFlashEnabled(!camera.FlashEnabled), shown: () => camera.BodyTraits.HasFlash,
                standard: ControlDefault.Switch("camera.body.flash", () => camera.FlashEnabled, defaults.flashEnabled, camera.SetFlashEnabled));
            content.AddReset(() => camera.HandHeld.ExposureIndex != defaults.exposureIndex || camera.autoBrightnessEnabled != defaults.autoBrightness, () =>
            {
                camera.HandHeld.ChangeExposureCompensation(defaults.exposureIndex);
                camera.SetAutoBrightnessEnabled(defaults.autoBrightness);
                camera.SetAutoBrightnessMetering(defaults.autoBrightnessMetering);
                camera.SetAutoBrightnessTarget(defaults.autoBrightnessTarget);
            });
            // Last, and only with the meter, so that turning the meter on moves no button from under the pointer.
            content.AddSlider("camera.autoBrightness.target", BasisCameraMetering.MinTarget * Percent, BasisCameraMetering.MaxTarget * Percent, TargetStep, () => Mathf.Round(camera.autoBrightnessTarget * Percent), value => camera.SetAutoBrightnessTarget(value / Percent), true, () => camera.autoBrightnessEnabled, standard: () => Mathf.Round(defaults.autoBrightnessTarget * Percent));
            _exposureContent = content;

            _backdrop.Assign(root);
        }
    }
}

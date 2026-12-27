using Basis.BasisUI;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.HandheldCameraSystem
{
    /// <summary>What sits beside the exposure slider: auto exposure, what it meters, the brightness it aims for, and the flash.</summary>
    public partial class HandheldCameraScreen
    {
        private const float Percent = 100f, TargetStep = 5f;
        private static readonly string[] MeteringKeys = { "camera.metering.average", "camera.metering.centre", "camera.metering.spot" };

        private CameraDrawerContent _exposureContent;
        private FocusableButton _flash;
        private SliderField _targetBrightness;

        private void BuildExposure()
        {
            Transform drawer = _exposure.transform.parent;
            if (_exposureContent != null)
            {
                Discard(_exposureContent.Root.gameObject);
            }
            GameObject row = new GameObject("Metering", typeof(RectTransform), typeof(HorizontalLayoutGroup)) { layer = drawer.gameObject.layer };
            row.transform.SetParent(drawer, false);
            HorizontalLayoutGroup group = row.GetComponent<HorizontalLayoutGroup>(), outer = drawer.GetComponent<HorizontalLayoutGroup>();
            group.spacing = outer.spacing;
            group.childAlignment = outer.childAlignment;
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = group.childForceExpandHeight = false;

            BasisHandHeldCamera camera = _camera;
            BasisHandHeldCameraUI.CameraSettings defaults = new BasisHandHeldCameraUI.CameraSettings();
            CameraDrawerContent content = new CameraDrawerContent(camera, this, (RectTransform)row.transform, _sliderPrefab, _drawerButtonPrefab);
            string auto = BasisLocalization.Get("camera.autoBrightness");
            content.AddWideButton(() => new FocusableButtonState { label = auto, isFocused = camera.autoBrightnessEnabled }, () => camera.SetAutoBrightnessEnabled(!camera.autoBrightnessEnabled));
            for (int Index = 0; Index < MeteringKeys.Length; Index++)
            {
                int metering = Index;
                string title = BasisLocalization.Get(MeteringKeys[Index]);
                content.AddWideButton(() => new FocusableButtonState { label = title, isFocused = camera.autoBrightnessEnabled && camera.autoBrightnessMetering == metering }, () => camera.SetAutoBrightnessMetering(metering), () => camera.autoBrightnessEnabled);
            }
            string reset = BasisLocalization.Get("ui.reset");
            content.AddWideButton(() => new FocusableButtonState { label = reset }, () =>
            {
                camera.HandHeld.ChangeExposureCompensation(defaults.exposureIndex);
                camera.SetAutoBrightnessEnabled(defaults.autoBrightness);
                camera.SetAutoBrightnessMetering(defaults.autoBrightnessMetering);
                camera.SetAutoBrightnessTarget(defaults.autoBrightnessTarget);
            }, () => camera.HandHeld.ExposureIndex != defaults.exposureIndex || camera.autoBrightnessEnabled != defaults.autoBrightness);
            string flash = BasisLocalization.Get("camera.body.flash");
            _flash = content.AddWideButton(() => new FocusableButtonState { label = flash, isFocused = camera.FlashEnabled }, () => camera.SetFlashEnabled(!camera.FlashEnabled));
            _targetBrightness = content.AddSlider("camera.autoBrightness.target", BasisCameraMetering.MinTarget * Percent, BasisCameraMetering.MaxTarget * Percent, TargetStep, () => Mathf.Round(camera.autoBrightnessTarget * Percent), value => camera.SetAutoBrightnessTarget(value / Percent), true);
            _exposureContent = content;
            ShowExposureChoices();

            _backdrop.Assign(row.transform);
            content.SetContentRotation(Quaternion.Euler(0f, 0f, _angle));
        }
        /// <summary>The target comes last and only with the meter, so that turning the meter on moves no button from under the pointer.</summary>
        private void ShowExposureChoices()
        {
            SetShown(_flash.gameObject, _camera.BodyTraits.HasFlash);
            SetShown(_targetBrightness.gameObject, _camera.autoBrightnessEnabled);
        }
        private static void SetShown(GameObject target, bool shown)
        {
            if (target.activeSelf != shown)
            {
                target.SetActive(shown);
            }
        }
    }
}

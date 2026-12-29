using System.Collections.Generic;
using UnityEngine;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>The photo countdown, and how the controls on the camera's screen rest.</summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private PanelDropdown _countdownDropdown, _fadeButtonsDropdown, _closeDrawersDropdown;
        private PanelSlider _fadeToSlider;
        private int _lastCountdown;

        private void BuildCountdownRow(RectTransform content)
        {
            _countdownDropdown = BuildSecondsRow(content, "camera.photoCountdown", BasisCameraTimes.Countdowns, null, BasisCameraTimes.DefaultCountdown);
            _countdownDropdown.OnValueChanged = _ => _activeCamera?.SetPhotoCountdown(Chosen(_countdownDropdown, BasisCameraTimes.Countdowns));
            _lastCountdown = 0;
        }

        private void BuildScreenRestRows(RectTransform content)
        {
            _fadeButtonsDropdown = BuildSecondsRow(content, "camera.fadeButtons", BasisCameraTimes.FadeAfter, "ui.option.off", BasisCameraTimes.DefaultFadeAfter);
            _fadeButtonsDropdown.OnValueChanged = _ =>
            {
                _activeCamera?.SetButtonFadeAfter(Chosen(_fadeButtonsDropdown, BasisCameraTimes.FadeAfter));
                RefreshFadeToVisibility();
            };

            _fadeToSlider = PanelSlider.CreateNew(content);
            _fadeToSlider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(
                BasisLocalization.Get("camera.fadeButtons.to"), BasisCameraTimes.MinFadeTo * 0.01f, BasisCameraTimes.MaxFadeTo * 0.01f, false, 2, ValueDisplayMode.percentageFromZero));
            _fadeToSlider.Descriptor.SetTooltip(BasisLocalization.Get("camera.fadeButtons.to.description"));
            _fadeToSlider.SetResetDefault(BasisCameraTimes.DefaultFadeTo * 0.01f);
            _fadeToSlider.OnValueChanged = v => _activeCamera?.SetButtonFadeTo(Mathf.RoundToInt(v * 100f));

            _closeDrawersDropdown = BuildSecondsRow(content, "camera.closeDrawers", BasisCameraTimes.CloseAfter, "camera.closeDrawers.never", BasisCameraTimes.DefaultCloseAfter);
            _closeDrawersDropdown.OnValueChanged = _ => _activeCamera?.SetDrawerCloseAfter(Chosen(_closeDrawersDropdown, BasisCameraTimes.CloseAfter));
            SeedTimeRows();
        }

        private static PanelDropdown BuildSecondsRow(RectTransform content, string key, int[] seconds, string neverKey, int standard)
        {
            List<string> labels = new List<string>(seconds.Length);
            for (int Index = 0; Index < seconds.Length; Index++)
            {
                labels.Add(BasisCameraTimes.Label(seconds[Index], neverKey));
            }
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(content);
            dropdown.Descriptor.SetTitle(BasisLocalization.Get(key));
            dropdown.Descriptor.SetTooltip(BasisLocalization.Get(key + ".description"));
            dropdown.AssignEntries(BasisCameraTimes.Entries(seconds), labels);
            dropdown.SetResetDefault(BasisCameraTimes.Entry(standard));
            return dropdown;
        }
        private static int Chosen(PanelDropdown dropdown, int[] seconds) => seconds[Mathf.Clamp(dropdown.Index, 0, seconds.Length - 1)];

        private void ForgetTimeRows()
        {
            _countdownDropdown = _fadeButtonsDropdown = _closeDrawersDropdown = null;
            _fadeToSlider = null;
            _lastCountdown = 0;
        }

        private void SeedTimeRows()
        {
            if (_activeCamera == null)
            {
                return;
            }
            _fadeButtonsDropdown?.SetValueWithoutNotify(BasisCameraTimes.Entry(_activeCamera.ButtonFadeAfter));
            _fadeToSlider?.SetValueWithoutNotify(_activeCamera.ButtonFadeTo * 0.01f);
            _closeDrawersDropdown?.SetValueWithoutNotify(BasisCameraTimes.Entry(_activeCamera.DrawerCloseAfter));
            RefreshFadeToVisibility();
        }

        /// <summary>The button on the camera changes it while the panel is open.</summary>
        private void SyncCountdownRow()
        {
            if (_countdownDropdown == null || _activeCamera == null || _lastCountdown == _activeCamera.PhotoCountdownSeconds)
            {
                return;
            }
            _lastCountdown = _activeCamera.PhotoCountdownSeconds;
            _countdownDropdown.SetValueWithoutNotify(BasisCameraTimes.Entry(_lastCountdown));
        }

        private void RefreshFadeToVisibility()
        {
            if (_fadeToSlider == null)
            {
                return;
            }
            _fadeToSlider.gameObject.SetActive(_activeCamera == null || _activeCamera.ButtonFadeAfter != BasisCameraTimes.Never);
            RefreshSearch();
            ForceLayoutRebuild(_handlingGroup);
        }
    }
}

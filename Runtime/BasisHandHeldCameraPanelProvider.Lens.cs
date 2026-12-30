using System.Collections.Generic;
using UnityEngine;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>The physical camera's switch and its film, under the lens.</summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private PanelToggle _physicalToggle;
        private PanelDropdown _filmFormatDropdown;
        private PanelElementDescriptor _bodyFilmNotice;
        private bool? _lastPhysical, _lastBodyFilm;
        private Vector2 _lastFilm;
        private PanelSlider _breathingSlider;
        private float _lastBreathing = float.NaN, _lastShutterAngle = float.NaN;

        private static List<string> FilmLabels()
        {
            List<string> labels = new List<string>(BasisCameraFilm.Formats.Length + 1);
            for (int Index = 0; Index < BasisCameraFilm.Formats.Length; Index++)
            {
                labels.Add($"{BasisLocalization.Get(BasisCameraFilm.Formats[Index].Key)}, {BasisCameraFilm.Formats[Index].Size} mm");
            }
            labels.Add(BasisLocalization.Get(BasisCameraFilm.CustomKey));
            return labels;
        }

        private void BuildPhysicalCamera(RectTransform content)
        {
            _physicalToggle = PanelToggle.CreateNewEntry(content);
            _physicalToggle.Descriptor.SetTitle(BasisLocalization.Get(BasisCameraFilm.PhysicalKey));
            _physicalToggle.Descriptor.SetTooltip(BasisLocalization.Get(BasisCameraFilm.PhysicalKey + ".description"));
            _physicalToggle.OnValueChanged = on => _activeCamera?.SetPhysicalCamera(on);

            _filmFormatDropdown = PanelDropdown.CreateNewEntry(content);
            _filmFormatDropdown.Descriptor.SetTitle(BasisLocalization.Get(BasisCameraFilm.FormatKey));
            _filmFormatDropdown.Descriptor.SetTooltip(BasisLocalization.Get(BasisCameraFilm.FormatKey + ".description"));
            _filmFormatDropdown.AssignEntries(FilmLabels());
            _filmFormatDropdown.OnValueChanged = _ =>
            {
                if (_activeCamera != null && _filmFormatDropdown != null)
                {
                    _activeCamera.SetFilmFormat(_filmFormatDropdown.Index);
                    _lastPhysical = null;
                }
            };

            _bodyFilmNotice = BuildRecordingStatusCard(content, BasisCameraFilm.BodyKey, null);
            _breathingSlider = PanelSlider.CreateNew(content);
            _breathingSlider.SetSliderSettings(PanelSlider.SliderSettings.Percentage(BasisLocalization.Get(BasisCameraFilm.BreathingKey)));
            _breathingSlider.Descriptor.SetTooltip(BasisLocalization.Get(BasisCameraFilm.BreathingKey + ".description"));
            _breathingSlider.OnValueChanged = v =>
            {
                if (_activeCamera != null)
                {
                    _activeCamera.FocusBreathing = v / 100f;
                    _lastBreathing = v;
                }
            };
            _lastPhysical = _lastBodyFilm = null;
            _lastBreathing = float.NaN;
        }
        /// <summary>Beside the amount of motion blur, what a film camera's shutter would be set to for it.</summary>
        private void ShowShutterAngle()
        {
            if (_motionBlurSlider == null)
            {
                return;
            }
            float angle = _activeCamera.PhysicalCamera ? Mathf.Round(BasisCameraFilm.ShutterAngle(_motionBlurSlider.Value)) : -1f;
            if (angle == _lastShutterAngle)
            {
                return;
            }
            _lastShutterAngle = angle;
            string title = BasisLocalization.Get("camera.motionBlur");
            _motionBlurSlider.Descriptor.SetTitle(angle < 0f ? title : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} ({1:0}\u00b0)", title, angle));
        }

        private void SyncPhysicalCamera()
        {
            bool physical = _activeCamera.PhysicalCamera, bodyFilm = _activeCamera.BodyHasFilm;
            Vector2 film = _activeCamera.OwnFilm;
            ShowShutterAngle();
            if (_breathingSlider != null)
            {
                SyncSlider(_breathingSlider, Mathf.Round(_activeCamera.FocusBreathing * 100f), ref _lastBreathing);
            }
            if (_physicalToggle == null || (physical == _lastPhysical && bodyFilm == _lastBodyFilm && film == _lastFilm))
            {
                return;
            }
            bool changed = physical != _lastPhysical;
            _lastPhysical = physical;
            _lastBodyFilm = bodyFilm;
            _lastFilm = film;
            _physicalToggle.SetValueWithoutNotify(physical);
            int format = BasisCameraFilm.IndexOf(film);
            _filmFormatDropdown.SetValueWithoutNotify(FilmLabels()[format < 0 ? BasisCameraFilm.Formats.Length : format]);
            _filmFormatDropdown.gameObject.SetActive(physical && !bodyFilm);
            _bodyFilmNotice.gameObject.SetActive(physical && bodyFilm);
            _breathingSlider.gameObject.SetActive(physical);
            ForceLayoutRebuild(_lensGroup);
            if (changed)
            {
                RefreshDoFModeVisibility();
            }
        }

        private void ForgetPhysicalCamera()
        {
            _physicalToggle = null;
            _filmFormatDropdown = null;
            _bodyFilmNotice = null;
            _breathingSlider = null;
        }
    }
}

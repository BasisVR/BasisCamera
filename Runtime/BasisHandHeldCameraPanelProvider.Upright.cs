using System.Collections.Generic;
using UnityEngine;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>Upright Pictures, and how an upright one lands in a stream.</summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private PanelDropdown _uprightPicturesDropdown, _streamFitDropdown;

        private void BuildUprightPicturesRow(RectTransform content)
        {
            _uprightPicturesDropdown = BuildKeyedRow(content, "camera.uprightPictures", BasisCameraUpright.PictureKeys);
            _uprightPicturesDropdown.OnValueChanged = _ => _activeCamera?.SetUprightPictures(BasisCameraUpright.SanitizePictures(_uprightPicturesDropdown.Index));
        }

        private void BuildStreamFitRow(RectTransform content)
        {
            _streamFitDropdown = BuildKeyedRow(content, "camera.streamFit", BasisCameraUpright.StreamFitKeys);
            _streamFitDropdown.OnValueChanged = _ => _activeCamera?.SetStreamFit(BasisCameraUpright.SanitizeStreamFit(_streamFitDropdown.Index));
        }

        private static PanelDropdown BuildKeyedRow(RectTransform content, string key, string[] entryKeys)
        {
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(content);
            dropdown.Descriptor.SetTitle(BasisLocalization.Get(key));
            dropdown.Descriptor.SetTooltip(BasisLocalization.Get(key + ".description"));
            dropdown.AssignLocalizedEntries(new List<string>(entryKeys), new List<string>(entryKeys));
            dropdown.SetResetDefault(entryKeys[0]);
            return dropdown;
        }

        private void ForgetUprightRows()
        {
            _uprightPicturesDropdown = null;
            _streamFitDropdown = null;
        }

        private void SeedUprightRows()
        {
            _uprightPicturesDropdown?.SetValueWithoutNotify(BasisCameraUpright.PictureKeys[(int)_activeCamera.UprightPictures]);
            _streamFitDropdown?.SetValueWithoutNotify(BasisCameraUpright.StreamFitKeys[(int)_activeCamera.StreamFit]);
        }
    }
}

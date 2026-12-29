using System.Collections.Generic;
using UnityEngine;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>The same turn as the Rotate button on the camera, to be set outright.</summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private PanelDropdown _rotateDropdown;
        private int _lastQuarterTurns = -1;

        private void BuildRotateRow(RectTransform content)
        {
            _rotateDropdown = PanelDropdown.CreateNewEntry(content);
            _rotateDropdown.Descriptor.SetTitle(BasisLocalization.Get("camera.rotate"));
            _rotateDropdown.Descriptor.SetTooltip(BasisLocalization.Get("camera.rotate.description"));
            _rotateDropdown.AssignEntries(new List<string>(BasisHandHeldCameraInteractable.QuarterTurnNames));
            _rotateDropdown.SetResetDefault(BasisHandHeldCameraInteractable.QuarterTurnNames[0]);
            _rotateDropdown.OnValueChanged = _ => _activeCamera?.SetQuarterTurns(Mathf.Max(0, _rotateDropdown.Index));
            _lastQuarterTurns = -1;
        }

        private void ForgetRotateRow()
        {
            _rotateDropdown = null;
            _lastQuarterTurns = -1;
        }

        /// <summary>The button on the camera changes it while the panel is open.</summary>
        private void SyncRotateRow()
        {
            if (_rotateDropdown == null || _activeCamera == null || _lastQuarterTurns == _activeCamera.QuarterTurns)
            {
                return;
            }
            _lastQuarterTurns = _activeCamera.QuarterTurns;
            _rotateDropdown.SetValueWithoutNotify(BasisHandHeldCameraInteractable.QuarterTurnNames[_lastQuarterTurns]);
        }
    }
}

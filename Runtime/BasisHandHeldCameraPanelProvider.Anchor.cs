using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using System.Globalization;
using Basis.Cinematics;
using UnityEngine;
using CameraAnchorKind = BasisHandHeldCameraInteractable.CameraAnchorKind;
using CameraPinSpace = BasisHandHeldCameraInteractable.CameraPinSpace;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>
    /// The rows the two anchor modifiers read: what the camera rides or looks at, and how it is riding it. Both slots write
    /// the one anchor, so only the first of them that reads it shows the picker.
    /// </summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private PanelDropdown _anchorTargetDropdown;
        private PanelDropdown _aimAnchorTargetDropdown;

        private readonly List<BasisCameraPropTargets.Entry> _anchorTargetProps = new List<BasisCameraPropTargets.Entry>();
        private int _anchorPropsVersion = -1;
        private string _lastAnchorProp;

        /// <summary>Counts spawns and removals, so each target list knows when its props are out of date.</summary>
        private int _propsVersion;

        /// <summary>
        /// Whether the target dropdown has ever been given entries. The first build is never
        /// optional: an empty roster and an empty list agree that nothing moved, and the dropdown
        /// would keep the placeholder rows its prefab shipped with — which is what a solo instance
        /// looks like, and clicking one of those rows is the crash this flag exists to stop.
        /// </summary>
        private bool _anchorTargetsBuilt;

        private CameraPinSpace _lastAnchorSpace = (CameraPinSpace)(-1);

        private const string AnchorTargetNoneKey = "camera.anchorTarget.none";
        private const string PropEntryPrefix = "prop:";

        private void OnSpawnRegistryChanged(
            BasisRuntimeSpawnRegistry.RegistryChangeType change, BasisRuntimeSpawnRegistry.SpawnInstance instance)
        {
            _propsVersion++;
        }

        private void BuildAnchorRows(RectTransform content)
        {
            BasisRuntimeSpawnRegistry.OnRegistryChanged -= OnSpawnRegistryChanged;
            BasisRuntimeSpawnRegistry.OnRegistryChanged += OnSpawnRegistryChanged;
            _propsVersion++;

            _anchorTargetDropdown = BuildAnchorTargetDropdown(content);
        }

        private PanelDropdown BuildAnchorTargetDropdown(RectTransform content)
        {
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(content);
            dropdown.Descriptor.SetTitle(BasisLocalization.Get("camera.anchorTarget"));
            dropdown.Descriptor.SetTooltip(BasisLocalization.Get("camera.anchorTarget.description"));
            dropdown.OnValueChanged = _ => OnAnchorTargetPicked(dropdown);
            _anchorTargetsBuilt = false;
            return dropdown;
        }

        /// <summary>
        /// Applies a target-dropdown selection. Row 0 is "nothing", which leaves the camera holding
        /// where it is.
        /// </summary>
        private void OnAnchorTargetPicked(PanelDropdown dropdown)
        {
            if (_activeCamera == null) return;

            List<string> entries = dropdown.Entries;
            int index = dropdown.Index;
            if (entries == null || index < 0 || index >= entries.Count) return;

            string entry = entries[index];
            if (entry == AnchorTargetNoneKey)
            {
                _activeCamera.ClearAnchorTarget();
            }
            else if (entry.StartsWith(PropEntryPrefix, System.StringComparison.Ordinal))
            {
                _activeCamera.SetAnchorToProp(entry.Substring(PropEntryPrefix.Length));
            }

            _activeCamera.SettleAnchorFrame();
            SeedAnchorTargets();
            RefreshAnchorRows();
        }

        private static bool IsOpen(PanelDropdown dropdown)
            => dropdown != null && dropdown.DropdownComponent != null && dropdown.DropdownComponent.IsExpanded;

        private void SeedAnchorTargets()
        {
            List<string> entries = _anchorTargetDropdown?.Entries;
            if (entries == null || entries.Count == 0 || _activeCamera == null) return;

            string selected = entries[SelectedAnchorRow(entries)];
            _anchorTargetDropdown.SetValueWithoutNotify(selected);
            _aimAnchorTargetDropdown?.SetValueWithoutNotify(selected);
        }

        /// <summary>
        /// Rebuilds the target list against the spawned props. Same rules as the follow roster: never
        /// while the list is open, and the first build is unconditional.
        /// </summary>
        private void RefreshAnchorTargets()
        {
            if (_anchorTargetDropdown == null || _activeCamera == null) return;

            if (IsOpen(_anchorTargetDropdown) || IsOpen(_aimAnchorTargetDropdown)) return;

            bool propsChanged = _anchorPropsVersion != _propsVersion;
            if (propsChanged)
            {
                _anchorPropsVersion = _propsVersion;
                BasisCameraPropTargets.Collect(_anchorTargetProps);
            }

            if (_anchorTargetsBuilt && !propsChanged)
            {
                if (_lastAnchorProp != _activeCamera.AnchorPropId)
                {
                    _lastAnchorProp = _activeCamera.AnchorPropId;
                    SeedAnchorTargets();
                }
                return;
            }
            _anchorTargetsBuilt = true;

            var entries = new List<string>();
            var labels = new List<string>();

            entries.Add(AnchorTargetNoneKey);
            labels.Add(BasisLocalization.Get(AnchorTargetNoneKey));

            for (int Index = 0; Index < _anchorTargetProps.Count; Index++)
            {
                entries.Add(PropEntryPrefix + _anchorTargetProps[Index].Id);
                labels.Add(_anchorTargetProps[Index].Label);
            }

            _anchorTargetDropdown.AssignEntries(entries, labels);
            _aimAnchorTargetDropdown?.AssignEntries(new List<string>(entries), new List<string>(labels));
            SeedAnchorTargets();
            ForceLayoutRebuild(_positionGroup);
            ForceLayoutRebuild(_rotationGroup);
        }

        private int SelectedAnchorRow(List<string> entries)
            => Mathf.Max(0, entries.IndexOf(PropEntryPrefix + _activeCamera.AnchorPropId));

        private void RefreshAnchorRows()
        {
            BasisCameraModifierStack stack = Stack;
            if (_activeCamera == null || stack == null) return;

            RefreshAnchorTargets();

            bool rides = stack.positionModifier == BasisCameraPositionModifier.AttachedToAnchor;

            _anchorTargetDropdown?.gameObject.SetActive(rides);
            _aimAnchorTargetDropdown?.gameObject.SetActive(!rides && stack.rotationModifier == BasisCameraRotationModifier.LookAtAnchor);

            ForceLayoutRebuild(_positionGroup);
            ForceLayoutRebuild(_rotationGroup);
        }

        /// <summary>Follows an anchor moved by something else: a camera mode applied, or a prop destroyed under the panel.</summary>
        private void TickAnchorRows()
        {
            if (_activeCamera == null) return;

            RefreshAnchorTargets();

            if (_lastAnchorSpace != _activeCamera.PinSpace)
            {
                _lastAnchorSpace = _activeCamera.PinSpace;
                RefreshAnchorRows();
            }
        }

        // ---- A camera placed by numbers ----------------------------------------------------------

        [NoAutoStaticsCleanup] private static readonly string[] CustomPositionKeys =
        {
            "camera.customPositionX", "camera.customPositionY", "camera.customPositionZ",
        };
        [NoAutoStaticsCleanup] private static readonly string[] CustomRotationKeys =
        {
            "camera.customTilt", "camera.customPan", "camera.customRoll",
        };

        private readonly PanelTextField[] _customPositionFields = new PanelTextField[3];
        private readonly PanelSlider[] _customRotationSliders = new PanelSlider[3];
        private Vector3 _shownPosition;
        private Vector3 _shownRotation;
        private Vector3 _shownAnchorOffset;

        private void BuildCustomPositionRows(RectTransform content)
        {
            for (int Index = 0; Index < CustomPositionKeys.Length; Index++)
            {
                int axis = Index;
                PanelTextField field = PanelTextField.CreateNewEntry(content);
                field.Descriptor.SetTitle(BasisLocalization.Get(CustomPositionKeys[axis]));
                field.Descriptor.SetTooltip(BasisLocalization.Get("camera.customPosition.description"));
                field.OnValueChanged = text => OnCustomPositionTyped(axis, text);
                _customPositionFields[axis] = field;
            }
            _shownPosition = Unshown;
        }

        /// <summary>A number moves the camera; anything else is put back to where it stands.</summary>
        private void OnCustomPositionTyped(int axis, string text)
        {
            if (Stack == null) return;

            if (float.TryParse(text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && float.IsFinite(value))
            {
                if (text != FormatPosition(Stack.placement.position[axis]))
                {
                    Stack.placement.position[axis] = value;
                    _activeCamera.PlaceCamera(true, false);
                }
            }
            _shownPosition = Unshown;
        }

        private void BuildCustomRotationRows(RectTransform content)
        {
            for (int Index = 0; Index < CustomRotationKeys.Length; Index++)
            {
                int axis = Index;
                float limit = axis == 0 ? 90f : 180f;
                PanelSlider slider = PanelSlider.CreateNew(content);
                slider.SetSliderSettings(PanelSlider.SliderSettings.Degrees(
                    BasisLocalization.Get(CustomRotationKeys[axis]), -limit, limit, false, 1));
                slider.OnValueChanged = v =>
                {
                    if (Stack == null) return;
                    Stack.placement.rotation[axis] = v;
                    _activeCamera.PlaceCamera(false, true);
                };
                _customRotationSliders[axis] = slider;
            }
            _shownRotation = Unshown;
        }

        private static Vector3 Unshown => new Vector3(float.NaN, float.NaN, float.NaN);

        private static string FormatPosition(float metres) => metres.ToString("0.##", CultureInfo.InvariantCulture);

        private void RefreshPlacementRows()
        {
            BasisCameraModifierStack stack = Stack;
            if (stack == null) return;

            for (int Index = 0; Index < 3; Index++)
            {
                _customPositionFields[Index]?.gameObject.SetActive(stack.positionModifier == BasisCameraPositionModifier.Custom);
                _customRotationSliders[Index]?.gameObject.SetActive(stack.rotationModifier == BasisCameraRotationModifier.Custom);
            }
            _shownPosition = Unshown;
            _shownRotation = Unshown;
            _shownAnchorOffset = Unshown;
            TickPlacementRows();
        }

        /// <summary>Follows the camera as it is flown or carried. A field being typed in is left alone.</summary>
        private void TickPlacementRows()
        {
            BasisCameraModifierStack stack = Stack;
            if (stack == null) return;

            if (stack.positionModifier == BasisCameraPositionModifier.AttachedToAnchor && _shownAnchorOffset != stack.placement.anchorOffset)
            {
                _shownAnchorOffset = stack.placement.anchorOffset;
                _placeOffsetXSlider?.SetValueWithoutNotify(_shownAnchorOffset.x);
                _placeOffsetYSlider?.SetValueWithoutNotify(_shownAnchorOffset.y);
                _placeOffsetZSlider?.SetValueWithoutNotify(_shownAnchorOffset.z);
            }

            if (stack.positionModifier == BasisCameraPositionModifier.Custom && _shownPosition != stack.placement.position && !TypingPosition())
            {
                _shownPosition = stack.placement.position;
                for (int Index = 0; Index < 3; Index++)
                {
                    _customPositionFields[Index]?.SetValueWithoutNotify(FormatPosition(_shownPosition[Index]));
                }
            }

            if (stack.rotationModifier == BasisCameraRotationModifier.Custom && _shownRotation != stack.placement.rotation)
            {
                _shownRotation = stack.placement.rotation;
                for (int Index = 0; Index < 3; Index++)
                {
                    _customRotationSliders[Index]?.SetValueWithoutNotify(_shownRotation[Index]);
                }
            }
        }

        private bool TypingPosition()
        {
            for (int Index = 0; Index < 3; Index++)
            {
                PanelTextField field = _customPositionFields[Index];
                if (field != null && field._inputField != null && field._inputField.isFocused)
                {
                    return true;
                }
            }
            return false;
        }

        private void ClearAnchorReferences()
        {
            System.Array.Clear(_customPositionFields, 0, _customPositionFields.Length);
            System.Array.Clear(_customRotationSliders, 0, _customRotationSliders.Length);
            _anchorTargetDropdown = null;
            _aimAnchorTargetDropdown = null;
            BasisRuntimeSpawnRegistry.OnRegistryChanged -= OnSpawnRegistryChanged;
            _anchorTargetProps.Clear();
            _anchorPropsVersion = -1;
            _lastAnchorProp = null;
            _anchorTargetsBuilt = false;
            _lastAnchorSpace = (CameraPinSpace)(-1);
        }
    }
}

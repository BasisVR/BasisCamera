using System;
using System.Collections.Generic;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Basis.HandheldCameraSystem
{
    /// <summary>A click of the thumbstick, or of the middle or right mouse button, on a control asks whether to put it back to its default.</summary>
    public partial class HandheldCameraScreen
    {
        private struct ResetPointer
        {
            public PointerEventData Event;
            public BasisInput Device;
            public OptionsClick Click;
            public bool Pressing, Wants;
        }
        private readonly List<ResetPointer> _resetPointers = new List<ResetPointer>(2);
        private ResetQuestion _question;
        private CaptureMode _askedMode;
        private int _askedTab;
        private readonly List<BasisInput> _pressingDevices = new List<BasisInput>(2);
        private bool _watchesPresses;

        public ResetQuestion Question => _question;
        /// <summary>What the camera could see when it was taken out.</summary>
        internal int UsualLayers { get; private set; }

        /// <summary>What the built-in controls go back to: the settings panel's defaults.</summary>
        private void BindReset()
        {
            BasisHandHeldCamera camera = _camera;
            BasisHandHeldCameraUI ui = camera.HandHeld;
            BasisHandHeldCameraUI.CameraSettings defaults = new BasisHandHeldCameraUI.CameraSettings();
            UsualLayers = camera.WorldCullingMask;
            _question = ResetQuestion.Make((RectTransform)transform, _drawerButtonPrefab, _zoom.label, _theme, _sprites);
            _backdrop.Assign(_question);
            BindSources();

            ControlDefault zoom = _zoom.SetDefault("camera.ui.fov", () => defaults.fov);
            for (int Index = 0; Index < _zoomSteps.Length; Index++)
            {
                ResetTarget.Set(_zoomSteps[Index], zoom);
            }
            _focusDistance.SetDefault("camera.focusDistance", () => defaults.depthFocusDistance);
            ControlDefault aperture = ControlDefault.Slider("camera.aperture", () => camera.OwnAperture, () => defaults.depthAperture, camera.SetOwnAperture);
            aperture.Field = _aperture;
            ResetTarget.Set(_aperture, aperture);
            _exposure.SetDefault("camera.exposure", () => defaults.exposureIndex, index => ControlDefault.Number(BasisHandHeldCameraUI.ExposureStopAt((int)index)));
            Toggle depthOfField = _depthOfFieldSwitch.GetComponent<Toggle>();
            ResetTarget.Set(_depthOfFieldSwitch, ControlDefault.Switch("camera.depthOfField", () => depthOfField.isOn, defaults.depthIsActive, on => depthOfField.isOn = on));
        }
        /// <summary>Where the built-in sliders have their values from.</summary>
        private void BindSources()
        {
            BasisHandHeldCamera camera = _camera;
            _zoom.Source = () => camera.SeenFieldOfView;
            _focusDistance.Source = () => camera.MetaData.depthOfField != null ? camera.MetaData.depthOfField.focusDistance.value : _focusDistance.slider.value;
            _aperture.Source = () => camera.MetaData.depthOfField != null ? camera.MetaData.depthOfField.aperture.value : _aperture.slider.value;
            _exposure.Source = () => camera.HandHeld.ExposureIndex;
        }
        /// <summary>The camera is put away: the thumbsticks walk and turn again.</summary>
        public void DisconnectSticks() => CameraStickTarget.DisconnectAll(this);
        private void SetFeatureDefaults(CaptureMode mode)
        {
            for (int Index = 0; Index < mode.Features.Count; Index++)
            {
                ControlDefault standard = null;
                try
                {
                    standard = mode.Features[Index].DefaultFor(_camera);
                }
                catch (Exception e)
                {
                    BasisDebug.LogError($"Camera screen add-on '{mode.Features[Index].Name}' could not say what it resets to: {e}", BasisDebug.LogTag.Camera);
                }
                ResetTarget.Set(_featureButtons[Index], standard);
            }
        }

        /// <summary>The options button of the device that points here belongs to what it points at, and does nothing else.</summary>
        internal bool TakesOptionsPress(BasisInput device)
        {
            for (int Index = 0; Index < _resetPointers.Count; Index++)
            {
                if (_resetPointers[Index].Wants && ReferenceEquals(_resetPointers[Index].Device, device))
                {
                    return isActiveAndEnabled;
                }
            }
            return false;
        }

        private void TickQuestion(float deltaTime)
        {
            TickResetPointers();
            TickPressesBeside();
            // It belongs to the drawer and the mode it was asked in, and goes with them.
            if (_question.IsOpen && (_askedTab != _tabs.Current || _askedMode != _shownMode || DrawersHaveRested))
            {
                _question.Close();
            }
            _question.Tick(_theme, deltaTime);
        }
        private void TickResetPointers()
        {
            for (int Index = _resetPointers.Count - 1; Index >= 0; Index--)
            {
                if (!_pointers.Has(_resetPointers[Index].Event))
                {
                    _resetPointers.RemoveAt(Index);
                }
            }
            for (int Index = 0; Index < _pointers.Count; Index++)
            {
                PointerEventData pointer = _pointers[Index];
                int slot = IndexOf(pointer);
                if (slot < 0)
                {
                    slot = _resetPointers.Count;
                    // A button that is already held when the pointer arrives is about something else.
                    BasisInput found = BasisPanelResetGesture.ResolvePointerDevice(pointer);
                    ResetPointer added = new ResetPointer { Event = pointer, Device = found, Pressing = IsPressing(pointer) };
                    added.Click.Tick(null, IsOptionsDown(found), Time.unscaledTime);
                    _resetPointers.Add(added);
                }
                ResetPointer state = _resetPointers[slot];
                bool pressing = IsPressing(pointer);
                GameObject over = pointer.pointerCurrentRaycast.gameObject;
                bool onQuestion = over != null && over.transform.IsChildOf(_question.transform);
                if (pressing && !state.Pressing && !onQuestion)
                {
                    _question.Close();
                    PressAt(over, pointer.pointerCurrentRaycast.worldPosition);
                }
                state.Pressing = pressing;
                ResetTarget target = pressing || onQuestion ? null : FindResetTarget(over, pointer.pointerCurrentRaycast.worldPosition);
                state.Wants = onQuestion || target != null;
                if (state.Wants && state.Device != null && IsHand(state.Device))
                {
                    state.Device.TakeStickClick();
                }
                bool clicked = state.Click.Tick(target, IsOptionsDown(state.Device), Time.unscaledTime);
                _resetPointers[slot] = state;
                if (clicked)
                {
                    AskReset(target, state.Device);
                }
            }
        }
        /// <summary>Presses that land beside the camera never reach this screen as pointers, so the devices are asked.</summary>
        private void TickPressesBeside()
        {
            if (_tabs.Current == CameraTabGroup.None && !_question.IsOpen || BasisDeviceManagement.Instance == null)
            {
                _watchesPresses = false;
                _pressingDevices.Clear();
                return;
            }
            BasisObservableList<BasisInput> devices = BasisDeviceManagement.Instance.AllInputDevices;
            for (int Index = 0; Index < devices.Count; Index++)
            {
                BasisInput device = devices[Index];
                if (device == null || !device.HasRaycaster || device.BasisUIRaycast == null)
                {
                    continue;
                }
                bool wasPressing = _pressingDevices.Contains(device);
                float threshold = wasPressing ? Mathf.Min(BasisTriggerPressure.UIClickReleaseThreshold, BasisTriggerPressure.UIClickPressThreshold) : BasisTriggerPressure.UIClickPressThreshold;
                bool pressing = device.CurrentInputState.Trigger >= threshold;
                if (pressing == wasPressing)
                {
                    continue;
                }
                if (!pressing)
                {
                    _pressingDevices.Remove(device);
                    continue;
                }
                _pressingDevices.Add(device);
                // One that was already held when the drawer opened is about something else.
                if (_watchesPresses && CanPress(device))
                {
                    bool onUI = device.BasisUIRaycast.WasCorrectLayer && device.BasisUIRaycast.HadRaycastUITarget && device.BasisUIRaycast.CurrentEventData != null;
                    RaycastResult hit = onUI ? device.BasisUIRaycast.CurrentEventData.pointerCurrentRaycast : default;
                    PressAt(hit.gameObject, hit.worldPosition);
                }
            }
            _watchesPresses = true;
        }
        /// <summary>The trigger of a hand that holds something, or touches with a finger, is not a click.</summary>
        private static bool CanPress(BasisInput device) => device.PointerActive && !device.PointerStale && !BasisHandBlocks.IsBlocked(device, BasisHandBlockKind.Raycast)
            && (BasisDirectTouch.Instance == null || !BasisDirectTouch.Instance.IsDeviceTouching(device));

        /// <summary>A press on anything but the camera's own controls puts the open drawer away.</summary>
        internal void PressAt(GameObject over, Vector3 at)
        {
            if (IsOwnControl(over, at))
            {
                return;
            }
            _question.Close();
            _tabs.Select(CameraTabGroup.None);
        }
        private bool IsOwnControl(GameObject over, Vector3 at)
        {
            // Its keys type into a field of the open drawer.
            if (over != null && BasisMenuVirtualKeyboardPanel.HasInstance && over.transform.IsChildOf(BasisMenuVirtualKeyboardPanel.Instance.transform))
            {
                return true;
            }
            if (over == null || !over.transform.IsChildOf(_camera.transform))
            {
                return false;
            }
            if (over.transform.IsChildOf(_question.transform) || over.GetComponentInParent<Selectable>() != null)
            {
                return true;
            }
            CameraDrawer drawer = _tabs.OpenDrawer;
            if (drawer != null && Contains((RectTransform)drawer.transform, at) || Contains((RectTransform)_tabs.transform, at))
            {
                return true;
            }
            for (int Index = 0; Index < _controlAreas.Length; Index++)
            {
                if (_controlAreas[Index].gameObject.activeInHierarchy && Contains(_controlAreas[Index], at))
                {
                    return true;
                }
            }
            // With the focus drawer open, a press on the picture picks what is in focus.
            return _tabs.Current == FocusTab && _camera.BasisDOFInteractionHandler != null && _camera.BasisDOFInteractionHandler.IsDoFEnabled && Contains((RectTransform)transform, at);
        }
        private static bool Contains(RectTransform area, Vector3 at) => area.rect.Contains(area.InverseTransformPoint(at));

        private int IndexOf(PointerEventData pointer)
        {
            for (int Index = 0; Index < _resetPointers.Count; Index++)
            {
                if (ReferenceEquals(_resetPointers[Index].Event, pointer))
                {
                    return Index;
                }
            }
            return -1;
        }
        private void AskReset(ResetTarget target, BasisInput device)
        {
            try
            {
                BasisBoneTrackedRole? hand = device != null && IsHand(device) && device.TryGetRole(out BasisBoneTrackedRole role) ? role : null;
                if (_question.Ask(target.Control, hand))
                {
                    _askedMode = _shownMode;
                    _askedTab = _tabs.Current;
                }
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"The camera screen's '{target.name}' could not say what it resets to: {e}", BasisDebug.LogTag.Camera);
            }
        }
        /// <summary>A slider's name and the gaps around its track belong to it too, though no ray stops at them.</summary>
        private ResetTarget FindResetTarget(GameObject over, Vector3 at)
        {
            if (over == null || !over.transform.IsChildOf(transform))
            {
                return null;
            }
            ResetTarget target = over.GetComponentInParent<ResetTarget>();
            if (target == null)
            {
                SliderField field = FindField(at);
                return field != null ? field.GetComponent<ResetTarget>() : null;
            }
            if (target.Control == null || target.TryGetComponent(out Selectable control) && !control.interactable)
            {
                return null;
            }
            return target;
        }
        private SliderField FindField(Vector3 at)
        {
            switch (_tabs.Current)
            {
                case CameraTabGroup.None:
                    return null;
                case ZoomTab:
                    return Holds(_zoom, at) ? _zoom : null;
                case FocusTab:
                    return Holds(_focusDistance, at) ? _focusDistance : Holds(_aperture, at) ? _aperture : null;
                case ExposureTab:
                    return Holds(_exposure, at) ? _exposure : _exposureContent.FieldAt(at);
                default:
                    int open = _tabs.Current - FirstAddedTab;
                    return open >= 0 && open < _addedDrawers.Count ? _addedDrawers[open].content.FieldAt(at) : null;
            }
        }
        internal static bool Holds(SliderField field, Vector3 at)
        {
            RectTransform rect = (RectTransform)field.transform;
            return field.isActiveAndEnabled && rect.rect.Contains(rect.InverseTransformPoint(at));
        }

        private static bool IsPressing(PointerEventData pointer) => pointer.eligibleForClick || pointer.pointerPress != null || pointer.pointerDrag != null;
        private static bool IsHand(BasisInput device) => device.TryGetRole(out BasisBoneTrackedRole role) && (role == BasisBoneTrackedRole.LeftHand || role == BasisBoneTrackedRole.RightHand);
        private static bool IsOptionsDown(BasisInput device)
        {
            if (device != null && IsHand(device))
            {
                return device.CurrentInputState.Primary2DAxisClick || device.CurrentInputState.Secondary2DAxisClick;
            }
            return Mouse.current != null && (Mouse.current.middleButton.isPressed || Mouse.current.rightButton.isPressed);
        }
    }
}

using Basis.BasisUI;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>What sits with the aperture slider: the choice of what sets the aperture.</summary>
    public partial class HandheldCameraScreen
    {
        /// <summary>The switch, the two kinds of focus and the two sliders, which the drawer always has.</summary>
        private const int FocusPartsBuiltIn = 5;

        private CameraDrawerContent _focusContent;
        private bool _apertureListOpen;

        private void BuildFocus()
        {
            Transform drawer = _aperture.transform.parent;
            if (_focusContent != null)
            {
                Discard(_focusContent.Root.gameObject);
                ShowApertureList(false);
            }
            RectTransform root = (RectTransform)new GameObject("Aperture Mode", typeof(RectTransform)) { layer = drawer.gameObject.layer }.transform;
            root.SetParent(drawer, false);
            _focusParts.Keep(FocusPartsBuiltIn);
            _focusParts.AddColumn((RectTransform)_depthOfFieldSwitch.transform.parent);
            _focusParts.AddColumn(root);

            BasisHandHeldCamera camera = _camera;
            int standard = new BasisHandHeldCameraUI.CameraSettings().apertureMode;
            string[] names = new string[BasisCameraAperture.ModeKeys.Length];
            for (int Index = 0; Index < names.Length; Index++)
            {
                names[Index] = BasisLocalization.Get(BasisCameraAperture.ModeKeys[Index]);
            }
            _focusContent = new CameraDrawerContent(camera, this, _focusParts, root, _sliderPrefab, _drawerButtonPrefab);
            _focusContent.AddChoice(BasisCameraAperture.TitleKey, () => names.Length, mode => names[mode], () => (int)camera.ApertureMode, mode => camera.SetApertureMode((BasisCameraApertureMode)mode), () => camera.BlurHasAperture, () => standard);
            _backdrop.Assign(root);
        }
        private void TickFocusContent(float deltaTime)
        {
            if (!_camera.BlurHasAperture)
            {
                _focusContent.CloseList();
            }
            ShowApertureList(_focusContent.IsListOpen);
            _focusContent.Tick(deltaTime);
        }
        private void CloseApertureList()
        {
            if (_focusContent != null && _focusContent.IsListOpen)
            {
                _focusContent.CloseList();
                ShowApertureList(false);
            }
        }
        /// <summary>The open list takes the place of the sliders, which would not fit below it.</summary>
        private void ShowApertureList(bool open)
        {
            if (!open && !_apertureListOpen)
            {
                return;
            }
            _apertureListOpen = open;
            if (open)
            {
                _focusDistance.gameObject.SetActive(false);
                _aperture.gameObject.SetActive(false);
            }
            else
            {
                _camera.HandHeld.SetDepthMode(_camera.HandHeld.currentDepthMode);
            }
        }
    }
}

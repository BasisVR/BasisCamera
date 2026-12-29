using Basis.BasisUI;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>What sits with the two focus sliders: what the focus stays on, whether all of a person is sharp, and what sets the aperture.</summary>
    public partial class HandheldCameraScreen
    {
        /// <summary>The switch, the two kinds of focus and the two sliders, which the drawer always has.</summary>
        private const int FocusPartsBuiltIn = 5;

        private CameraDrawerContent _focusContent;
        private bool _apertureListOpen, _focusHadAperture;
        private string _sharpNamed, _sharpLabel;
        private RectTransform _picture;
        private bool _markFollows;
        private object _markedFor;

        private void BuildFocus()
        {
            Transform drawer = _aperture.transform.parent;
            if (_focusContent != null)
            {
                Discard(_focusContent.Root.gameObject);
                ShowApertureList(false);
            }
            RectTransform root = (RectTransform)new GameObject("Focus Choices", typeof(RectTransform)) { layer = drawer.gameObject.layer }.transform;
            root.SetParent(drawer, false);
            _focusParts.Keep(FocusPartsBuiltIn);
            _focusParts.AddColumn((RectTransform)_depthOfFieldSwitch.transform.parent);
            _focusParts.AddColumn(root);

            // A list with names takes the place of the two small buttons for auto and manual.
            _focusAuto.gameObject.SetActive(false);
            _focusManual.gameObject.SetActive(false);

            BasisHandHeldCamera camera = _camera;
            BasisHandHeldCameraUI.CameraSettings defaults = new BasisHandHeldCameraUI.CameraSettings();
            int standard = defaults.apertureMode;
            string[] names = NamesOf(BasisCameraAperture.ModeKeys), focusNames = NamesOf(BasisCameraFocusModes.Keys);
            string keepSharp = BasisLocalization.Get(BasisCameraFocusModes.KeepSharpKey);
            _sharpNamed = _sharpLabel = null;
            _focusContent = new CameraDrawerContent(camera, this, _focusParts, root, _sliderPrefab, _drawerButtonPrefab);
            _focusContent.AddChoice(BasisCameraFocusModes.TitleKey, () => focusNames.Length, mode => focusNames[mode], () => (int)camera.focusMode, mode => camera.HandHeld.SetFocusMode((BasisCameraFocusMode)mode), HasBlur, () => defaults.focusMode);
            _focusContent.AddWideButton(() => new FocusableButtonState { label = KeepSharpLabel(keepSharp), isFocused = camera.keepAvatarSharp }, () => camera.keepAvatarSharp = !camera.keepAvatarSharp, shown: () => camera.PersonInFocus != null,
                standard: ControlDefault.Switch(BasisCameraFocusModes.KeepSharpKey, () => camera.keepAvatarSharp, defaults.keepAvatarSharp, on => camera.keepAvatarSharp = on));
            _focusContent.AddChoice(BasisCameraAperture.TitleKey, () => names.Length, mode => names[mode], () => (int)camera.ApertureMode, mode => camera.SetApertureMode((BasisCameraApertureMode)mode), () => camera.BlurHasAperture, () => standard);
            _backdrop.Assign(root);
        }
        private static string[] NamesOf(string[] keys)
        {
            string[] names = new string[keys.Length];
            for (int Index = 0; Index < names.Length; Index++)
            {
                names[Index] = BasisLocalization.Get(keys[Index]);
            }
            return names;
        }
        private bool HasBlur()
        {
            UnityEngine.Rendering.Universal.DepthOfField depthOfField = _camera.MetaData.depthOfField;
            return depthOfField != null && depthOfField.active;
        }
        /// <summary>With the name of whoever is in focus over it.</summary>
        private string KeepSharpLabel(string title)
        {
            string name = _camera.FocusName;
            if (name == null)
            {
                return title;
            }
            if (!ReferenceEquals(name, _sharpNamed))
            {
                _sharpNamed = name;
                _sharpLabel = "<alpha=#A0>" + name + "\n<alpha=#FF>" + title;
            }
            return _sharpLabel;
        }
        /// <summary>Keeps the mark on whoever is in focus. It pops when it lands on somebody else, not each time the same person is seen again.</summary>
        private void FollowFocusMark(RectTransform cursor)
        {
            if (_picture == null)
            {
                BasisDepthOfFieldInteractorDesktop interactor = _camera.GetComponentInChildren<BasisDepthOfFieldInteractorDesktop>(true);
                _picture = interactor != null ? interactor.previewRect : null;
            }
            if (_picture == null || !_camera.TryGetFocusMark(out Vector2 mark))
            {
                _markFollows = false;
                return;
            }
            if (_camera.HandHeld.IsSelfieMode)
            {
                mark.x = 1f - mark.x;
            }
            object markedFor = (object)_camera.PersonInFocus ?? this;
            if (!_markFollows)
            {
                cursor.gameObject.SetActive(true);
                _markFollows = true;
            }
            if (!ReferenceEquals(markedFor, _markedFor))
            {
                _markedFor = markedFor;
                _cursorPop = 1f;
            }
            cursor.anchoredPosition = (mark - _picture.pivot) * _picture.rect.size;
            _cursorSeen = cursor.anchoredPosition;
            _markLeft = FocusMarkSeconds;
        }
        private void TickFocusContent(float deltaTime)
        {
            bool hasAperture = _camera.BlurHasAperture;
            if (!HasBlur() || hasAperture != _focusHadAperture)
            {
                _focusContent.CloseList();
            }
            _focusHadAperture = hasAperture;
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

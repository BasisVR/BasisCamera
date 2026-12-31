using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// Keeps the screen readable when the camera is turned, as a phone does. The bars stay where they are on the camera and their icons turn in
    /// place; what holds text or sliders turns as a whole and is arranged anew.
    /// </summary>
    public partial class HandheldCameraScreen
    {
        private const float TurnSeconds = 0.25f;
        /// <summary>How far the status text stays from the right edge, clear of the shutter, while the camera is held on its side.</summary>
        private const float StatusBesideShutter = 240f, StatusFromTop = 16f;

        private float _targetAngle, _angle, _turnFrom, _turnBy, _turnTo, _turnedPart = 1f;
        // Text that has a place of its own fades out of the old one and into the new one.
        private float _laidOut, _placeShown = 1f;

        private bool IsUpright => Mathf.Abs(_laidOut) == 90f;

        public void SetOrientation(BasisCameraOrientation orientation)
        {
            _targetAngle = orientation switch
            {
                BasisCameraOrientation.LandscapeFlipped => 180f,
                BasisCameraOrientation.PortraitCW => -90f,
                BasisCameraOrientation.PortraitCCW => 90f,
                _ => 0f
            };
        }
        private void TickTurn(float deltaTime)
        {
            // A slider is not turned away under the pointer that holds it.
            if (_turnTo != _targetAngle && !IsHoldingSlider())
            {
                _turnFrom = _angle;
                _turnBy = Mathf.DeltaAngle(_angle, _targetAngle);
                _turnTo = _targetAngle;
                _turnedPart = 0f;
            }
            if (_turnedPart == 1f && _placeShown == 1f)
            {
                return;
            }
            _turnedPart = Mathf.Min(1f, _turnedPart + deltaTime / TurnSeconds);
            _angle = _turnedPart == 1f ? _turnTo : _turnFrom + _turnBy * _turnedPart * _turnedPart * (3f - 2f * _turnedPart);
            _placeShown = Mathf.MoveTowards(_placeShown, _laidOut == _turnTo ? 1f : 0f, deltaTime * 2f / TurnSeconds);
            if (_placeShown == 0f)
            {
                _laidOut = _turnTo;
            }
            ApplyTurn();
        }
        /// <summary>The screen was off, so nobody saw where it was.</summary>
        private void FinishTurn()
        {
            _laidOut = _angle = _turnTo = _targetAngle;
            _turnedPart = _placeShown = 1f;
            ApplyTurn();
        }
        private void ApplyTurn()
        {
            Quaternion rotation = Quaternion.Euler(0f, 0f, _angle);
            for (int Index = 0; Index < _uprightElements.Length; Index++)
            {
                if (!_uprightElements[Index].IsChildOf(_leftSide))
                {
                    _uprightElements[Index].localRotation = rotation;
                }
            }
            for (int Index = 0; Index < _modeButtons.Count; Index++)
            {
                _modeButtons[Index].SetContentRotation(rotation);
            }
            for (int Index = 0; Index < _featureButtons.Count; Index++)
            {
                _featureButtons[Index].SetContentRotation(rotation);
            }
            _settingsButton.SetContentRotation(rotation);
            _closeButton.SetContentRotation(rotation);
            _shutter.SetContentRotation(rotation);
            _shotPreview.SpawnButton.SetContentRotation(rotation);
            _question.SetAngle(_angle);
            _tabs.Turn(_laidOut, _angle, _placeShown);
            _status.Shown = _tooltip.Shown = _placeShown;
            if (_signs != null)
            {
                _signs.Shown = _placeShown;
            }
            PlaceStatus(rotation);
        }
        /// <summary>At the top of the camera, or beside its shutter while it is held on its side.</summary>
        private void PlaceStatus(Quaternion rotation)
        {
            RectTransform status = (RectTransform)_status.transform;
            Vector2 screen = ((RectTransform)transform).rect.size;
            float half = _status.Height * 0.5f;
            Vector2 middle = IsUpright ? new Vector2(screen.x * 0.5f - StatusBesideShutter, -screen.y * 0.5f) : new Vector2(0f, -StatusFromTop - half);
            status.localRotation = rotation;
            status.anchoredPosition = middle + (Vector2)(rotation * new Vector3(0f, half, 0f));
        }
        private bool IsHoldingSlider()
        {
            switch (_tabs.Current)
            {
                case CameraTabGroup.None:
                    return false;
                case ZoomTab:
                    return _zoom.IsHeld;
                case FocusTab:
                    return _focusDistance.IsHeld || _aperture.IsHeld;
                case ExposureTab:
                    return _exposure.IsHeld || _exposureContent != null && _exposureContent.IsHoldingSlider();
                default:
                    int open = _tabs.Current - FirstAddedTab;
                    return open >= 0 && open < _addedDrawers.Count && _addedDrawers[open].content.IsHoldingSlider();
            }
        }
    }
}

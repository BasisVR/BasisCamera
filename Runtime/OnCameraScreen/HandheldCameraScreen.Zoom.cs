using System.Globalization;
using Basis.BasisUI;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>What sits with the zoom slider: the physical camera's switch, and beside it the film while that is on.</summary>
    public partial class HandheldCameraScreen
    {
        private const float LongStep = 20f;

        private CameraDrawerContent _zoomContent;
        private float _lensAperture = float.NaN, _lensDistance = float.NaN;
        private bool _lensBlurs;
        private string _lensText;

        /// <summary>One more of the buttons for a zoom, for long lenses.</summary>
        private void AddLongStep()
        {
            int at = _zoomSteps.Length;
            if (at == 0 || System.Array.IndexOf(_zoomStepAngles, LongStep) >= 0)
            {
                return;
            }
            System.Array.Resize(ref _zoomSteps, at + 1);
            System.Array.Resize(ref _zoomStepAngles, at + 1);
            _zoomSteps[at] = Instantiate(_zoomSteps[at - 1], _zoomSteps[at - 1].transform.parent);
            _zoomSteps[at].name = "Long Lens";
            _zoomStepAngles[at] = LongStep;
        }
        private void BuildZoom()
        {
            Transform drawer = _zoom.transform.parent;
            if (_zoomContent != null)
            {
                Discard(_zoomContent.Root.gameObject);
            }
            RectTransform root = (RectTransform)new GameObject("Physical Camera", typeof(RectTransform)) { layer = drawer.gameObject.layer }.transform;
            root.SetParent(drawer, false);
            _zoomParts.Keep(1 + _zoomSteps.Length);
            _zoomParts.AddColumn((RectTransform)_zoomSteps[0].transform.parent);
            _zoomParts.AddColumn(root);

            BasisHandHeldCamera camera = _camera;
            string physical = BasisLocalization.Get(BasisCameraFilm.PhysicalKey), focus = BasisLocalization.Get(BasisCameraFilm.FocusKey), off = BasisLocalization.Get("ui.option.off");
            _zoomContent = new CameraDrawerContent(camera, this, _zoomParts, root, _sliderPrefab, _drawerButtonPrefab);
            _zoomContent.AddWideButton(() => new FocusableButtonState { label = physical, labelKey = BasisCameraFilm.PhysicalKey + ".description", isFocused = camera.PhysicalCamera }, () => camera.SetPhysicalCamera(!camera.PhysicalCamera),
                standard: ControlDefault.Switch(BasisCameraFilm.PhysicalKey, () => camera.PhysicalCamera, false, camera.SetPhysicalCamera));
            for (int Index = 0; Index < BasisCameraFilm.Formats.Length; Index++)
            {
                int at = Index;
                string label = TwoLines(BasisCameraFilm.Formats[at].Size, BasisLocalization.Get(BasisCameraFilm.Formats[at].Key));
                _zoomContent.PutBeside(_zoomContent.AddWideButton(() => FormatState(at, label), () => camera.SetFilmFormat(at), () => !camera.BodyHasFilm, () => camera.PhysicalCamera));
            }
            _lensText = null;
            _zoomContent.PutBeside(_zoomContent.AddWideButton(() => new FocusableButtonState { label = LensLabel(focus, off) }, () => _tabs.Select(FocusTab), shown: () => camera.PhysicalCamera));
            _backdrop.Assign(root);
        }
        private FocusableButtonState FormatState(int at, string label)
        {
            bool ownFilm = _camera.BodyHasFilm;
            return new FocusableButtonState { label = label, labelKey = ownFilm ? BasisCameraFilm.BodyKey : null, isFocused = !ownFilm && BasisCameraFilm.IndexOf(_camera.OwnFilm) == at };
        }
        private string LensLabel(string title, string off)
        {
            bool blurs = _camera.BlurHasAperture;
            float aperture = blurs ? Mathf.Round(_camera.MetaData.depthOfField.aperture.value * 10f) : 0f, distance = blurs ? Mathf.Round(_camera.MetaData.depthOfField.focusDistance.value * 10f) : 0f;
            if (_lensText == null || blurs != _lensBlurs || aperture != _lensAperture || distance != _lensDistance)
            {
                _lensBlurs = blurs;
                _lensAperture = aperture;
                _lensDistance = distance;
                _lensText = TwoLines(blurs ? string.Format(CultureInfo.InvariantCulture, "f/{0:0.0}, {1:0.0} m", aperture * 0.1f, distance * 0.1f) : off, title);
            }
            return _lensText;
        }
        private static string TwoLines(string heading, string text) => "<size=88%>" + heading + "</size>\n" + text;
    }
}

using UnityEngine;
using UnityEngine.Rendering.Universal;
/// <summary>The physical camera: its lens and film on the blur, and enough picture drawn for the distortion's corners.</summary>
public partial class BasisHandHeldCamera
{
    /// <summary>The lens and the film decide the blur, and the focal length is counted for the picture's width as on a real camera.</summary>
    public bool PhysicalCamera { get; private set; }
    /// <summary>The body in use brings its own film or sensor.</summary>
    public bool BodyHasFilm => BodyTraits.SensorSize.x > 0f && BodyTraits.SensorSize.y > 0f;
    /// <summary>The chosen film, which a body with its own leaves alone.</summary>
    public Vector2 OwnFilm => PhysicalCamera || captureCamera == null ? ownFilm : captureCamera.sensorSize;
    /// <summary>The height the focal length is counted for.</summary>
    public float FilmHeight => PhysicalCamera ? BasisCameraFilm.UsedHeight(captureCamera.sensorSize, captureCamera.aspect) : captureCamera.sensorSize.y;
    /// <summary>The field of view of the finished picture.</summary>
    public float SeenFieldOfView => PhysicalCamera ? BasisCameraFilm.Widen(captureCamera.fieldOfView, LensWarp.Seen) : captureCamera.fieldOfView;
    /// <summary>The focal length the blur is worked out with.</summary>
    public float BlurFocalLength => PhysicalCamera ? Mathf.Clamp(LensFocalLength, BasisHandHeldCameraUI.MinFocalLength, BasisHandHeldCameraUI.MaxFocalLength) : HasBlur ? MetaData.depthOfField.focalLength.value : 0f;
    /// <summary>The focal length of the lens itself, whatever a distortion crops.</summary>
    public float LensFocalLength => PhysicalCamera ? BasisCameraFocalLength.Of(captureCamera.fieldOfView, FilmHeight) : captureCamera.focalLength;

    /// <summary>How much the picture narrows as the focus comes nearer, from 0 to 1.</summary>
    public float FocusBreathing
    {
        get => focusBreathing;
        set => focusBreathing = float.IsNaN(value) ? 0f : Mathf.Clamp01(value);
    }
    /// <summary>How high the picture is with the focus where it is, against the one with a far focus.</summary>
    public float Breath => Breathes ? BasisCameraFilm.Breath(LensFocalLength, MetaData.depthOfField.focusDistance.value, focusBreathing) : 1f;
    /// <summary>What is really in the picture from top to bottom, before a distortion: narrower than the lens says while the focus is near and the lens breathes.</summary>
    public float PictureFieldOfView => Breathes ? BasisCameraFilm.Widen(captureCamera.fieldOfView, Breath) : captureCamera.fieldOfView;
    private bool Breathes => PhysicalCamera && focusBreathing > 0f && BlurHasAperture;

    private float focusBreathing;
    private Vector2 ownFilm = new Vector2(36f, 24f);
    private float drawnWider = 1f, heldFieldOfView, heldDistortion, heldDistortionScale, heldVignette;
    private bool lensOpen;

    /// <summary>What the lens distortion does to the frame while the physical camera is on. The curve of Panini has no such answer, so nothing more is drawn for it.</summary>
    public BasisCameraLensWarp LensWarp
    {
        get
        {
            LensDistortion distortion = PhysicalCamera && MetaData != null && (CameraData == null || CameraData.renderPostProcessing) ? MetaData.lensDistortion : null;
            if (distortion == null || !distortion.active)
            {
                return BasisCameraLensWarp.For(0f, 1f);
            }
            PaniniProjection panini = MetaData.paniniProjection;
            return BasisCameraLensWarp.For(distortion.intensity.value, distortion.scale.value, panini == null || !panini.active || panini.distance.value <= 0f);
        }
    }

    public void SetPhysicalCamera(bool on)
    {
        if (PhysicalCamera == on || captureCamera == null)
        {
            return;
        }
        if (on)
        {
            ownFilm = BodyHasFilm ? BasisCameraFilm.Formats[0].Film : captureCamera.sensorSize;
        }
        PhysicalCamera = on;
    }
    /// <summary>Takes up what was saved. The body follows later and puts its own film in.</summary>
    internal void RestoreFilm(bool physical, Vector2 film)
    {
        PhysicalCamera = physical;
        ownFilm = film;
    }
    /// <summary>The focal length stays, so the picture gets narrower or wider.</summary>
    public void SetFilmFormat(int index)
    {
        if (index < 0 || index >= BasisCameraFilm.Formats.Length || captureCamera == null)
        {
            return;
        }
        ownFilm = BasisCameraFilm.Formats[index].Film;
        if (BodyHasFilm)
        {
            return;
        }
        float before = FilmHeight, fieldOfView = captureCamera.fieldOfView;
        captureCamera.sensorSize = ownFilm;
        captureCamera.fieldOfView = Mathf.Clamp(BasisCameraFilm.Widen(fieldOfView, FilmHeight / before), BasisHandHeldCameraUI.MinFov, BasisHandHeldCameraUI.MaxFov);
    }
    /// <summary>Sets the lens so that the finished picture has this field of view.</summary>
    public void SetSeenFieldOfView(float fieldOfView)
    {
        if (captureCamera != null)
        {
            captureCamera.fieldOfView = PhysicalCamera ? Mathf.Clamp(BasisCameraFilm.Widen(fieldOfView, 1f / LensWarp.Seen), BasisHandHeldCameraUI.MinFov, BasisHandHeldCameraUI.MaxFov) : fieldOfView;
        }
    }

    /// <summary>Sets the lens so that the picture has this field of view with the focus where it is.</summary>
    internal void SetPictureFieldOfView(float fieldOfView) =>
        captureCamera.fieldOfView = Mathf.Clamp(Breathes ? BasisCameraFilm.BeforeBreath(fieldOfView, FilmHeight, MetaData.depthOfField.focusDistance.value, focusBreathing) : fieldOfView, 1f, 179f);
    /// <summary>What a photo says about itself, with everybody where the picture shows them.</summary>
    private BasisHandHeldCameraPhotoMetadata.PhotoMetadata DescribePhoto(bool panoramic)
    {
        float lens = captureCamera != null ? captureCamera.fieldOfView : 0f;
        bool narrowed = captureCamera != null && Breathes;
        if (narrowed)
        {
            captureCamera.fieldOfView = PictureFieldOfView;
        }
        BasisHandHeldCameraPhotoMetadata.PhotoMetadata photo = BasisHandHeldCameraPhotoMetadata.CollectMetadata(captureCamera, transform, panoramic);
        if (narrowed)
        {
            captureCamera.fieldOfView = lens;
        }
        DescribeLens(photo, panoramic);
        return photo;
    }

    /// <summary>Only the render itself is wider, or narrower for a near focus. Everything else keeps working with the lens's field of view.</summary>
    private void BeginLens()
    {
        drawnWider = 1f;
        if (!PhysicalCamera || lensOpen || !captureCamera.usePhysicalProperties)
        {
            return;
        }
        BasisCameraLensWarp warp = LensWarp;
        float breath = Breath;
        if (warp.Extra == 1f && breath == 1f)
        {
            return;
        }
        lensOpen = true;
        drawnWider = warp.Extra;
        heldFieldOfView = captureCamera.fieldOfView;
        captureCamera.fieldOfView = BasisCameraFilm.Widen(heldFieldOfView, warp.Extra * breath);
        if (warp.Extra == 1f)
        {
            return;
        }
        LensDistortion distortion = MetaData.lensDistortion;
        heldDistortion = distortion.intensity.value;
        heldDistortionScale = distortion.scale.value;
        distortion.intensity.value = warp.Distortion;
        distortion.scale.value = warp.Scale;
        if (MetaData.vignette != null)
        {
            heldVignette = MetaData.vignette.intensity.value;
            MetaData.vignette.intensity.value = heldVignette * warp.Extra;
        }
    }
    private void EndLens()
    {
        if (!lensOpen)
        {
            return;
        }
        lensOpen = false;
        captureCamera.fieldOfView = heldFieldOfView;
        if (drawnWider == 1f)
        {
            return;
        }
        MetaData.lensDistortion.intensity.value = heldDistortion;
        MetaData.lensDistortion.scale.value = heldDistortionScale;
        if (MetaData.vignette != null)
        {
            MetaData.vignette.intensity.value = heldVignette;
        }
    }
    /// <summary>The shutter and the film speed do nothing to the picture, and neither does the aperture without a blur, so a photo does not claim any.</summary>
    private void DescribeLens(BasisHandHeldCameraPhotoMetadata.PhotoMetadata photo, bool panoramic)
    {
        if (!PhysicalCamera || photo == null || !photo.HasCamera)
        {
            return;
        }
        photo.FieldOfView = SeenFieldOfView;
        photo.FocalLengthMm = BasisCameraFocalLength.Of(photo.FieldOfView, FilmHeight);
        photo.FieldOfView = BasisCameraFilm.Widen(photo.FieldOfView, Breath);
        photo.FNumber = !panoramic && BlurHasAperture ? MetaData.depthOfField.aperture.value : 0f;
        photo.ExposureSeconds = 0f;
        photo.Iso = 0;
    }
#if UNITY_INCLUDE_TESTS
    public void BeginLensForTest() => BeginLens();
    public void EndLensForTest() => EndLens();
    public void DescribeLensForTest(BasisHandHeldCameraPhotoMetadata.PhotoMetadata photo, bool panoramic = false) => DescribeLens(photo, panoramic);
#endif
}

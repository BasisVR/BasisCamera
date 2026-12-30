using UnityEngine;
/// <summary>What the Physical Camera switch measures the lens against: the film's size, and how much of it a picture's shape uses.</summary>
public static class BasisCameraFilm
{
    public const string PhysicalKey = "camera.physicalCamera", FormatKey = "camera.filmFormat", CustomKey = "camera.filmFormat.custom", BodyKey = "camera.filmFormat.body", FocusKey = "camera.physicalCamera.focus", BreathingKey = "camera.focusBreathing";
    /// <summary>Narrower than this, turning by hand slows down with the zoom and the zoom's two buttons take smaller steps.</summary>
    public const float LongLensBelow = 20f;
    /// <summary>The blur is worked out for film this high.</summary>
    private const float BlurFilmHeight = 24f;
    private const float SameSize = 0.05f;
    /// <summary>The most a lens grows for a near focus, as a share of its focal length to the distance.</summary>
    private const float NearestFocus = 0.5f;

    public readonly struct Format
    {
        public readonly string Key, Size;
        public readonly Vector2 Film;
        public Format(string key, string size, float width, float height)
        {
            Key = key;
            Size = size;
            Film = new Vector2(width, height);
        }
    }

    public static readonly Format[] Formats =
    {
        new Format("camera.filmFormat.fullFrame", "36 x 24", 36f, 24f),
        new Format("camera.filmFormat.super35", "24.9 x 18.7", 24.89f, 18.66f),
        new Format("camera.filmFormat.apsc", "23.6 x 15.6", 23.6f, 15.6f),
        new Format("camera.filmFormat.microFourThirds", "17.3 x 13", 17.3f, 13f),
        new Format("camera.filmFormat.super16", "12.5 x 7.4", 12.52f, 7.41f),
        new Format("camera.filmFormat.film65", "52.5 x 23", 52.48f, 23.01f),
    };

    /// <summary>Which format a size is, or -1.</summary>
    public static int IndexOf(Vector2 film)
    {
        for (int Index = 0; Index < Formats.Length; Index++)
        {
            if (Mathf.Abs(Formats[Index].Film.x - film.x) < SameSize && Mathf.Abs(Formats[Index].Film.y - film.y) < SameSize)
            {
                return Index;
            }
        }
        return -1;
    }
    /// <summary>How much of the film's height the picture uses. One wider than the film fills its width and leaves some of the height.</summary>
    public static float UsedHeight(Vector2 film, float aspect) => aspect > 0f && film.x > 0f ? Mathf.Min(film.y, film.x / aspect) : film.y;
    /// <summary>How large a blur circle is on this film, against the film the blur is worked out for.</summary>
    public static float CircleScale(float usedHeight) => usedHeight > 0f ? BlurFilmHeight / usedHeight : 1f;
    /// <summary>
    /// How high the picture is against the one with a far focus. A simple lens moves away from the film for a near focus, which narrows the picture;
    /// <paramref name="amount"/> is how much of that is left, as the lenses of film cameras are built to hide it.
    /// </summary>
    /// <param name="focalLength">In millimetres.</param>
    /// <param name="focusDistance">In metres.</param>
    public static float Breath(float focalLength, float focusDistance, float amount) =>
        amount > 0f && focalLength > 0f && focusDistance > 0f ? 1f - Mathf.Min(amount, 1f) * Mathf.Min(focalLength / (focusDistance * 1000f), NearestFocus) : 1f;
    /// <summary>The lens's field of view that shows <paramref name="pictureFieldOfView"/> once it has breathed.</summary>
    public static float BeforeBreath(float pictureFieldOfView, float usedHeight, float focusDistance, float amount)
    {
        if (amount <= 0f || usedHeight <= 0f || focusDistance <= 0f)
        {
            return pictureFieldOfView;
        }
        amount = Mathf.Min(amount, 1f);
        float picture = Mathf.Tan(Mathf.Clamp(pictureFieldOfView, 0.01f, 179f) * Mathf.PI / 360f), half = usedHeight * 0.0005f / focusDistance;
        float lens = picture + amount * half;
        return Mathf.Atan(half / lens > NearestFocus ? picture / (1f - amount * NearestFocus) : lens) * 360f / Mathf.PI;
    }
    /// <summary>How long the shutter is open, as the angle of a film camera's turning shutter: a blur over the whole frame is 360 degrees.</summary>
    public static float ShutterAngle(float motionBlurPercent) => motionBlurPercent * 3.6f;
    /// <summary>The field of view whose picture is <paramref name="times"/> as high at the same distance.</summary>
    public static float Widen(float fieldOfView, float times) => times == 1f ? fieldOfView : Mathf.Atan(Mathf.Tan(Mathf.Clamp(fieldOfView, 0.01f, 179f) * Mathf.PI / 360f) * times) * 360f / Mathf.PI;
    public static float TurnScale(float fieldOfView) => fieldOfView >= LongLensBelow ? 1f : Mathf.Tan(Mathf.Max(fieldOfView, 0.1f) * Mathf.PI / 360f) / Mathf.Tan(LongLensBelow * Mathf.PI / 360f);
}

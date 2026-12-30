using System;
using System.Globalization;
using UnityEngine;
/// <summary>A field of view as the focal length it means on a sensor, in millimetres, and how that is written and read.</summary>
public static class BasisCameraFocalLength
{
    public const string TitleKey = "camera.lensFocalLength", DescriptionKey = "camera.lensFocalLength.description";
    private const string Unit = "mm";
    private const float WholeFrom = 10f;

    /// <param name="fieldOfView">From top to bottom, in degrees.</param>
    public static float Of(float fieldOfView, float sensorHeight) => sensorHeight * 0.5f / Mathf.Tan(Mathf.Clamp(fieldOfView, 0.01f, 179f) * Mathf.PI / 360f);
    public static float ToFieldOfView(float focalLength, float sensorHeight) => focalLength > 0f ? Mathf.Atan(sensorHeight * 0.5f / focalLength) * 360f / Mathf.PI : 180f;
    /// <summary>As exact as it is shown: whole millimetres, tenths below ten.</summary>
    public static float Rounded(float focalLength)
    {
        float tenths = Mathf.Floor(focalLength * 10f + 0.5f) / 10f;
        return tenths < WholeFrom ? tenths : Mathf.Floor(focalLength + 0.5f);
    }
    /// <param name="rounded">From <see cref="Rounded"/>.</param>
    public static string Text(float rounded) => rounded.ToString(rounded < WholeFrom ? "0.0' mm'" : "0' mm'", CultureInfo.InvariantCulture);
    /// <summary>Reads what was typed, with or without its unit.</summary>
    public static bool TryRead(string text, out float focalLength)
    {
        string number = (text ?? string.Empty).Trim();
        if (number.EndsWith(Unit, StringComparison.OrdinalIgnoreCase))
        {
            number = number.Substring(0, number.Length - Unit.Length);
        }
        return float.TryParse(number.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out focalLength) && float.IsFinite(focalLength);
    }
}

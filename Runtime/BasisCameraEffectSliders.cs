using System;
using System.Collections.Generic;
using Basis.HandheldCameraSystem;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

/// <summary>One of the camera's own effects as a slider, in the units it shows.</summary>
public sealed class BasisCameraEffectSlider
{
    internal enum Group { Main, Lens, Colour, Scene }

    public readonly string Id, LabelKey;
    public readonly float Min, Max, Step;
    internal readonly Group Where;
    internal readonly Func<BasisCameraPicture, float> Of;
    internal readonly Action<BasisHandHeldCameraUI, float> Set;

    internal BasisCameraEffectSlider(Group where, string id, string labelKey, float min, float max, float step, Func<BasisCameraPicture, float> of, Action<BasisHandHeldCameraUI, float> set)
    {
        Where = where;
        Id = id;
        LabelKey = labelKey;
        Min = min;
        Max = max;
        Step = step;
        Of = of;
        Set = set;
    }
}

/// <summary>The effects that can be mixed freely, with or without a look. The names are what a package's look calls them by.</summary>
[NoAutoStaticsCleanup]
public static class BasisCameraEffectSliders
{
    public const string FilmGrain = "filmGrain", Vignette = "vignette", Bloom = "bloom", ColourFringing = "colourFringing", LensDistortion = "lensDistortion", MotionBlur = "motionBlur";
    public const string Contrast = "contrast", Saturation = "saturation", Warmth = "warmth", Fade = "fade";
    private const float Percent = 100f, PercentStep = 5f;

    public static readonly IReadOnlyList<BasisCameraEffectSlider> All = new[]
    {
        new BasisCameraEffectSlider(BasisCameraEffectSlider.Group.Main, FilmGrain, "camera.section.filmGrain", 0f, Percent, PercentStep, picture => picture.Grading.FilmGrain * Percent, (ui, value) => ui.ChangeFilmGrain(value / Percent)),
        new BasisCameraEffectSlider(BasisCameraEffectSlider.Group.Main, Vignette, "camera.section.vignette", 0f, Percent, PercentStep, picture => picture.Grading.Vignette * Percent, (ui, value) => ui.ChangeVignette(value / Percent)),
        new BasisCameraEffectSlider(BasisCameraEffectSlider.Group.Main, Bloom, "camera.section.bloom", 0f, 5f, 0.1f, picture => picture.Grading.BloomIntensity, (ui, value) => ui.ChangeBloomIntensity(value)),
        new BasisCameraEffectSlider(BasisCameraEffectSlider.Group.Lens, ColourFringing, "camera.fringing", 0f, Percent, PercentStep, picture => picture.Grading.ChromaticAberration * Percent, (ui, value) => ui.ChangeChromaticAberration(value / Percent)),
        new BasisCameraEffectSlider(BasisCameraEffectSlider.Group.Lens, LensDistortion, "camera.lensDistortion", -Percent, Percent, PercentStep, picture => picture.Grading.LensDistortion * Percent, (ui, value) => ui.ChangeLensDistortion(value / Percent)),
        new BasisCameraEffectSlider(BasisCameraEffectSlider.Group.Scene, MotionBlur, "camera.motionBlur", 0f, Percent, PercentStep, picture => picture.MotionBlur * Percent, (ui, value) => ui.ChangeMotionBlur(value / Percent)),
        new BasisCameraEffectSlider(BasisCameraEffectSlider.Group.Colour, Contrast, "camera.contrast", -Percent, Percent, PercentStep, picture => picture.Grading.Contrast, (ui, value) => ui.ChangeContrast(value)),
        new BasisCameraEffectSlider(BasisCameraEffectSlider.Group.Colour, Saturation, "camera.saturation", -Percent, Percent, PercentStep, picture => picture.Grading.Saturation, (ui, value) => ui.ChangeSaturation(value)),
        new BasisCameraEffectSlider(BasisCameraEffectSlider.Group.Colour, Warmth, "camera.warmth", -Percent, Percent, PercentStep, picture => picture.Grading.WhiteBalanceTemperature, (ui, value) => ui.ChangeWhiteBalanceTemperature(value)),
        new BasisCameraEffectSlider(BasisCameraEffectSlider.Group.Colour, Fade, "camera.fade", 0f, BasisHandHeldCameraUI.MaxFilmLift * Percent, 1f, picture => picture.Grading.Lift * Percent, (ui, value) => ui.ChangeFilmLift(value / Percent)),
    };

    public static BasisCameraEffectSlider Find(string id)
    {
        for (int Index = 0; Index < All.Count; Index++)
        {
            if (All[Index].Id == id)
            {
                return All[Index];
            }
        }
        return null;
    }
}

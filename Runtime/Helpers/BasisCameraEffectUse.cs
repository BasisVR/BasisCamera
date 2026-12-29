using System;
using Basis.BasisUI;
using Basis;

/// <summary>Whether a camera draws an effect: as the player's graphics settings have it, or on or off for this camera whatever they say.</summary>
public enum BasisCameraEffectUse { LikeSettings, On, Off }

/// <summary>The effects a camera can have on or off for itself, in the order they stand on its Effects drawer.</summary>
public enum BasisCameraEffect { AmbientOcclusion, Reflections, GlobalIllumination }

public static class BasisCameraEffects
{
    public static readonly BasisCameraEffect[] All = { BasisCameraEffect.AmbientOcclusion, BasisCameraEffect.Reflections, BasisCameraEffect.GlobalIllumination };
    public static readonly string[] UseKeys = { "camera.effect.likeSettings", "ui.option.on", "ui.option.off" };
    /// <summary>For the drawer's buttons. The same words where they fit there.</summary>
    public const string ShortKey = "camera.effect.likeSettings.short";
    public static readonly string[] UseOptions = { "Same As Graphics", "On", "Off" };
    public const string RowKey = "camera.effect.use", RowTooltipKey = "camera.effect.use.tooltip", UnavailableKey = "camera.effect.unavailable";
    public const string ReflectionsKey = "settings.graphics.performanceBar.segment.reflections";

    public static string NameKey(BasisCameraEffect effect) => effect switch
    {
        BasisCameraEffect.AmbientOcclusion => "settings.graphics.performanceBar.segment.rtao",
        BasisCameraEffect.Reflections => ReflectionsKey,
        _ => "settings.graphics.performanceBar.segment.gi",
    };

    private static BasisSettingsBinding<bool> Setting(BasisCameraEffect effect) => effect switch
    {
        BasisCameraEffect.AmbientOcclusion => BasisSettingsDefaults.UseRayTracedAmbientOcclusion,
        BasisCameraEffect.Reflections => BasisSettingsDefaults.GlobalIlluminationSpecular,
        _ => BasisSettingsDefaults.UseGlobalIllumination,
    };

    /// <summary>Whether the player's graphics settings have the effect on.</summary>
    public static bool InGraphics(BasisCameraEffect effect) => Setting(effect).RawValue;

    public static bool IsGraphicsKey(string key)
    {
        foreach (BasisCameraEffect effect in All)
        {
            if (string.Equals(key, Setting(effect).BindingKey, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The choice in words. The one that follows the graphics settings says what they have now.</summary>
    public static string UseText(BasisCameraEffect effect, BasisCameraEffectUse use, bool onButton = false)
    {
        if (use != BasisCameraEffectUse.LikeSettings)
        {
            return BasisLocalization.Get(UseKeys[(int)use]);
        }
        BasisCameraEffectUse now = InGraphics(effect) ? BasisCameraEffectUse.On : BasisCameraEffectUse.Off;
        return BasisLocalization.Get(onButton ? ShortKey : UseKeys[0], BasisLocalization.Get(UseKeys[(int)now]));
    }

    /// <summary>A value no list has is one a newer client wrote: like the settings.</summary>
    public static BasisCameraEffectUse Sanitize(int value) => value >= 0 && value <= 2 ? (BasisCameraEffectUse)value : BasisCameraEffectUse.LikeSettings;

    public static BasisCameraEffectUse Next(BasisCameraEffectUse use) => Sanitize((int)use + 1);

    /// <summary>What the renderer is told: null follows the player's settings.</summary>
    public static bool? Wanted(BasisCameraEffectUse use) => use == BasisCameraEffectUse.LikeSettings ? (bool?)null : use == BasisCameraEffectUse.On;
}

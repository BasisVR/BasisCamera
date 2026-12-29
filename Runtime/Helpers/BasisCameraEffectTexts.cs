using System;
using Basis.BasisUI;
using Basis.Scripts.Settings;

/// <summary>
/// The camera's effects as its Effects drawer names them, each with what the choice comes to at the moment. Read
/// again when one of the graphics settings behind them changes, or the language.
/// </summary>
public sealed class BasisCameraEffectTexts : IDisposable
{
    private static int readings;
    private readonly string[][] choices = new string[BasisCameraEffects.All.Length][];
    private readonly bool[] inGraphics = new bool[BasisCameraEffects.All.Length];

    /// <summary>Another number after every reading, whichever camera reads.</summary>
    public int Version { get; private set; }

    public BasisCameraEffectTexts()
    {
        BasisSettingsSystem.OnSettingChanged += OnSetting;
        BasisSettingsSystem.OnSettingsFinishedChanges += OnSettings;
        BasisLocalization.OnLanguageChanged += Read;
        Read();
    }

    public void Dispose()
    {
        BasisSettingsSystem.OnSettingChanged -= OnSetting;
        BasisSettingsSystem.OnSettingsFinishedChanges -= OnSettings;
        BasisLocalization.OnLanguageChanged -= Read;
    }

    public string Choice(BasisCameraEffect effect, BasisCameraEffectUse use) => choices[(int)effect][(int)use];

    private void OnSetting(string key, string value)
    {
        if (BasisCameraEffects.IsGraphicsKey(key))
        {
            OnSettings();
        }
    }

    private void OnSettings()
    {
        foreach (BasisCameraEffect effect in BasisCameraEffects.All)
        {
            if (inGraphics[(int)effect] != BasisCameraEffects.InGraphics(effect))
            {
                Read();
                return;
            }
        }
    }

    private void Read()
    {
        foreach (BasisCameraEffect effect in BasisCameraEffects.All)
        {
            inGraphics[(int)effect] = BasisCameraEffects.InGraphics(effect);
            string[] texts = new string[BasisCameraEffects.UseKeys.Length];
            for (int Index = 0; Index < texts.Length; Index++)
            {
                texts[Index] = BasisCameraEffects.UseText(effect, (BasisCameraEffectUse)Index, true);
            }
            choices[(int)effect] = texts;
        }
        Version = ++readings;
    }
}

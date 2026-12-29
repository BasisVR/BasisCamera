using System;
using System.Collections.Generic;
using Basis.Cinematics;
using UnityEngine;

public partial class BasisHandHeldCameraUI
{
    private const float FixedPointAhead = 2f;

    /// <summary>What <see cref="SaveSettings"/> would write to the settings file now.</summary>
    public string SettingsAsText() => JsonUtility.ToJson(CreateCurrentCameraSettings(), true);

    /// <summary>
    /// Sets the camera to a saved settings text as if it had just been taken out with it, except for
    /// <see cref="KeepWhatIsNow"/>. False if the text cannot be read; nothing has changed then.
    /// </summary>
    public bool ApplySettingsText(string json)
    {
        if (HHC == null) return false;

        CameraSettings loaded;
        try
        {
            loaded = ReadSettings(json);
        }
        catch (Exception ex)
        {
            BasisDebug.LogError($"[ApplySettingsText] Failed to read settings: {ex.Message}");
            return false;
        }
        if (loaded == null) return false;

        KeepWhatIsNow(loaded, CreateCurrentCameraSettings());
        ApplySettings(loaded);
        SyncPropControlsFromState();
        HHC.NoteSettingsLoaded();
        return true;
    }

    /// <summary>The Layers switches and the turn of the camera, for a preset.</summary>
    public BasisCameraOwnPresetView CurrentView()
    {
        BasisCameraOwnPresetView view = new BasisCameraOwnPresetView { saved = HHC != null };
        if (HHC == null) return view;

        view.quarterTurns = HHC.QuarterTurns;
        view.namePlates = HHC.ShowNamePlates;
        for (int Layer = 0; Layer < 32; Layer++)
        {
            if (!IsLayerOfPresets(Layer)) continue;
            (HHC.IsCaptureLayerEnabled(Layer) ? view.shownLayers : view.hiddenLayers).Add(LayerMask.LayerToName(Layer));
        }
        return view;
    }

    /// <summary><see cref="ApplySettingsText"/> and <see cref="CurrentView"/> of a preset.</summary>
    public bool ApplyPreset(BasisCameraOwnPreset preset)
    {
        if (!ApplySettingsText(preset.settings)) return false;

        BasisCameraOwnPresetView view = preset.view;
        if (view == null || !view.saved) return true;

        SetLayers(view.shownLayers, true);
        SetLayers(view.hiddenLayers, false);
        HHC.ShowNamePlates = view.namePlates;
        HHC.SetQuarterTurns(view.quarterTurns);
        return true;
    }

    private void SetLayers(List<string> names, bool shown)
    {
        if (names == null) return;
        for (int Index = 0; Index < names.Count; Index++)
        {
            int layer = LayerMask.NameToLayer(names[Index] ?? string.Empty);
            if (IsLayerOfPresets(layer) && HHC.IsCaptureLayerEnabled(layer) != shown) HHC.SetCaptureLayerEnabled(layer, shown);
        }
    }

    /// <summary>All with a switch but the one the camera's own markers and screen are on.</summary>
    private static bool IsLayerOfPresets(int layer) => layer != BasisCameraCaptureLayers.Marker && BasisCameraCaptureLayers.IsUserTogglable(layer);

    /// <summary>
    /// What belongs to the moment or to the world the camera stands in, and not to how it is set up: places in the world, how far
    /// the dolly has got and who sees it, and the frames left on the film.
    /// </summary>
    private void KeepWhatIsNow(CameraSettings loaded, CameraSettings now)
    {
        loaded.exposuresRemaining = loaded.cameraBody == now.cameraBody ? now.exposuresRemaining : BasisHandHeldCamera.FullRoll;

        loaded.modifiers.placement.position = now.modifiers.placement.position;

        loaded.modifiers.dolly.playing = now.modifiers.dolly.playing;
        loaded.modifiers.dolly.position = now.modifiers.dolly.position;
        loaded.modifiers.dolly.syncMode = now.modifiers.dolly.syncMode;

        bool films = loaded.modifiers.subject.modifier == BasisCameraSubjectModifier.FixedPoint;
        bool filmed = now.modifiers.subject.modifier == BasisCameraSubjectModifier.FixedPoint;
        // The point it was saved with is in another place, so it films what is in front of it.
        loaded.modifiers.subject.fixedPoint = films && !filmed && HHC.captureCamera != null
            ? HHC.captureCamera.transform.position + HHC.captureCamera.transform.forward * FixedPointAhead
            : now.modifiers.subject.fixedPoint;
    }
}

public partial class BasisHandHeldCamera
{
    internal void NoteSettingsLoaded() => PresetsApplied++;
}

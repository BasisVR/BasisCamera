using System;
using System.Collections.Generic;
using Basis.Cinematics;
using Basis.HandheldCameraSystem;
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
    /// <param name="received">Leaves what belongs to this machine as it is.</param>
    public bool ApplySettingsText(string json, bool received = false)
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

        CameraSettings now = CreateCurrentCameraSettings();
        KeepWhatIsNow(loaded, now);
        if (received) BasisCameraOwnPresetShare.CopyOwnValues(now, loaded);
        ApplySettings(loaded);
        SyncPropControlsFromState();
        HHC.NoteSettingsLoaded();
        return true;
    }

    private const float MinTrackGridSize = 0.05f, MaxTrackGridSize = 2f;

    /// <summary>What a preset keeps beside the settings text. The layer of the camera's own screen is only for the camera's file.</summary>
    public BasisCameraOwnPresetView CurrentView() => ReadView(false);

    private BasisCameraOwnPresetView ReadView(bool withOwnScreen)
    {
        BasisCameraOwnPresetView view = new BasisCameraOwnPresetView { saved = HHC != null };
        if (HHC == null) return view;

        view.quarterTurns = HHC.QuarterTurns;
        view.namePlates = HHC.ShowNamePlates;
        for (int Layer = 0; Layer < 32; Layer++)
        {
            if (!IsLayerOfView(Layer, withOwnScreen)) continue;
            (HHC.IsCaptureLayerEnabled(Layer) ? view.shownLayers : view.hiddenLayers).Add(LayerMask.LayerToName(Layer));
        }

        view.choicesSaved = true;
        view.captureMode = HHC.CaptureMode.Name;
        view.closeHides = CloseHidesCamera;
        view.guides = (int)HHC.DebugGizmos.Layers;
        // The first view is read before the camera has made its track.
        BasisCameraDollyTrack track = HHC.DollyTrack ?? new BasisCameraDollyTrack();
        view.trackLooped = track.Looped;
        view.trackVisible = track.Visible;
        view.trackColorBySpeed = track.ColorBySpeed;
        view.trackGridSnap = track.GridSnap;
        view.trackGridSize = track.GridSize;
        return view;
    }

    /// <summary><see cref="ApplySettingsText"/> and <see cref="CurrentView"/> of a preset.</summary>
    public bool ApplyPreset(BasisCameraOwnPreset preset)
    {
        if (!ApplySettingsText(preset.settings, preset.received)) return false;

        ApplyView(preset.view, false);
        return true;
    }

    private BasisCameraOwnPresetView startView, closingView;

    /// <summary>The last save comes after the track has been taken down, so the view is read before that.</summary>
    internal void KeepViewForClosing()
    {
        if (HHC != null && HHC.captureCamera != null) closingView = ReadView(true);
    }

    /// <summary>What the camera's file holds: the settings and the view.</summary>
    private CameraSettings SettingsForFile()
    {
        CameraSettings settings = CreateCurrentCameraSettings();
        // Without its lens there are no layers to read, and every one of them would be saved as hidden.
        settings.view = closingView ?? (HHC != null && HHC.captureCamera != null ? ReadView(true) : lastAppliedSettings.view);
        return settings;
    }

    private void ApplyFileSettings(CameraSettings settings)
    {
        ApplySettings(settings);
        ApplyView(settings.view, true);
    }

    private void ApplyView(BasisCameraOwnPresetView view, bool withOwnScreen)
    {
        if (HHC == null || view == null || !view.saved) return;

        SetLayers(view.shownLayers, true, withOwnScreen);
        SetLayers(view.hiddenLayers, false, withOwnScreen);
        HHC.ShowNamePlates = view.namePlates;
        HHC.SetQuarterTurns(view.quarterTurns);
        if (!view.choicesSaved) return;

        HHC.SetCaptureMode(CaptureModes.Find(view.captureMode));
        CloseHidesCamera = view.closeHides;
        for (int Guide = (int)BasisCameraGizmoLayers.Frustum; Guide <= (int)BasisCameraGizmoLayers.Readouts; Guide <<= 1)
        {
            HHC.DebugGizmos.SetLayerEnabled((BasisCameraGizmoLayers)Guide, (view.guides & Guide) != 0);
        }

        HHC.InitializeModifiers();
        BasisCameraDollyTrack track = HHC.DollyTrack;
        track.Looped = view.trackLooped;
        track.SetVisible(view.trackVisible);
        track.ColorBySpeed = view.trackColorBySpeed;
        float gridSize = float.IsNaN(view.trackGridSize) ? BasisCameraDollyTrack.DefaultGridSize : view.trackGridSize;
        track.SetGridSnap(view.trackGridSnap, Mathf.Clamp(gridSize, MinTrackGridSize, MaxTrackGridSize));
    }
#if UNITY_INCLUDE_TESTS
    /// <summary>What the file holds after the camera is put away: the track is taken down before the last save.</summary>
    public string LastFileTextForTest()
    {
        KeepViewForClosing();
        HHC.DisposeModifiers();
        return FileTextForTest();
    }
    public string FileTextForTest() => JsonUtility.ToJson(SettingsForFile(), true);
    public void ApplyFileTextForTest(string json) => ApplyFileSettings(ReadSettings(json));
#endif

    private void SetLayers(List<string> names, bool shown, bool withOwnScreen)
    {
        if (names == null) return;
        for (int Index = 0; Index < names.Count; Index++)
        {
            int layer = LayerMask.NameToLayer(names[Index] ?? string.Empty);
            if (IsLayerOfView(layer, withOwnScreen) && HHC.IsCaptureLayerEnabled(layer) != shown) HHC.SetCaptureLayerEnabled(layer, shown);
        }
    }

    /// <summary>All with a switch. A preset leaves out the one the camera's own markers and screen are on.</summary>
    private static bool IsLayerOfView(int layer, bool withOwnScreen) => (withOwnScreen || layer != BasisCameraCaptureLayers.Marker) && BasisCameraCaptureLayers.IsUserTogglable(layer);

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

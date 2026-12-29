using System;
using System.Collections.Generic;
using Basis;
using Basis.HandheldCameraSystem;
using UnityEngine;

/// <summary>
/// The look, the single effects and how the camera behaves, three choices that leave each other alone. Every effect keeps its value where it always
/// was, so whatever moves one, this or the settings panel, is seen here at once. The look only remembers which it is and how strong.
/// </summary>
public partial class BasisHandHeldCamera
{
    private const float ZoomTolerance = 0.5f;
    private readonly List<CameraEffectValue> effectValues = new List<CameraEffectValue>();
    private int effectVersion = -1;

    /// <summary>The look, or <see cref="CameraLooks.None"/>. One whose package is missing is kept, and draws nothing.</summary>
    public string LookId { get; private set; } = CameraLooks.None;
    /// <summary>0 to 1.</summary>
    public float LookStrength { get; private set; } = 1f;
    /// <summary>What is written on the corner of the photo.</summary>
    public BasisCameraStamp PhotoStamp { get; private set; }
    /// <summary>What the photo is mounted in.</summary>
    public BasisCameraPrintBorder PhotoBorder { get; private set; }
    /// <summary>Goes up when the strength of the look has moved other values.</summary>
    internal int LookMoves { get; private set; }

    public bool HasLook => CameraLooks.Find(LookId) != null;

    /// <summary>Picks a look at full strength, or none. What was set by hand goes with it; the zoom, the resolution and the behaviour stay.</summary>
    public void SetLook(string id)
    {
        CameraLook look = CameraLooks.Find(id);
        LookId = look != null ? look.Id : CameraLooks.None;
        LookStrength = 1f;
        WritePicture(LookPicture(look, 1f));
        for (int Index = 0; Index < BasisCameraEffectSliders.All.Count; Index++)
        {
            BasisCameraEffectSlider slider = BasisCameraEffectSliders.All[Index];
            if (look?.Values != null && look.Values.ContainsKey(slider.Id))
            {
                SetEffect(slider, EffectStandard(slider));
            }
        }
        for (int Index = 0; Index < CameraEffects.All.Count; Index++)
        {
            SetEffect(CameraEffects.All[Index], EffectStandard(CameraEffects.All[Index]));
        }
        RefreshCameraMode();
        PresetsApplied++;
    }

    /// <summary>How much of the look there is. An effect that was changed by hand stays as it is.</summary>
    public void SetLookStrength(float strength)
    {
        CameraLook look = CameraLooks.Find(LookId);
        strength = float.IsNaN(strength) ? 1f : Mathf.Clamp01(strength);
        if (look == null || strength == LookStrength)
        {
            return;
        }
        float before = LookStrength;
        BasisCameraPicture now = ReadPicture();
        LookStrength = strength;
        WritePicture(BasisCameraPicture.Follow(now, LookPicture(look, before), LookPicture(look, strength)));
        if (look.Values != null)
        {
            foreach (KeyValuePair<string, float> value in look.Values)
            {
                BasisCameraEffectSlider slider = BasisCameraEffectSliders.Find(value.Key);
                CameraEffect effect = slider == null ? CameraEffects.Find(value.Key) : null;
                if (slider != null && BasisCameraPicture.Near(slider.Of(now), Standard(look, slider, before)))
                {
                    SetEffect(slider, Standard(look, slider, strength));
                }
                else if (effect != null && BasisCameraPicture.Near(EffectValue(effect), Standard(look, effect, before)))
                {
                    SetEffect(effect, Standard(look, effect, strength));
                }
            }
        }
        RefreshCameraMode();
        LookMoves++;
    }

    /// <summary>Whether something is not as the look has it, or, without a look, not as it comes.</summary>
    public bool IsLookChanged()
    {
        CameraLook look = CameraLooks.Find(LookId);
        BasisCameraPicture now = ReadPicture();
        if (look?.Values == null)
        {
            BasisCameraPicture wanted = LookPicture(look, LookStrength);
            if (!BasisCameraPicture.Same(now, wanted) || (look != null && now.Grading.Tonemapping != wanted.Grading.Tonemapping))
            {
                return true;
            }
        }
        else
        {
            if (now.Stamp != look.Picture.Stamp || now.Border != look.Picture.Border)
            {
                return true;
            }
            for (int Index = 0; Index < BasisCameraEffectSliders.All.Count; Index++)
            {
                BasisCameraEffectSlider slider = BasisCameraEffectSliders.All[Index];
                if (!BasisCameraPicture.Near(slider.Of(now), Standard(look, slider, LookStrength)))
                {
                    return true;
                }
            }
        }
        for (int Index = 0; Index < CameraEffects.All.Count; Index++)
        {
            CameraEffect effect = CameraEffects.All[Index];
            if (!BasisCameraPicture.Near(EffectValue(effect), Standard(look, effect, LookStrength)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>What the look prints, if anything.</summary>
    internal BasisCameraStamp LookStamp => LookPicture(CameraLooks.Find(LookId), LookStrength).Stamp;
    internal BasisCameraPrintBorder LookBorder => LookPicture(CameraLooks.Find(LookId), LookStrength).Border;
    public void SetPhotoStamp(BasisCameraStamp stamp) => PhotoStamp = SanitizeStamp((int)stamp);
    public void SetPhotoBorder(BasisCameraPrintBorder border) => PhotoBorder = SanitizeBorder((int)border);
    private static BasisCameraStamp SanitizeStamp(int stamp) => stamp >= (int)BasisCameraStamp.None && stamp <= (int)BasisCameraStamp.Timecode ? (BasisCameraStamp)stamp : BasisCameraStamp.None;
    private static BasisCameraPrintBorder SanitizeBorder(int border) => border == (int)BasisCameraPrintBorder.Instant ? BasisCameraPrintBorder.Instant : BasisCameraPrintBorder.None;

    /// <summary>
    /// Which camera it behaves like: how many shots, how long they take, the flash, the size of the picture and the zoom it starts with. The picture's
    /// look stays as it is.
    /// </summary>
    public void SetBehaviour(BasisCameraBodyKind kind)
    {
        kind = BasisCameraBodies.Sanitize((int)kind);
        BasisCameraBodyKind before = Body;
        if (kind == before || CaptureMode.IsBusy(this))
        {
            return;
        }
        bool zoomIsItsOwn = captureCamera != null && TryGetBehaviourZoom(before, out float own) && Mathf.Abs(captureCamera.fieldOfView - own) < ZoomTolerance;
        SetBody(kind, freshLoad: true);
        // A zoom somebody turned to is only given up for a camera whose own is part of it.
        if (TryGetBehaviourZoom(kind, out float zoom) && (kind != BasisCameraBodyKind.Digital || zoomIsItsOwn))
        {
            SetFieldOfView(zoom);
        }
        SyncPropUiAfterModeChange();
        RefreshCameraMode();
        PresetsApplied++;
    }
    private static bool TryGetBehaviourZoom(BasisCameraBodyKind kind, out float zoom)
    {
        bool known = BasisCameraModePresets.TryGet(BasisCameraModePresets.ModeOf(kind), out BasisCameraModePreset preset);
        zoom = preset.Fov;
        return known;
    }

    public float EffectValue(BasisCameraEffectSlider slider) => slider.Of(ReadPicture());
    public float EffectValue(CameraEffect effect)
    {
        CameraEffectValue kept = FindEffectValue(effect.Id);
        return kept != null ? effect.Sanitize(kept.value) : effect.Default;
    }
    /// <summary>What it goes back to: its share of the look, or its default without one.</summary>
    public float EffectStandard(BasisCameraEffectSlider slider) => Standard(CameraLooks.Find(LookId), slider, LookStrength);
    public float EffectStandard(CameraEffect effect) => Standard(CameraLooks.Find(LookId), effect, LookStrength);

    public void SetEffect(BasisCameraEffectSlider slider, float value)
    {
        if (HandHeld != null && HandHeld.HHC != null)
        {
            slider.Set(HandHeld, Mathf.Clamp(value, slider.Min, slider.Max));
        }
    }
    public void SetEffect(CameraEffect effect, float value)
    {
        value = effect.Sanitize(value);
        if (value == EffectValue(effect))
        {
            return;
        }
        CameraEffectValue kept = FindEffectValue(effect.Id);
        if (value == effect.Default)
        {
            effectValues.Remove(kept);
        }
        else if (kept != null)
        {
            kept.value = value;
        }
        else
        {
            effectValues.Add(new CameraEffectValue { id = effect.Id, value = value });
        }
        ApplyEffect(effect, value);
    }

    private static BasisCameraPicture LookPicture(CameraLook look, float strength) => look != null ? BasisCameraPicture.Lerp(BasisCameraPicture.Shipped, look.Picture, strength) : BasisCameraPicture.Shipped;
    private static float Standard(CameraLook look, BasisCameraEffectSlider slider, float strength)
    {
        if (look?.Values != null && look.Values.TryGetValue(slider.Id, out float value))
        {
            return Mathf.Lerp(slider.Of(BasisCameraPicture.Shipped), Mathf.Clamp(value, slider.Min, slider.Max), strength);
        }
        return slider.Of(LookPicture(look, strength));
    }
    private static float Standard(CameraLook look, CameraEffect effect, float strength)
    {
        if (look?.Values == null || !look.Values.TryGetValue(effect.Id, out float value))
        {
            return effect.Default;
        }
        value = effect.Sanitize(value);
        return effect.Options != null ? (strength > 0f ? value : effect.Default) : Mathf.Lerp(effect.Default, value, strength);
    }

    private BasisCameraPicture ReadPicture() => new BasisCameraPicture(BasisCameraModePresets.ReadLook(MetaData, CaptureTonemapping), BasisCameraModePresets.ReadMotionBlur(MetaData), PhotoStamp, PhotoBorder);
    private void WritePicture(in BasisCameraPicture picture)
    {
        PhotoStamp = picture.Stamp;
        PhotoBorder = picture.Border;
        SetCaptureTonemapping(picture.Grading.Tonemapping);
        if (HandHeld != null && HandHeld.HHC != null)
        {
            BasisCameraModePresets.WriteLook(HandHeld, picture.Grading);
            HandHeld.ChangeMotionBlur(picture.MotionBlur);
        }
    }

    /// <summary>A whole preset brings its look and its behaviour together.</summary>
    private void TakeLookOf(BasisCameraMode mode)
    {
        LookId = BasisCameraModePresets.LookOf(mode);
        LookStrength = 1f;
        PhotoStamp = BodyTraits.Stamp;
        PhotoBorder = BodyTraits.PrintBorder;
        for (int Index = 0; Index < CameraEffects.All.Count; Index++)
        {
            SetEffect(CameraEffects.All[Index], CameraEffects.All[Index].Default);
        }
    }

    internal void SaveLook(BasisHandHeldCameraUI.CameraSettings settings)
    {
        settings.lookId = LookId;
        settings.lookStrength = LookStrength;
        settings.photoStamp = (int)PhotoStamp;
        settings.photoBorder = (int)PhotoBorder;
        settings.effectValues = new List<CameraEffectValue>(effectValues.Count);
        for (int Index = 0; Index < effectValues.Count; Index++)
        {
            settings.effectValues.Add(new CameraEffectValue { id = effectValues[Index].id, value = effectValues[Index].value });
        }
    }
    /// <summary>After the body and the grading. A file from before looks says what the picture was by its body and its values.</summary>
    internal void RestoreLook(BasisHandHeldCameraUI.CameraSettings settings)
    {
        PhotoStamp = settings.photoStamp >= 0 ? SanitizeStamp(settings.photoStamp) : BodyTraits.Stamp;
        PhotoBorder = settings.photoBorder >= 0 ? SanitizeBorder(settings.photoBorder) : BodyTraits.PrintBorder;
        LookStrength = float.IsNaN(settings.lookStrength) ? 1f : Mathf.Clamp01(settings.lookStrength);
        LookId = settings.lookId ?? CameraLooks.None;
        if (LookId == BasisHandHeldCameraUI.CameraSettings.LookNotRecorded)
        {
            LookStrength = 1f;
            LookId = RecogniseLook();
        }

        effectValues.Clear();
        for (int Index = 0; settings.effectValues != null && Index < settings.effectValues.Count; Index++)
        {
            CameraEffectValue saved = settings.effectValues[Index];
            if (saved != null && !string.IsNullOrEmpty(saved.id) && FindEffectValue(saved.id) == null)
            {
                effectValues.Add(new CameraEffectValue { id = saved.id, value = saved.value });
            }
        }
        effectVersion = CameraEffects.Version;
        for (int Index = CameraEffects.All.Count - 1; Index >= 0; Index--)
        {
            ApplyEffect(CameraEffects.All[Index], EffectValue(CameraEffects.All[Index]));
        }
    }
    private string RecogniseLook()
    {
        BasisCameraPicture now = ReadPicture();
        for (int Index = 0; Index < CameraLooks.All.Count; Index++)
        {
            CameraLook look = CameraLooks.All[Index];
            if (look.Values == null && BasisCameraPicture.Same(now, look.Picture))
            {
                return look.Id;
            }
        }
        // Its grading was changed by hand, but it was still that camera.
        return BasisCameraModePresets.LookOf(BasisCameraModePresets.ModeOf(Body));
    }

    /// <summary>Hands the values of effects that have come since the last call to them.</summary>
    private void SyncEffects()
    {
        if (effectVersion == CameraEffects.Version)
        {
            return;
        }
        effectVersion = CameraEffects.Version;
        for (int Index = CameraEffects.All.Count - 1; Index >= 0; Index--)
        {
            CameraEffect effect = CameraEffects.All[Index];
            if (FindEffectValue(effect.Id) != null)
            {
                ApplyEffect(effect, EffectValue(effect));
            }
        }
    }
    private void ApplyEffect(CameraEffect effect, float value)
    {
        try
        {
            effect.Apply(this, value);
        }
        catch (Exception e)
        {
            BasisDebug.LogError($"Camera effect '{effect.Id}' failed and was removed: {e}", BasisDebug.LogTag.Camera);
            CameraEffects.Remove(effect.Id);
        }
    }
    private CameraEffectValue FindEffectValue(string id)
    {
        for (int Index = 0; Index < effectValues.Count; Index++)
        {
            if (effectValues[Index].id == id)
            {
                return effectValues[Index];
            }
        }
        return null;
    }
}

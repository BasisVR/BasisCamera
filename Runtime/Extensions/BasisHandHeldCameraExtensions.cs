using System;
using System.Collections.Generic;
using Basis;
using Basis.HandheldCameraSystem;
public partial class BasisHandHeldCamera
{
    private readonly List<CameraExtension> extensions = new List<CameraExtension>();
    private readonly List<CameraExtensionDefinition> failedExtensions = new List<CameraExtensionDefinition>();
    private readonly List<CameraExtensionSettings> extensionSettings = new List<CameraExtensionSettings>();
    private int extensionVersion = -1;

    /// <summary>This camera's instance of an extension, or null when it has none.</summary>
    public T GetExtension<T>() where T : CameraExtension
    {
        for (int Index = 0; Index < extensions.Count; Index++)
        {
            if (extensions[Index] is T found)
            {
                return found;
            }
        }
        return null;
    }
    /// <summary>Attaches what has been added since the last call, lets go of what has been removed, and ticks the rest.</summary>
    public void TickExtensions(float deltaTime)
    {
        SyncEffects();
        if (extensionVersion != CameraExtensions.Version)
        {
            SyncExtensions();
        }
        for (int Index = 0; Index < extensions.Count; Index++)
        {
            CameraExtension extension = extensions[Index];
            try
            {
                extension.Tick(deltaTime);
            }
            catch (Exception e)
            {
                DropFailed(extension, e);
                Index--;
            }
        }
    }
    private void SyncExtensions()
    {
        extensionVersion = CameraExtensions.Version;
        IReadOnlyList<CameraExtensionDefinition> wanted = CameraExtensions.All;
        for (int Index = extensions.Count - 1; Index >= 0; Index--)
        {
            if (IndexOf(wanted, extensions[Index].Definition) < 0)
            {
                Detach(extensions[Index]);
            }
        }
        for (int Index = 0; Index < wanted.Count; Index++)
        {
            if (!IsAttached(wanted[Index]) && !failedExtensions.Contains(wanted[Index]))
            {
                Attach(wanted[Index]);
            }
        }
        extensions.Sort((a, b) => IndexOf(wanted, a.Definition).CompareTo(IndexOf(wanted, b.Definition)));
    }
    private static int IndexOf(IReadOnlyList<CameraExtensionDefinition> list, CameraExtensionDefinition definition)
    {
        for (int Index = 0; Index < list.Count; Index++)
        {
            if (list[Index] == definition)
            {
                return Index;
            }
        }
        return -1;
    }
    private bool IsAttached(CameraExtensionDefinition definition)
    {
        for (int Index = 0; Index < extensions.Count; Index++)
        {
            if (extensions[Index].Definition == definition)
            {
                return true;
            }
        }
        return false;
    }
    private void Attach(CameraExtensionDefinition definition)
    {
        CameraExtension extension = null;
        try
        {
            extension = definition.Create();
            extension.Definition = definition;
            extension.Camera = this;
            extensions.Add(extension);
            extension.OnAttached();
            extension.LoadSettings(FindExtensionSettings(definition.Id)?.saved);
        }
        catch (Exception e)
        {
            if (extension != null && extensions.Contains(extension))
            {
                DropFailed(extension, e);
                return;
            }
            failedExtensions.Add(definition);
            LogExtension(definition.Id, e);
        }
    }
    private void Detach(CameraExtension extension)
    {
        KeepExtensionSettings(extension);
        Release(extension);
    }
    /// <summary>Its saved settings are left as they were, since whatever it holds now may be half made.</summary>
    private void DropFailed(CameraExtension extension, Exception e)
    {
        failedExtensions.Add(extension.Definition);
        LogExtension(extension.Id, e);
        Release(extension);
    }
    private void Release(CameraExtension extension)
    {
        extensions.Remove(extension);
        try
        {
            extension.OnDetached();
        }
        catch (Exception e)
        {
            LogExtension(extension.Id, e);
        }
    }
    private static void LogExtension(string id, Exception e) => BasisDebug.LogError($"Camera add-on '{id}' failed and was taken off this camera: {e}", BasisDebug.LogTag.Camera);
    private void ShutdownExtensions()
    {
        while (extensions.Count > 0)
        {
            Detach(extensions[extensions.Count - 1]);
        }
    }
    private void TellExtensionsShotSaved(LastShotKind kind, string path)
    {
        for (int Index = 0; Index < extensions.Count; Index++)
        {
            CameraExtension extension = extensions[Index];
            try
            {
                extension.OnShotSaved(kind, path);
            }
            catch (Exception e)
            {
                DropFailed(extension, e);
                Index--;
            }
        }
    }

    private CameraExtensionSettings FindExtensionSettings(string id)
    {
        for (int Index = 0; Index < extensionSettings.Count; Index++)
        {
            if (extensionSettings[Index].id == id)
            {
                return extensionSettings[Index];
            }
        }
        return null;
    }
    private void KeepExtensionSettings(CameraExtension extension)
    {
        string saved;
        try
        {
            saved = extension.SaveSettings();
        }
        catch (Exception e)
        {
            LogExtension(extension.Id, e);
            return;
        }
        CameraExtensionSettings kept = FindExtensionSettings(extension.Id);
        if (saved == null)
        {
            extensionSettings.Remove(kept);
            return;
        }
        if (kept == null)
        {
            kept = new CameraExtensionSettings { id = extension.Id };
            extensionSettings.Add(kept);
        }
        kept.saved = saved;
    }
    internal List<CameraExtensionSettings> SaveExtensionSettings()
    {
        for (int Index = 0; Index < extensions.Count; Index++)
        {
            KeepExtensionSettings(extensions[Index]);
        }
        List<CameraExtensionSettings> copy = new List<CameraExtensionSettings>(extensionSettings.Count);
        for (int Index = 0; Index < extensionSettings.Count; Index++)
        {
            copy.Add(new CameraExtensionSettings { id = extensionSettings[Index].id, saved = extensionSettings[Index].saved });
        }
        return copy;
    }
    internal void LoadExtensionSettings(List<CameraExtensionSettings> loaded)
    {
        extensionSettings.Clear();
        for (int Index = 0; loaded != null && Index < loaded.Count; Index++)
        {
            if (loaded[Index] != null && !string.IsNullOrEmpty(loaded[Index].id) && FindExtensionSettings(loaded[Index].id) == null)
            {
                extensionSettings.Add(new CameraExtensionSettings { id = loaded[Index].id, saved = loaded[Index].saved });
            }
        }
        for (int Index = 0; Index < extensions.Count; Index++)
        {
            CameraExtension extension = extensions[Index];
            try
            {
                extension.LoadSettings(FindExtensionSettings(extension.Id)?.saved);
            }
            catch (Exception e)
            {
                DropFailed(extension, e);
                Index--;
            }
        }
    }
}

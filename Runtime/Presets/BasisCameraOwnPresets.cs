using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Basis.Cinematics
{
    /// <summary>
    /// The player's own camera presets, one file each, so that a damaged one takes no other with it. A damaged file is renamed,
    /// never deleted.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisCameraOwnPresets
    {
        public const string FolderName = "CameraPresets";
        public const int MaxPresets = 64;
        private const long MaxFileBytes = 1024 * 1024;

        private static List<BasisCameraOwnPreset> _presets;

        /// <summary>Goes up whenever one is stored or taken off.</summary>
        public static int Version => _version;
        private static int _version;

        /// <summary>By name.</summary>
        public static IReadOnlyList<BasisCameraOwnPreset> Presets
        {
            get
            {
                EnsureLoaded();
                return _presets;
            }
        }

        public static BasisCameraOwnPreset Find(string name)
        {
            EnsureLoaded();
            for (int Index = 0; Index < _presets.Count; Index++)
            {
                if (BasisCameraOwnPreset.NamesMatch(_presets[Index].name, name)) return _presets[Index];
            }
            return null;
        }

        /// <summary>Replaces the one that has this name already.</summary>
        /// <param name="error">Localization key saying why nothing was saved, or null.</param>
        public static bool Store(string name, string settings, out string error, BasisCameraOwnPresetView view = null, bool received = false)
        {
            string cleaned = BasisCameraOwnPreset.CleanName(name);
            if (cleaned == null)
            {
                error = "camera.userMode.error.empty";
                return false;
            }

            BasisCameraOwnPreset former = Find(cleaned);
            if (former == null && _presets.Count >= MaxPresets)
            {
                error = "camera.userMode.error.full";
                return false;
            }

            BasisCameraOwnPreset preset = new BasisCameraOwnPreset
            {
                name = cleaned,
                settings = settings,
                view = view,
                received = received,
                file = former != null ? former.file : Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".json"),
            };
            if (!Write(preset))
            {
                error = "camera.ownPreset.error.file";
                return false;
            }

            _version++;
            _presets.Remove(former);
            _presets.Add(preset);
            Sort();
            error = null;
            return true;
        }

        /// <summary>
        /// Keeps a preset somebody shared. It never replaces one of the player's own: a name that is taken gets a number. One that is
        /// there already is not stored again.
        /// </summary>
        /// <param name="error">Localization key saying why nothing was saved, or null.</param>
        public static bool Adopt(BasisCameraOwnPreset preset, out string storedName, out string error)
        {
            EnsureLoaded();
            string view = JsonUtility.ToJson(preset.view);
            for (int Index = 0; Index < _presets.Count; Index++)
            {
                if (!_presets[Index].received || _presets[Index].settings != preset.settings || JsonUtility.ToJson(_presets[Index].view) != view) continue;
                storedName = _presets[Index].name;
                error = null;
                return true;
            }

            string name = preset.name;
            for (int Number = 2; Find(name) != null; Number++)
            {
                string ending = " " + Number;
                int room = BasisCameraOwnPreset.MaxNameLength - ending.Length;
                name = BasisCameraOwnPreset.CleanName(preset.name.Length > room ? preset.name.Substring(0, room) : preset.name) + ending;
            }
            storedName = Store(name, preset.settings, out error, preset.view, true) ? name : null;
            return storedName != null;
        }

        public static bool Remove(BasisCameraOwnPreset preset, out string error)
        {
            error = null;
            EnsureLoaded();
            if (!_presets.Contains(preset)) return true;
            try
            {
                File.Delete(preset.file);
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"[BasisCameraOwnPresets] Could not delete a preset: {ex.Message}");
                error = "camera.ownPreset.error.file";
                return false;
            }
            _version++;
            _presets.Remove(preset);
            return true;
        }

        /// <summary>Takes a preset whose settings cannot be read off the list and keeps its file under another name.</summary>
        public static void SetAside(BasisCameraOwnPreset preset)
        {
            EnsureLoaded();
            if (_presets.Remove(preset))
            {
                _version++;
                SetAside(preset.file);
            }
        }

        private static void SetAside(string file)
        {
            try
            {
                File.Move(file, $"{file}.{DateTime.UtcNow.Ticks}.damaged");
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"[BasisCameraOwnPresets] Could not set a damaged preset aside: {ex.Message}");
            }
        }

        private static void Sort() => _presets.Sort((a, b) =>
        {
            int byName = string.Compare(a.name, b.name, StringComparison.CurrentCultureIgnoreCase);
            return byName != 0 ? byName : string.CompareOrdinal(a.file, b.file);
        });

        // ---- Storage -----------------------------------------------------------------------

#if UNITY_INCLUDE_TESTS
        /// <summary>Tests save and delete, so they never get the player's own folder.</summary>
        public static string DirectoryOverrideForTest;
        public static void ResetCacheForTest() => _presets = null;

        private static string Folder => Path.Combine(string.IsNullOrEmpty(DirectoryOverrideForTest) ? Application.persistentDataPath : DirectoryOverrideForTest, FolderName);
#else
        private static string Folder => Path.Combine(Application.persistentDataPath, FolderName);
#endif

        private static void EnsureLoaded()
        {
            if (_presets != null) return;

            _presets = new List<BasisCameraOwnPreset>();
            string[] files;
            try
            {
                if (!Directory.Exists(Folder)) return;
                files = Directory.GetFiles(Folder, "*.json");
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"[BasisCameraOwnPresets] Could not open the preset folder: {ex.Message}");
                return;
            }

            for (int Index = 0; Index < files.Length; Index++)
            {
                Load(files[Index]);
            }
            Sort();
        }

        private static void Load(string file)
        {
            string text;
            try
            {
                text = new FileInfo(file).Length <= MaxFileBytes ? File.ReadAllText(file) : null;
            }
            catch (Exception ex)
            {
                // Out of reach just now, which says nothing about what is in it.
                BasisDebug.LogError($"[BasisCameraOwnPresets] Could not read a preset: {ex.Message}");
                return;
            }

            BasisCameraOwnPreset preset = null;
            try
            {
                preset = string.IsNullOrEmpty(text) ? null : JsonUtility.FromJson<BasisCameraOwnPreset>(text);
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"[BasisCameraOwnPresets] A preset is damaged: {ex.Message}");
            }

            string name = BasisCameraOwnPreset.CleanName(preset?.name);
            if (name == null || string.IsNullOrEmpty(preset.settings))
            {
                SetAside(file);
                return;
            }

            preset.name = name;
            preset.file = file;
            _presets.Add(preset);
        }

        private static bool Write(BasisCameraOwnPreset preset)
        {
            string temp = preset.file + ".tmp";
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(temp, JsonUtility.ToJson(preset, true));
                if (File.Exists(preset.file))
                {
                    File.Replace(temp, preset.file, null);
                }
                else
                {
                    File.Move(temp, preset.file);
                }
                return true;
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"[BasisCameraOwnPresets] Could not save a preset: {ex.Message}");
                return false;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using static SerializableBasis;
using CameraSettings = BasisHandHeldCameraUI.CameraSettings;

namespace Basis.Cinematics
{
    /// <summary>
    /// Hands the settings of a camera to the room as one of the player's own presets. What belongs to the sharer's machine or
    /// world is not sent, and whoever loads the preset keeps their own.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisCameraOwnPresetShare
    {
        private const float LargestNumber = 1000000f;
        private const int MaxLayerNames = 32;
        private static readonly Color OrbColor = new Color(1f, 0.72f, 0.35f, 1f);

        private static bool _registered;

        public static void Register()
        {
            if (_registered) return;
            _registered = true;

            BasisContentSharePayloadRegistry.Register(new BasisContentSharePayloadKind
            {
                Type = ContentShareType.CameraPreset,
                Name = "Camera Preset",
                NameKey = "content.share.type.cameraPreset",
                Color = OrbColor,
                ShareableKind = BasisShareableKind.CameraPreset,
                Describe = payload => Read(payload)?.name,
                Accept = Accept,
            });
        }

        /// <param name="error">Localization key saying why nothing was shared, or null.</param>
        public static bool Share(string name, string settings, BasisCameraOwnPresetView view, out string error)
        {
            string payload = Write(name, settings, view);
            if (payload == null)
            {
                error = "camera.ownPreset.error.damaged";
                return false;
            }
            if (payload.Length > ContentSharePayload.MaxLength)
            {
                error = "camera.ownPreset.error.shareTooLarge";
                return false;
            }

            error = null;
            Register();
            BasisContentShareManager.ShareInlinePayload(payload, ContentShareType.CameraPreset);
            return true;
        }

        /// <summary>Null when the settings cannot be read.</summary>
        public static string Write(string name, string settings, BasisCameraOwnPresetView view)
        {
            string cleaned = BasisCameraOwnPreset.CleanName(name);
            string sent = cleaned != null ? WithoutOwnValues(settings) : null;
            return sent == null ? null : JsonUtility.ToJson(new BasisCameraOwnPreset { name = cleaned, settings = sent, view = view });
        }

        /// <summary>What another client wrote, checked. Null when it is no preset or one that no camera could have.</summary>
        public static BasisCameraOwnPreset Read(string payload)
        {
            if (string.IsNullOrEmpty(payload) || payload.Length > ContentSharePayload.MaxLength) return null;

            BasisCameraOwnPreset preset;
            try
            {
                preset = JsonUtility.FromJson<BasisCameraOwnPreset>(payload);
            }
            catch (Exception ex)
            {
                BasisDebug.LogWarning($"A shared camera preset could not be read: {ex.Message}");
                return null;
            }

            string name = BasisCameraOwnPreset.CleanName(preset?.name);
            string settings = name != null ? WithoutOwnValues(preset.settings) : null;
            return settings == null ? null : new BasisCameraOwnPreset { name = name, settings = settings, view = Checked(preset.view), received = true };
        }

        private static string Accept(string payload)
        {
            BasisCameraOwnPreset preset = Read(payload);
            if (preset == null) return null;
            if (BasisCameraOwnPresets.Adopt(preset, out string storedName, out string error)) return storedName;

            BasisDebug.LogWarning($"A shared camera preset was not saved: {error}");
            return null;
        }

        /// <summary>
        /// Values about this machine, its windows and streams, who may take the camera and what installed extensions saved. They
        /// go from <paramref name="from"/> to <paramref name="to"/>.
        /// </summary>
        public static void CopyOwnValues(CameraSettings from, CameraSettings to)
        {
            to.streamTransport = from.streamTransport;
            to.streamWidth = from.streamWidth;
            to.streamHeight = from.streamHeight;
            to.streamFrameRate = from.streamFrameRate;
            to.streamQuality = from.streamQuality;
            to.streamPort = from.streamPort;
            to.streamSenderName = from.streamSenderName;
            to.directToScreen = from.directToScreen;
            to.directToScreenDisplay = from.directToScreenDisplay;
            to.directToScreenResolution = from.directToScreenResolution;
            to.puckSharing = from.puckSharing;
            to.extensions = from.extensions;
        }

        private static string WithoutOwnValues(string settings)
        {
            if (string.IsNullOrEmpty(settings)) return null;
            try
            {
                CameraSettings read = BasisHandHeldCameraUI.ReadSettings(settings);
                if (read == null) return null;

                CameraSettings standard = new CameraSettings();
                CopyOwnValues(standard, read);
                read.exposuresRemaining = standard.exposuresRemaining;
                read.view = standard.view;
                read.modifiers.placement.position = Vector3.zero;
                read.modifiers.subject.fixedPoint = Vector3.zero;
                read.modifiers.dolly.playing = false;
                read.modifiers.dolly.position = 0f;
                read.modifiers.dolly.syncMode = standard.modifiers.dolly.syncMode;

                read.fov = Mathf.Clamp(read.fov, 1f, 170f);
                read.sensorSizeX = Mathf.Clamp(read.sensorSizeX, 1f, 200f);
                read.sensorSizeY = Mathf.Clamp(read.sensorSizeY, 1f, 200f);
                if (!Enum.IsDefined(typeof(BasisCameraMode), read.cameraMode)) read.cameraMode = standard.cameraMode;
                if (!Enum.IsDefined(typeof(BasisCameraBackgroundMode), read.backgroundMode)) read.backgroundMode = standard.backgroundMode;

                string text = JsonUtility.ToJson(read);
                return HoldsOnlyUsableNumbers(text) ? text : null;
            }
            catch (Exception ex)
            {
                BasisDebug.LogWarning($"Camera settings for a share could not be read: {ex.Message}");
                return null;
            }
        }

        /// <summary>No setting of a camera is infinite, undefined or in the millions.</summary>
        public static bool HoldsOnlyUsableNumbers(string json)
        {
            for (int Index = 0; Index < json.Length; Index++)
            {
                char character = json[Index];
                if (character == '"')
                {
                    for (Index++; Index < json.Length && json[Index] != '"'; Index++)
                    {
                        if (json[Index] == '\\') Index++;
                    }
                    continue;
                }
                if (character == 'N' || character == 'I' || character == 'i') return false;
                if (character != '-' && (character < '0' || character > '9')) continue;

                int start = Index;
                while (Index < json.Length && "+-.eE0123456789".IndexOf(json[Index]) >= 0) Index++;
                if (!double.TryParse(json.Substring(start, Index - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) return false;
                if (!(Math.Abs(number) <= LargestNumber)) return false;
                Index--;
            }
            return true;
        }

        private static BasisCameraOwnPresetView Checked(BasisCameraOwnPresetView view)
        {
            if (view == null) return null;
            view.shownLayers = Shorten(view.shownLayers);
            view.hiddenLayers = Shorten(view.hiddenLayers);
            return view;
        }

        private static List<string> Shorten(List<string> names) => names != null && names.Count > MaxLayerNames ? names.GetRange(0, MaxLayerNames) : names;
    }
}

using System;
using System.Collections.Generic;
using Basis.BasisUI;
using Unity.Scripting.LifecycleManagement;

namespace Basis.HandheldCameraSystem
{
    /// <summary>What the Effects drawer and the settings panel call things.</summary>
    [NoAutoStaticsCleanup]
    internal static class CameraEffectTexts
    {
        public const string TitleKey = "settings.perf.group.effects", LookKey = "camera.look", StrengthKey = "camera.look.strength", NoneKey = "camera.tonemapping.none";
        public const string BehaviourKey = "camera.behaviour", StampKey = "camera.stamp", BorderKey = "camera.printBorder";
        /// <summary>By <see cref="BasisCameraBodyKind"/>.</summary>
        public static readonly string[] BehaviourKeys = { "camera.behaviour.normal", BasisCameraBodies.TitleKey(BasisCameraBodyKind.Disposable), BasisCameraBodies.TitleKey(BasisCameraBodyKind.Instant), BasisCameraBodies.TitleKey(BasisCameraBodyKind.Camcorder), BasisCameraBodies.TitleKey(BasisCameraBodyKind.Security) };
        /// <summary>By <see cref="BasisCameraStamp"/>.</summary>
        public static readonly string[] StampKeys = { NoneKey, "camera.stamp.date", "camera.stamp.clock" };
        /// <summary>By <see cref="BasisCameraPrintBorder"/>.</summary>
        public static readonly string[] BorderKeys = { NoneKey, "camera.modePreset.instant" };

        public static string[] Texts(IReadOnlyList<string> keys)
        {
            string[] texts = new string[keys.Count];
            for (int Index = 0; Index < texts.Length; Index++)
            {
                texts[Index] = CameraText.Of(keys[Index]);
            }
            return texts;
        }
    }
}

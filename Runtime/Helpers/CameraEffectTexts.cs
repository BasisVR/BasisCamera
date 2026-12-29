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
        public const string TitleKey = "settings.perf.group.effects", LookKey = "camera.look", StrengthKey = "camera.look.strength", ChangedKey = "camera.look.changed", CustomKey = "camera.modePreset.custom", NoneKey = "camera.tonemapping.none";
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

        /// <summary>The names of the looks, none first. After them, for a camera that has moved away from one, the same names marked as changed.</summary>
        public sealed class Looks
        {
            private readonly string[] _names;
            private readonly string[] _ids;

            public Looks()
            {
                IReadOnlyList<CameraLook> looks = CameraLooks.All;
                Count = looks.Count + 1;
                _names = new string[Count * 2];
                _ids = new string[Count];
                string changed = CameraText.Of(ChangedKey);
                _ids[0] = CameraLooks.None;
                _names[0] = CameraText.Of(NoneKey);
                _names[Count] = CameraText.Of(CustomKey);
                for (int Index = 1; Index < Count; Index++)
                {
                    _ids[Index] = looks[Index - 1].Id;
                    _names[Index] = CameraText.Of(looks[Index - 1].Label);
                    _names[Count + Index] = string.Format(changed, _names[Index]);
                }
            }
            public int Count { get; }
            public string NameOf(int index) => _names[index];
            public string IdOf(int index) => _ids[index];
            /// <summary>Where the camera's look is in the names.</summary>
            public int IndexOf(BasisHandHeldCamera camera)
            {
                int index = Math.Max(0, Array.IndexOf(_ids, camera.LookId));
                return camera.IsLookChanged() ? index + Count : index;
            }
        }
    }
}

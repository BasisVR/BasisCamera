using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// Values for several effects at once, picked from the Look list. A look changes the picture only: never the zoom, the resolution or how the
    /// camera behaves. Register with <see cref="CameraLooks.Add"/>.
    /// </summary>
    public sealed class CameraLook
    {
        public string Id { get; }
        /// <summary>A localization key, or the text itself.</summary>
        public string Label { get; }
        public int Order { get; }
        /// <summary>By the id of the effect, in the units its slider shows. See <see cref="BasisCameraEffectSliders"/> for the camera's own.</summary>
        internal readonly IReadOnlyDictionary<string, float> Values;
        internal readonly BasisCameraPicture Picture;

        /// <param name="values">What the look sets, by the id of the effect: one of the camera's own in <see cref="BasisCameraEffectSliders"/>, or one added to <see cref="CameraEffects"/>. Everything else goes to its default.</param>
        public CameraLook(string id, string label, IReadOnlyDictionary<string, float> values, int order = 0)
        {
            Id = id;
            Label = label;
            Order = order;
            Values = values ?? throw new ArgumentNullException(nameof(values));
            Picture = BasisCameraPicture.Shipped;
        }
        internal CameraLook(string id, string label, in BasisCameraPicture picture, int order)
        {
            Id = id;
            Label = label;
            Order = order;
            Picture = picture;
        }
    }

    /// <summary>The looks a camera offers, its own and those of packages.</summary>
    [NoAutoStaticsCleanup]
    public static class CameraLooks
    {
        /// <summary>The look of a camera without one.</summary>
        public const string None = "";
        private static readonly CameraRegistry<CameraLook> registry = new CameraRegistry<CameraLook>(item => item.Id, item => item.Order);

        static CameraLooks()
        {
            int order = -100;
            foreach (BasisCameraMode mode in new[] { BasisCameraMode.Disposable, BasisCameraMode.Instant, BasisCameraMode.Camcorder, BasisCameraMode.Security })
            {
                registry.Add(new CameraLook(BasisCameraModePresets.LookOf(mode), BasisCameraModes.Get(mode).TitleKey, BasisCameraPicture.Of(mode), order++));
            }
        }

        internal static int Version => registry.Version;
        internal static IReadOnlyList<CameraLook> All => registry.All;

        public static void Add(CameraLook look)
        {
            registry.Add(look);
            CameraDrawers.RebuildEffects();
        }
        public static bool Remove(string id)
        {
            bool removed = registry.Remove(id);
            if (removed)
            {
                CameraDrawers.RebuildEffects();
            }
            return removed;
        }
        internal static int IndexOf(string id)
        {
            for (int Index = 0; Index < registry.All.Count; Index++)
            {
                if (registry.All[Index].Id == id)
                {
                    return Index;
                }
            }
            return -1;
        }
        internal static CameraLook Find(string id)
        {
            int index = IndexOf(id);
            return index >= 0 ? registry.All[index] : null;
        }
    }
}

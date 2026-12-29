using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// One effect of the picture: a strength on a slider, or a choice from a list. The camera keeps the value, shows it on its Effects drawer and
    /// in the settings panel, and saves it. Register with <see cref="CameraEffects"/>.
    /// </summary>
    public sealed class CameraEffect
    {
        public string Id { get; }
        /// <summary>A localization key, or the text itself.</summary>
        public string Label { get; }
        public float Min { get; }
        public float Max { get; }
        public float Step { get; }
        public float Default { get; }
        /// <summary>The names of the choices, whose value is their place in the list. Null for a slider.</summary>
        public IReadOnlyList<string> Options { get; }
        public int Order { get; }
        internal readonly Action<BasisHandHeldCamera, float> Apply;

        internal CameraEffect(string id, string label, float min, float max, float step, float standard, IReadOnlyList<string> options, Action<BasisHandHeldCamera, float> apply, int order)
        {
            Id = id;
            Label = label;
            Min = min;
            Max = max;
            Step = step;
            Default = standard;
            Options = options;
            Apply = apply ?? throw new ArgumentNullException(nameof(apply));
            Order = order;
        }

        public float Sanitize(float value) => float.IsNaN(value) ? Default : Math.Clamp(Options != null ? (float)Math.Round(value) : value, Min, Max);
    }

    /// <summary>
    /// The effects packages have added. The camera calls <c>apply</c> whenever a value changes, and once when a camera opens with one that is not the
    /// default. An effect that has to do something every frame keeps its state on a <see cref="CameraExtension"/> and rests while its value is off.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class CameraEffects
    {
        private static readonly CameraRegistry<CameraEffect> registry = new CameraRegistry<CameraEffect>(item => item.Id, item => item.Order);

        internal static int Version => registry.Version;
        public static IReadOnlyList<CameraEffect> All => registry.All;

        /// <param name="id">Unique, such as the package name and the effect. Saved values are filed under it, so keep it the same between versions.</param>
        /// <param name="label">A localization key, or the text itself.</param>
        /// <param name="step">How far the buttons above and below the slider move it.</param>
        public static void AddSlider(string id, string label, float min, float max, float step, float standard, Action<BasisHandHeldCamera, float> apply, int order = 0)
        {
            Add(new CameraEffect(id, label, min, max, step, standard, null, apply, order));
        }
        /// <param name="options">Localization keys, or the texts themselves.</param>
        /// <param name="standard">The place of the default in the list.</param>
        public static void AddChoice(string id, string label, IReadOnlyList<string> options, int standard, Action<BasisHandHeldCamera, int> apply, int order = 0)
        {
            if (options == null || options.Count == 0)
            {
                throw new ArgumentException("Needs something to choose from.", nameof(options));
            }
            if (apply == null)
            {
                throw new ArgumentNullException(nameof(apply));
            }
            Add(new CameraEffect(id, label, 0f, options.Count - 1, 1f, standard, options, (camera, value) => apply(camera, (int)value), order));
        }
        public static void AddSwitch(string id, string label, bool standard, Action<BasisHandHeldCamera, bool> apply, int order = 0)
        {
            if (apply == null)
            {
                throw new ArgumentNullException(nameof(apply));
            }
            AddChoice(id, label, new[] { "ui.option.off", "ui.option.on" }, standard ? 1 : 0, (camera, value) => apply(camera, value != 0), order);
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
        private static void Add(CameraEffect effect)
        {
            registry.Add(effect);
            CameraDrawers.RebuildEffects();
        }

        public static CameraEffect Find(string id)
        {
            for (int Index = 0; Index < registry.All.Count; Index++)
            {
                if (registry.All[Index].Id == id)
                {
                    return registry.All[Index];
                }
            }
            return null;
        }
    }

    /// <summary>One added effect's value in the camera's settings file. Kept while its package is not installed.</summary>
    [Serializable]
    public class CameraEffectValue
    {
        public string id;
        public float value;
    }
}

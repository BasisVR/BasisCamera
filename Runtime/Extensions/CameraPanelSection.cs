using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>The camera settings panel's own tabs, for <see cref="CameraPanelSection.Tab"/>.</summary>
    public static class CameraPanelTabs
    {
        public const string Preset = "camera.modePreset";
        public const string Photo = "camera.tab.photo";
        public const string Image = "camera.tab.image";
        public const string Streaming = "camera.tab.streaming";
        public const string Recording = "camera.tab.recording";
        public const string Handling = "camera.tab.handling";
        public const string Movement = "camera.modifiers";
        public const string MovementEffects = "camera.tab.effects";
    }

    /// <summary>
    /// A section another package adds to the camera settings panel. Register with
    /// <see cref="CameraPanelSections.Add"/>. The panel is built each time it opens, so make the controls in
    /// <see cref="Build"/> and let go of them in <see cref="OnClosed"/>.
    /// </summary>
    public abstract class CameraPanelSection
    {
        public abstract string Name { get; }
        public virtual int Order => 0;
        /// <summary>The section's heading. A localization key, or the text itself.</summary>
        public abstract string Title { get; }
        /// <summary>One of <see cref="CameraPanelTabs"/>, or anything else for a tab of that name. Left alone it gets a tab named after its title.</summary>
        public virtual string Tab => Title;

        /// <summary>The camera the panel is showing. Changes when the player picks another one, and can be null.</summary>
        public BasisHandHeldCamera Camera { get; internal set; }

        /// <summary>Adds the controls, such as Basis.BasisUI.PanelSlider and PanelToggle, under <paramref name="content"/>.</summary>
        public abstract void Build(RectTransform content);
        /// <summary>Show the values <see cref="Camera"/> has now. Called when the panel opens and when the camera changes.</summary>
        public virtual void Refresh() { }
        /// <summary>Every frame while the panel is open.</summary>
        public virtual void Tick() { }
        public virtual void OnClosed() { }
    }

    /// <summary>The settings sections packages have added. A panel already open shows changes the next time it is opened.</summary>
    [NoAutoStaticsCleanup]
    public static class CameraPanelSections
    {
        private static readonly CameraRegistry<CameraPanelSection> registry = new CameraRegistry<CameraPanelSection>(item => item.Name, item => item.Order);

        internal static IReadOnlyList<CameraPanelSection> All => registry.All;

        public static void Add(CameraPanelSection section) => registry.Add(section);
        public static bool Remove(string name) => registry.Remove(name);
    }
}

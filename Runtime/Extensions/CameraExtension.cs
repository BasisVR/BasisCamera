using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// Behaviour another package adds to the handheld camera. Every camera gets an instance of its own, so
    /// state can live in ordinary fields. Register with <see cref="CameraExtensions.Add"/>. One that throws
    /// is taken off that camera and logged, and the camera carries on.
    /// </summary>
    public abstract class CameraExtension
    {
        internal CameraExtensionDefinition Definition;

        public BasisHandHeldCamera Camera { get; internal set; }
        /// <summary>The controls on the back of the camera. Null on a prefab without them.</summary>
        public HandheldCameraScreen Screen => Camera != null ? Camera.OnCameraScreen : null;
        public string Id => Definition.Id;

        /// <summary>The camera is ready and its screen is up.</summary>
        protected internal virtual void OnAttached() { }
        /// <summary>The camera is closing, or the extension was removed. Destroy anything added to the camera or its screen.</summary>
        protected internal virtual void OnDetached() { }
        /// <summary>Every frame, just before the camera draws its screen.</summary>
        protected internal virtual void Tick(float deltaTime) { }
        /// <summary>A photo, GIF or video has been written to disk.</summary>
        protected internal virtual void OnShotSaved(BasisHandHeldCamera.LastShotKind kind, string path) { }

        /// <summary>Text to keep with the camera's own settings, usually from JsonUtility. Null keeps nothing.</summary>
        protected internal virtual string SaveSettings() => null;
        /// <summary>What <see cref="SaveSettings"/> last returned. Null means go back to the defaults.</summary>
        protected internal virtual void LoadSettings(string saved) { }
    }

    /// <summary>The behaviour packages have added. Cameras already open pick up changes on their next frame.</summary>
    [NoAutoStaticsCleanup]
    public static class CameraExtensions
    {
        private static readonly CameraRegistry<CameraExtensionDefinition> registry = new CameraRegistry<CameraExtensionDefinition>(item => item.Id, item => item.Order);

        internal static int Version => registry.Version;
        internal static IReadOnlyList<CameraExtensionDefinition> All => registry.All;

        /// <param name="id">Unique, such as the package name. Saved settings are filed under it, so keep it the same between versions.</param>
        /// <param name="create">Makes the instance for one camera.</param>
        /// <param name="order">Lower ones are attached and ticked first.</param>
        public static void Add(string id, Func<CameraExtension> create, int order = 0) => registry.Add(new CameraExtensionDefinition(id, create, order));
        public static bool Remove(string id) => registry.Remove(id);
    }

    internal sealed class CameraExtensionDefinition
    {
        public readonly string Id;
        public readonly Func<CameraExtension> Create;
        public readonly int Order;

        public CameraExtensionDefinition(string id, Func<CameraExtension> create, int order)
        {
            Id = id;
            Create = create ?? throw new ArgumentNullException(nameof(create));
            Order = order;
        }
    }

    /// <summary>One extension's text in the camera's settings file. Kept while its package is not installed.</summary>
    [Serializable]
    public class CameraExtensionSettings
    {
        public string id;
        public string saved;
    }
}

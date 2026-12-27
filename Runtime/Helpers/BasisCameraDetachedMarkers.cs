using UnityEngine;
public enum BasisCameraDetachedMarker
{
    Off = 0,
    Puck = 1,
    Gizmo = 2,
}
public static class BasisCameraDetachedMarkers
{
    public const string PuckPrefabAddress = "Packages/com.basis.sdk/Prefabs/UI/Camera Prefab/BasisCameraRemotePip.prefab";
    public const float MinScale = 0.25f, MaxScale = 4f;
    public const float HideNearDistance = 0.12f, ShowNearDistance = 0.2f, HideOnBodyMargin = 0.01f, ShowOnBodyMargin = 0.05f;
    // The puck sits on the lens, so it marks where the camera really is, for the owner and for every remote copy (the user's
    // decision: parked 0.25 m ahead, the camera showed behind its own puck).
    private const float LensOffset = 0f, FallbackGrabSize = 0.2f, MinGrabSize = 0.08f;
    public static float ParkDistance(float markerScale) => LensOffset * Mathf.Max(1f, markerScale);
    /// <summary>Whether something this far from the view is in its way: it goes at the near distance and only comes back past the further one.</summary>
    public static bool InTheWay(float distance, bool hidden, float avatarScale) => distance < (hidden ? ShowNearDistance : HideNearDistance) * avatarScale;
    public static float DistanceToBox(Vector3 view, Matrix4x4 localToWorld, Bounds local) => Vector3.Distance(view, localToWorld.MultiplyPoint3x4(local.ClosestPoint(localToWorld.inverse.MultiplyPoint3x4(view))));
    public static float DistanceToRenderers(Vector3 view, Renderer[] renderers)
    {
        float nearest = float.MaxValue;
        if (renderers == null) return nearest;
        for (int Index = 0; Index < renderers.Length; Index++)
        {
            Renderer renderer = renderers[Index];
            if (renderer == null || !renderer.gameObject.activeInHierarchy) continue;
            nearest = Mathf.Min(nearest, DistanceToBox(view, renderer.localToWorldMatrix, renderer.localBounds));
        }
        return nearest;
    }
    /// <summary>
    /// Whether a marker is on top of a box: touching it, or in line with it from the view. Once hidden it has to clear the box by the
    /// wider margin before it comes back.
    /// </summary>
    public static bool OnTopOf(Vector3 view, Vector3 marker, float markerRadius, Matrix4x4 localToWorld, Bounds local, bool hidden, float avatarScale)
    {
        Vector3 size = localToWorld.lossyScale;
        if (size.x == 0f || size.y == 0f || size.z == 0f) return false;
        Matrix4x4 toLocal = localToWorld.inverse;
        Vector3 from = toLocal.MultiplyPoint3x4(view), at = toLocal.MultiplyPoint3x4(marker);
        float margin = (hidden ? ShowOnBodyMargin : HideOnBodyMargin) * avatarScale;
        if (!CrossesBox(from, at, local.center, local.extents + Grown(margin + markerRadius, size), out float entry)) return false;
        return entry >= 1f || CrossesBox(from, at, local.center, local.extents + Grown(hidden ? margin : 0f, size), out _) || Inside(at - local.center, local.extents + Grown(margin + markerRadius, size));
    }
    private static Vector3 Grown(float by, Vector3 size) => new Vector3(by / Mathf.Abs(size.x), by / Mathf.Abs(size.y), by / Mathf.Abs(size.z));
    private static bool Inside(Vector3 point, Vector3 extents) => Mathf.Abs(point.x) <= extents.x && Mathf.Abs(point.y) <= extents.y && Mathf.Abs(point.z) <= extents.z;
    /// <summary>Where the line from one point through another enters a box, in lengths of the step between them.</summary>
    private static bool CrossesBox(Vector3 from, Vector3 through, Vector3 center, Vector3 extents, out float entry)
    {
        entry = 0f;
        float exit = float.MaxValue;
        for (int axis = 0; axis < 3; axis++)
        {
            float start = from[axis] - center[axis], step = through[axis] - from[axis];
            if (Mathf.Abs(step) < 1e-9f)
            {
                if (Mathf.Abs(start) > extents[axis]) return false;
                continue;
            }
            float a = (-extents[axis] - start) / step, b = (extents[axis] - start) / step;
            entry = Mathf.Max(entry, Mathf.Min(a, b));
            exit = Mathf.Min(exit, Mathf.Max(a, b));
        }
        return entry <= exit;
    }
    /// <summary>The middle and reach of a marker's drawn parts, also while they are switched off.</summary>
    public static bool TryGetReach(Renderer[] renderers, out Vector3 center, out float radius)
    {
        center = Vector3.zero;
        radius = 0f;
        if (renderers == null) return false;
        Bounds bounds = default;
        bool any = false;
        for (int Index = 0; Index < renderers.Length; Index++)
        {
            Renderer renderer = renderers[Index];
            if (renderer == null || !renderer.gameObject.activeInHierarchy) continue;
            if (any) bounds.Encapsulate(renderer.bounds);
            else bounds = renderer.bounds;
            any = true;
        }
        center = bounds.center;
        radius = Mathf.Max(bounds.extents.x, Mathf.Max(bounds.extents.y, bounds.extents.z));
        return any;
    }
    public static void SetRenderersEnabled(Renderer[] renderers, bool enabled)
    {
        if (renderers == null) return;
        for (int Index = 0; Index < renderers.Length; Index++)
        {
            if (renderers[Index] != null) renderers[Index].enabled = enabled;
        }
    }
    public static float GripSize(float knobSize) => Mathf.Max(MinGrabSize, knobSize * 1.2f);
    /// <summary>A box collider's world bounds from its own centre and size, still right while the collider is off (Collider.bounds is empty then).</summary>
    public static Bounds WorldBounds(BoxCollider box)
    {
        Transform t = box.transform;
        Vector3 half = box.size * 0.5f;
        Bounds bounds = new Bounds(t.TransformPoint(box.center), Vector3.zero);
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 local = box.center + new Vector3((corner & 1) == 0 ? -half.x : half.x, (corner & 2) == 0 ? -half.y : half.y, (corner & 4) == 0 ? -half.z : half.z);
            bounds.Encapsulate(t.TransformPoint(local));
        }
        return bounds;
    }
    public static Vector3 GrabBoxSize(Vector3 measuredSize, float prefabScaleX, float markerScale)
    {
        float floor = MinGrabSize / Mathf.Max(1e-4f, Mathf.Abs(prefabScaleX) * markerScale);
        return measuredSize == Vector3.zero ? Vector3.one * Mathf.Max(FallbackGrabSize, floor) : Vector3.Max(measuredSize * 1.2f, Vector3.one * floor);
    }
    public static bool TryGetLocalRendererBounds(GameObject root, out Vector3 center, out Vector3 size)
    {
        center = Vector3.zero;
        size = Vector3.zero;
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return false;

        Bounds world = renderers[0].bounds;
        for (int Index = 1; Index < renderers.Length; Index++) world.Encapsulate(renderers[Index].bounds);

        center = root.transform.InverseTransformPoint(world.center);
        Vector3 scale = root.transform.lossyScale;
        size = new Vector3(world.size.x / Mathf.Max(1e-4f, Mathf.Abs(scale.x)), world.size.y / Mathf.Max(1e-4f, Mathf.Abs(scale.y)), world.size.z / Mathf.Max(1e-4f, Mathf.Abs(scale.z)));
        return true;
    }
}

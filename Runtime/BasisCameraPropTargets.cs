using System;
using System.Collections.Generic;
using Basis;
using Basis.BasisUI;
using UnityEngine;

/// <summary>The spawned props a camera can ride or film, as the panel lists them and as the camera reads them.</summary>
public static class BasisCameraPropTargets
{
    public readonly struct Entry
    {
        public readonly string Id;
        public readonly string Label;

        public Entry(string id, string label)
        {
            Id = id;
            Label = label;
        }
    }

    /// <summary>Every spawned prop, oldest first. Two of the same prop are numbered so they can be told apart.</summary>
    public static void Collect(List<Entry> into)
    {
        into.Clear();
        List<BasisRuntimeSpawnRegistry.SpawnInstance> spawns = new List<BasisRuntimeSpawnRegistry.SpawnInstance>();
        foreach (BasisRuntimeSpawnRegistry.SpawnInstance instance in BasisRuntimeSpawnRegistry.GetAll())
        {
            if (TryGetProp(instance, out _))
            {
                spawns.Add(instance);
            }
        }
        spawns.Sort((left, right) =>
        {
            int order = left.SpawnedUtc.CompareTo(right.SpawnedUtc);
            return order != 0 ? order : string.CompareOrdinal(left.LoadedNetID, right.LoadedNetID);
        });

        Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int index = 0; index < spawns.Count; index++)
        {
            string label = Label(spawns[index]);
            seen.TryGetValue(label, out int count);
            seen[label] = ++count;
            into.Add(new Entry(spawns[index].LoadedNetID, count > 1 ? $"{label} ({count})" : label));
        }
    }

    public static int IndexOf(List<Entry> entries, string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return -1;
        }
        for (int index = 0; index < entries.Count; index++)
        {
            if (entries[index].Id == id)
            {
                return index;
            }
        }
        return -1;
    }

    /// <summary>The part of a prop that moves: its rigidbody where it has one, as a grab or a push moves that and may leave the root behind.</summary>
    public static bool TryResolve(string id, out Transform body, out string label)
    {
        body = null;
        label = string.Empty;
        if (!BasisRuntimeSpawnRegistry.TryGetByLoadedNetId(id, out BasisRuntimeSpawnRegistry.SpawnInstance instance) || !TryGetProp(instance, out GameObject prop))
        {
            return false;
        }
        body = MovingPart(prop);
        label = Label(instance);
        return true;
    }

    public static Transform MovingPart(GameObject prop)
    {
        Rigidbody rigidbody = prop.GetComponentInChildren<Rigidbody>();
        return rigidbody != null ? rigidbody.transform : prop.transform;
    }

    /// <summary>The box around what a prop draws, in its own space. Effects are left out: a trail is not part of its size.</summary>
    public static Bounds Measure(Transform body)
    {
        Matrix4x4 toBody = body.worldToLocalMatrix;
        Bounds measured = default;
        bool any = false;
        foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>())
        {
            if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer))
            {
                continue;
            }
            Matrix4x4 matrix = toBody * renderer.localToWorldMatrix;
            Bounds local = renderer.localBounds;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 sign = new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                Vector3 point = matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, sign));
                if (any)
                {
                    measured.Encapsulate(point);
                }
                else
                {
                    measured = new Bounds(point, Vector3.zero);
                    any = true;
                }
            }
        }
        return measured;
    }

    private static bool TryGetProp(BasisRuntimeSpawnRegistry.SpawnInstance instance, out GameObject prop)
    {
        prop = null;
        return instance != null
            && instance.SpawnMode == BasisRuntimeSpawnRegistry.SpawnMode.GameObject
            && !string.IsNullOrEmpty(instance.LoadedNetID)
            && BasisRuntimeSpawnRegistry.SpawnedGameobjects.TryGetValue(instance.LoadedNetID, out prop)
            && prop != null
            && prop.GetComponentInChildren<BasisHandHeldCameraInteractable>(true) == null;
    }

    private static string Label(BasisRuntimeSpawnRegistry.SpawnInstance instance)
    {
        string name = instance.bundleConnector?.BasisBundleDescription?.AssetBundleName;
        if (string.IsNullOrWhiteSpace(name))
        {
            name = EmbeddedItems.GetDisplayNameForUrl(instance.Url);
        }
        return string.IsNullOrWhiteSpace(name) ? instance.LoadedNetID : name;
    }
}

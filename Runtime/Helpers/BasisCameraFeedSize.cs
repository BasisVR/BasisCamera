using UnityEngine;
/// <summary>What besides the preview and Direct To Screen reads the feed and wants it no smaller than its own picture.</summary>
public enum BasisCameraFeedUser
{
    Video = 0,
    Gif = 1,
    Stream = 2,
    Photogrammetry = 3,
}
/// <summary>
/// One feed serves everything, so it is as large as the largest need. A user's picture is the middle of the feed at its own shape:
/// both of the feed's sides have to be at least its own. The feed keeps its shape and its long side stops at the cap.
/// </summary>
public sealed class BasisCameraFeedNeeds
{
    public const int MaxDimension = 4096;
    private readonly Vector2Int[] needs = new Vector2Int[4];
    public bool Any { get; private set; }

    /// <summary>Zero takes the need back. Returns whether anything changed.</summary>
    public bool Set(BasisCameraFeedUser user, int width, int height)
    {
        Vector2Int need = width > 0 && height > 0 ? new Vector2Int(width, height) : Vector2Int.zero;
        if (needs[(int)user] == need) return false;
        needs[(int)user] = need;
        Any = false;
        for (int Index = 0; Index < needs.Length; Index++) Any |= needs[Index].x > 0;
        return true;
    }

    /// <summary><paramref name="size"/> made large enough for every need, in its own shape.</summary>
    public Vector2Int Raise(Vector2Int size)
    {
        if (!Any || size.x <= 0 || size.y <= 0) return size;
        float scale = 1f;
        for (int Index = 0; Index < needs.Length; Index++) scale = Mathf.Max(scale, Mathf.Max((float)needs[Index].x / size.x, (float)needs[Index].y / size.y));
        return scale > 1f ? Clamp(size.x * scale, size.y * scale) : size;
    }

    public bool CoveredBy(Vector2Int size) => Raise(size) == size;

    /// <summary>Whole, even sides (the video encoders want them) within the cap, the shape kept.</summary>
    public static Vector2Int Clamp(float width, float height)
    {
        float over = Mathf.Max(width, height) / MaxDimension;
        if (over > 1f)
        {
            width /= over;
            height /= over;
        }
        return new Vector2Int(Mathf.Max(16, Mathf.RoundToInt(width) & ~1), Mathf.Max(16, Mathf.RoundToInt(height) & ~1));
    }
}

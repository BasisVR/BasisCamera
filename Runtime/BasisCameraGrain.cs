using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Draws the film grain with the camera's own noise, only while the camera renders: the pipeline's textures move a mid grey
/// by a few percent at full strength and are read one texel to a pixel, so they vanish in a 4K photo. This noise is as big as
/// the picture is high, so the viewfinder and every photo size look alike. The settings keep the type they were given.
/// </summary>
[NoAutoStaticsCleanup]
public sealed class BasisCameraGrain
{
    private struct Tile
    {
        public RenderTexture Texture;
        public int Step, Size;
    }

    private const float ReferenceHeight = 1080f, SmallestGrain = 0.6f;

    // Fine, medium, large and coarse: how wide a grain is in a 1080 lines picture, and in the noise it is drawn from.
    private static readonly float[] Widths = { 1f, 1.7f, 2.6f, 3.8f }, NoiseWidths = { 1.1f, 1.3f, 2.4f, 3.2f };
    private static readonly byte[][] Noise = new byte[Widths.Length][];

    // What the pipeline's own ten textures spread, for files saved while they were drawn.
    private static readonly float[] FormerSpread = { 0.0247f, 0.0295f, 0.0312f, 0.0385f, 0.0488f, 0.0383f, 0.0304f, 0.0240f, 0.0235f, 0.0235f };

    // The viewfinder's and the photo's, so that taking a photo does not make both again.
    private readonly Tile[] tiles = new Tile[2];
    private int older;
    private FilmGrain open;
    private FilmGrainLookup openType;
    private bool openOverride;

    /// <summary>The size step of a saved grain type, the same as the menu shows.</summary>
    public static int Step(int type)
    {
        return type < (int)FilmGrainLookup.Medium1 ? 0 : type < (int)FilmGrainLookup.Medium5 ? 1 : type < (int)FilmGrainLookup.Large02 ? 2 : 3;
    }

    /// <summary>The strength that looks like <paramref name="strength"/> did with the pipeline's texture.</summary>
    public static float FromFormer(float strength, int type)
    {
        return Mathf.Clamp01(strength * FormerSpread[Mathf.Clamp(type, 0, FormerSpread.Length - 1)] / BasisCameraGrainNoise.Spread);
    }

    public static int TileSize(int step, int pictureHeight)
    {
        float width = Mathf.Max(SmallestGrain, Widths[step] * pictureHeight / ReferenceHeight);
        return Mathf.Max(16, Mathf.RoundToInt(BasisCameraGrainNoise.Size * width / NoiseWidths[step]));
    }

    public void Begin(FilmGrain grain, int pictureHeight)
    {
        if (open != null || grain == null || !grain.active || grain.intensity.value <= 0f || pictureHeight <= 0)
        {
            return;
        }
        int step = Step((int)grain.type.value);
        RenderTexture texture = Get(step, TileSize(step, pictureHeight));
        if (texture == null)
        {
            return;
        }
        open = grain;
        openType = grain.type.value;
        openOverride = grain.texture.overrideState;
        grain.type.value = FilmGrainLookup.Custom;
        grain.texture.overrideState = true;
        grain.texture.value = texture;
    }

    public void End()
    {
        if (open != null)
        {
            open.type.value = openType;
            open.texture.overrideState = openOverride;
            open.texture.value = null;
        }
        open = null;
    }

    public void Release()
    {
        End();
        for (int Index = 0; Index < tiles.Length; Index++)
        {
            Drop(ref tiles[Index]);
        }
    }

    private RenderTexture Get(int step, int size)
    {
        for (int Index = 0; Index < tiles.Length; Index++)
        {
            Tile tile = tiles[Index];
            if (tile.Texture != null && tile.Texture.IsCreated() && tile.Step == step && tile.Size == size)
            {
                older = 1 - Index;
                return tile.Texture;
            }
        }

        Drop(ref tiles[older]);
        RenderTexture texture = Draw(step, size);
        tiles[older] = new Tile { Texture = texture, Step = step, Size = size };
        older = 1 - older;
        return texture;
    }

    private static void Drop(ref Tile tile)
    {
        if (tile.Texture != null)
        {
            tile.Texture.Release();
            CoreUtils.Destroy(tile.Texture);
        }
        tile = default;
    }

    private static RenderTexture Draw(int step, int size)
    {
        byte[] noise = Noise[step] ??= BasisCameraGrainNoise.Make(NoiseWidths[step], 0x9E3779B9u + (uint)step);
        Texture2D source = new Texture2D(BasisCameraGrainNoise.Size, BasisCameraGrainNoise.Size, TextureFormat.Alpha8, false, true)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave,
        };
        source.LoadRawTextureData(noise);
        source.Apply(false, true);

        // The pipeline reads the grain from alpha.
        RenderTexture texture = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
        {
            name = "Basis Camera Grain",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear,
            useMipMap = false,
            hideFlags = HideFlags.HideAndDontSave,
        };
        RenderTexture active = RenderTexture.active;
        if (texture.Create())
        {
            Graphics.Blit(source, texture);
        }
        RenderTexture.active = active;
        CoreUtils.Destroy(source);
        return texture;
    }
}

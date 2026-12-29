using Unity.Scripting.LifecycleManagement;
using UnityEngine;

/// <summary>When a picture is saved the way up it was taken. Numbered as saved.</summary>
public enum BasisCameraUprightPictures
{
    /// <summary>However the camera was turned, by hand or with the Rotate button.</summary>
    Tall = 0,
    /// <summary>Only for the Rotate button.</summary>
    OnlyWithRotate = 1,
    Wide = 2
}

/// <summary>How an upright picture lands in a stream, which keeps its size. Numbered as saved.</summary>
public enum BasisCameraStreamFit
{
    Fit = 0,
    Fill = 1
}

/// <summary>
/// Turns a picture for the file or stream it goes to. The camera itself keeps drawing it the way its screen shows it.
/// Turns are quarter turns of the lens to the right, as seen by whoever looks along it.
/// </summary>
[NoAutoStaticsCleanup]
public static class BasisCameraUpright
{
    public static readonly string[] PictureKeys = { "camera.uprightPictures.tall", "camera.uprightPictures.onlyWithRotate", "camera.uprightPictures.wide" };
    public static readonly string[] StreamFitKeys = { "camera.streamFit.fit", "camera.streamFit.fill" };

    private static readonly int UprightUId = Shader.PropertyToID("_UprightU"), UprightVId = Shader.PropertyToID("_UprightV");
    private static Material material;
    private static bool shaderMissing;

    public static BasisCameraUprightPictures SanitizePictures(int value) => value >= 0 && value < PictureKeys.Length ? (BasisCameraUprightPictures)value : BasisCameraUprightPictures.Tall;
    public static BasisCameraStreamFit SanitizeStreamFit(int value) => value >= 0 && value < StreamFitKeys.Length ? (BasisCameraStreamFit)value : BasisCameraStreamFit.Fit;
    public static bool IsOnItsSide(int turns) => (turns & 1) != 0;

    /// <summary>The turns a lens held like this has.</summary>
    public static int TurnsOf(BasisCameraOrientation orientation) => orientation switch
    {
        BasisCameraOrientation.PortraitCCW => 1,
        BasisCameraOrientation.LandscapeFlipped => 2,
        BasisCameraOrientation.PortraitCW => 3,
        _ => 0
    };

    /// <summary>
    /// Where each place of the target is found in the source, as the two rows of a transform of its coordinates. Whole with bars, or cropped to fill;
    /// <paramref name="flipRows"/> for a target that is read from the top.
    /// </summary>
    public static void Map(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, int turns, bool bars, bool flipRows, out Vector4 across, out Vector4 up)
    {
        bool side = IsOnItsSide(turns);
        float picture = side ? (float)sourceHeight / sourceWidth : (float)sourceWidth / sourceHeight, target = (float)targetWidth / targetHeight;
        float scaleX = 1f, scaleY = 1f;
        if (bars == (picture > target))
        {
            scaleY = picture / target;
        }
        else
        {
            scaleX = target / picture;
        }
        float offsetX = 0.5f - 0.5f * scaleX, offsetY = 0.5f - 0.5f * scaleY;
        if (flipRows)
        {
            offsetY += scaleY;
            scaleY = -scaleY;
        }
        Vector4 x = new Vector4(scaleX, 0f, offsetX, 0f), y = new Vector4(0f, scaleY, offsetY, 0f);
        Vector4 one = new Vector4(0f, 0f, 1f, 0f);
        switch (turns & 3)
        {
            case 1:
                across = one - y;
                up = x;
                break;
            case 2:
                across = one - x;
                up = one - y;
                break;
            case 3:
                across = y;
                up = one - x;
                break;
            default:
                across = x;
                up = y;
                break;
        }
    }

    /// <summary>A direction in the picture, as the two rows that turn it with the picture.</summary>
    public static Vector4 DirectionTurn(int turns) => (turns & 3) switch
    {
        1 => new Vector4(0f, 1f, -1f, 0f),
        2 => new Vector4(-1f, 0f, 0f, -1f),
        3 => new Vector4(0f, -1f, 1f, 0f),
        _ => new Vector4(1f, 0f, 0f, 1f)
    };

    public static void SetMap(Material target, Vector4 across, Vector4 up)
    {
        target.SetVector(UprightUId, across);
        target.SetVector(UprightVId, up);
    }

    public static void Blit(Texture source, RenderTexture target, int turns, bool bars, bool flipRows = false)
    {
        if ((turns & 3) == 0 && !bars || BasisCameraRenderTargets.LoadOverlayMaterial(ref material, ref shaderMissing, "BasisCameraUpright", "The upright picture shader could not be loaded, so pictures stay as the camera was held.") == null)
        {
            BasisCameraRenderTargets.GetBlitCrop(source, target, out Vector2 scale, out Vector2 offset);
            Graphics.Blit(source, target, flipRows ? new Vector2(scale.x, -scale.y) : scale, flipRows ? new Vector2(offset.x, offset.y + scale.y) : offset);
            return;
        }
        Map(source.width, source.height, target.width, target.height, turns, bars, flipRows, out Vector4 across, out Vector4 up);
        SetMap(material, across, up);
        Graphics.Blit(source, target, material);
    }

    /// <summary>The picture turned, in a texture of its own that whoever asked releases.</summary>
    public static RenderTexture TurnedCopy(RenderTexture source, int turns)
    {
        RenderTexture copy = null;
        EnsureTurned(ref copy, source, turns);
        Blit(source, copy, turns, false);
        return copy;
    }

    public static void EnsureTurned(ref RenderTexture copy, RenderTexture source, int turns)
    {
        bool side = IsOnItsSide(turns);
        int width = side ? source.height : source.width, height = side ? source.width : source.height;
        if (copy != null && copy.width == width && copy.height == height && copy.graphicsFormat == source.graphicsFormat) return;
        BasisCameraRenderTargets.Release(ref copy);
        RenderTextureDescriptor descriptor = source.descriptor;
        descriptor.width = width;
        descriptor.height = height;
        descriptor.msaaSamples = 1;
        descriptor.depthBufferBits = 0;
        descriptor.useMipMap = false;
        descriptor.autoGenerateMips = false;
        copy = new RenderTexture(descriptor) { name = "BasisUprightPicture" };
        copy.Create();
        Basis.Scripts.Common.BasisProtectedTextures.Protect(copy);
    }
}

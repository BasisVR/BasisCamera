using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Depth of field and bloom that cover the same share of the picture at every size. The pipeline's own reach a fixed number of
/// pixels, so they shrink as the picture grows. Bloom of a 1080 lines picture without blur is left to the pipeline; for anything else
/// the two are switched off while the camera renders and <see cref="BasisCameraBlurPass"/> draws them at the size a 1080 lines picture has.
/// It also keeps a person sharp from front to back, which the pipeline cannot, so it draws every blur: the picture is made the same way with and without one.
/// Lines are the short side of the camera's texture: a picture taken upright is only turned afterwards and keeps its blur.
/// </summary>
[NoAutoStaticsCleanup]
public sealed class BasisCameraBlur
{
    public const int ReferenceLines = 1080;
    private const string ShaderResource = "BasisCameraBlur", MissingShader = "The shader for depth of field and bloom could not be loaded, so they get smaller in larger pictures.";

    private BasisCameraBlurPass pass;
    private Material material, bokeh, gaussian;
    private readonly Material[] bloomLevels = new Material[BasisCameraBlurPass.MostLevels];
    private bool shaderMissing;
    private DepthOfField openDepth;
    private Bloom openBloom;

    /// <summary>The size the blur is made at: what the picture would have with 1080 lines.</summary>
    public static Vector2Int WorkSize(int width, int height, int lines)
    {
        float share = (float)ReferenceLines / Mathf.Max(1, lines);
        return new Vector2Int(Mathf.Max(2, Mathf.RoundToInt(width * share)), Mathf.Max(2, Mathf.RoundToInt(height * share)));
    }

    /// <summary>Whether the pass has to be added to this render.</summary>
    /// <param name="sharp">How far everything is sharp in front of and behind the focus distance, in metres.</param>
    public bool Begin(DepthOfField depth, Bloom bloom, int lines, Vector2 sharp, out ScriptableRenderPass wanted)
    {
        wanted = null;
        if (openDepth != null || openBloom != null || lines <= 0)
        {
            return false;
        }
        bool blurs = depth != null && depth.active && depth.IsActive();
        bool glows = bloom != null && bloom.active && bloom.IsActive() && bloom.filter.value == BloomFilterMode.Gaussian;
        if (!blurs && (!glows || lines == ReferenceLines) || !Load(blurs ? depth.mode.value : DepthOfFieldMode.Off, glows))
        {
            return false;
        }

        pass ??= new BasisCameraBlurPass();
        pass.Setup(lines, material, blurs ? depth : null, blurs && depth.mode.value == DepthOfFieldMode.Gaussian ? gaussian : bokeh, glows ? bloom : null, bloomLevels, sharp);
        if (blurs)
        {
            openDepth = depth;
            depth.active = false;
        }
        if (glows)
        {
            openBloom = bloom;
            bloom.active = false;
        }
        wanted = pass;
        return true;
    }

    public void End()
    {
        if (openDepth != null)
        {
            openDepth.active = true;
        }
        if (openBloom != null)
        {
            openBloom.active = true;
        }
        openDepth = null;
        openBloom = null;
    }

    public void Release()
    {
        End();
        Drop(ref material);
        Drop(ref bokeh);
        Drop(ref gaussian);
        for (int Index = 0; Index < bloomLevels.Length; Index++)
        {
            Drop(ref bloomLevels[Index]);
        }
    }

    private static void Drop(ref Material material)
    {
        CoreUtils.Destroy(material);
        material = null;
    }

    private bool Load(DepthOfFieldMode mode, bool glows)
    {
        if (BasisCameraRenderTargets.LoadOverlayMaterial(ref material, ref shaderMissing, ShaderResource, MissingShader) == null)
        {
            return false;
        }
        bool ready = mode == DepthOfFieldMode.Off || (mode == DepthOfFieldMode.Gaussian ? gaussian : bokeh) != null;
        if (ready && (!glows || bloomLevels[0] != null))
        {
            return true;
        }

        PostProcessData.ShaderResources shaders = PipelineShaders();
        if (shaders == null)
        {
            return false;
        }
        if (mode == DepthOfFieldMode.Gaussian && !Make(ref gaussian, shaders.gaussianDepthOfFieldPS) || mode == DepthOfFieldMode.Bokeh && !Make(ref bokeh, shaders.bokehDepthOfFieldPS))
        {
            return false;
        }
        for (int Index = 0; glows && Index < bloomLevels.Length; Index++)
        {
            if (!Make(ref bloomLevels[Index], shaders.bloomPS))
            {
                return false;
            }
        }
        return true;
    }

    private static bool Make(ref Material material, Shader shader)
    {
        if (material == null && shader != null)
        {
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        return material != null;
    }

    private static PostProcessData.ShaderResources PipelineShaders()
    {
        UniversalRenderPipelineAsset asset = UniversalRenderPipeline.asset;
        if (asset == null)
        {
            return null;
        }
        foreach (ScriptableRendererData data in asset.rendererDataList)
        {
            if (data is UniversalRendererData universal && universal.postProcessData != null && universal.postProcessData.shaders != null)
            {
                return universal.postProcessData.shaders;
            }
        }
        return null;
    }
}

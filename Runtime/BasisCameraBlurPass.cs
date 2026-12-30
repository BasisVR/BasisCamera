using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Runs the pipeline's soft depth of field and bloom shaders on a copy of the picture with 1080 lines, the way the pipeline runs them on a
/// picture of that size, and lays the result over the full one. What is sharp stays at full size. The samples lie as close as they do
/// with 1080 lines, so a wider blur shows no dots or rings and costs the same at every size. Bokeh is a real lens's instead: the circle
/// a 24 mm high film gets from the same focal length, aperture and distance, up to <see cref="WidestCircle"/>.
/// </summary>
[NoAutoStaticsCleanup]
public sealed class BasisCameraBlurPass : ScriptableRenderPass
{
    public const int MostLevels = 8;
    /// <summary>The widest radius of a point in a picture with 1080 lines, that a wide open lens nears but never passes, so it stays affordable.</summary>
    public const float WidestCircle = 32f;
    // The radius of a circle one millimetre across on 24 mm high film, in a picture with 1080 lines.
    private const float FilmPixels = BasisCameraBlur.ReferenceLines / 24f * 0.5f;
    // A quarter of the pixels, and the side of what is asked for its widest circle at once: more than that circle. TILE in the shader.
    private const int DownSample = 2, Tile = 36;
    private const int ResizePass = 0, AmountPass = 1, ComposePass = 2, ComposeSmallPass = 3, WidestPass = 4, HalvePass = 5, LensPass = 6, FillPass = 7;
    private const int PrefilterPass = 1, BlurPass = 2, SecondBlurPass = 3, PipelineComposePass = 4;
    private const int BloomPrefilterPass = 0, BloomAcrossPass = 1, BloomUpPass = 2, BloomUpsamplePass = 3;
    private const string AlphaKeyword = "_ENABLE_ALPHA_OUTPUT", BloomKeyword = "_BLOOM_HQ", SamplingKeyword = "_HIGH_QUALITY_SAMPLING";

    private static readonly int SizeId = Shader.PropertyToID("_BasisBlurSize"), LensId = Shader.PropertyToID("_BasisBlurLens"), SharpId = Shader.PropertyToID("_BasisBlurSharp"), UseId = Shader.PropertyToID("_BasisBlurUse"), TintId = Shader.PropertyToID("_BasisBlurBloomTint"), SmallId = Shader.PropertyToID("_BasisBlurSmall"), BladesId = Shader.PropertyToID("_BasisBlurBlades");
    private static readonly int SoftId = Shader.PropertyToID("_BasisBlurDepthOfField"), GlowId = Shader.PropertyToID("_BasisBlurBloom"), DepthId = Shader.PropertyToID("_CameraDepthTexture"), AmountId = Shader.PropertyToID("_BasisBlurAmount"), WidestId = Shader.PropertyToID("_BasisBlurWidest"), HalfId = Shader.PropertyToID("_BasisBlurHalf");
    private static readonly int CocParamsId = Shader.PropertyToID("_CoCParams");
    private static readonly int SourceSizeId = Shader.PropertyToID("_SourceSize"), DownSampleId = Shader.PropertyToID("_DownSampleScaleFactor");
    private static readonly int FullCocId = Shader.PropertyToID("_FullCoCTexture"), HalfCocId = Shader.PropertyToID("_HalfCoCTexture"), ColorTextureId = Shader.PropertyToID("_ColorTexture");
    private static readonly int BloomParamsId = Shader.PropertyToID("_Params"), BloomParams2Id = Shader.PropertyToID("_Params2"), LowLevelId = Shader.PropertyToID("_SourceTexLowMip");
    private static readonly ProfilingSampler Sampler = new ProfilingSampler("Basis Camera Blur");
    private static readonly string[] DownNames = { "Basis Bloom Down 0", "Basis Bloom Down 1", "Basis Bloom Down 2", "Basis Bloom Down 3", "Basis Bloom Down 4", "Basis Bloom Down 5", "Basis Bloom Down 6", "Basis Bloom Down 7" };
    private static readonly string[] UpNames = { "Basis Bloom Up 0", "Basis Bloom Up 1", "Basis Bloom Up 2", "Basis Bloom Up 3", "Basis Bloom Up 4", "Basis Bloom Up 5", "Basis Bloom Up 6", "Basis Bloom Up 7" };

    private int lines;
    private Material material, gaussianMaterial;
    private Material[] bloomLevels;
    private DepthOfFieldMode mode;
    private bool sampleMore, glows, bloomSmooth;
    private float focus, focalLength, film, aperture, gaussianStart, gaussianEnd, gaussianRadius;
    private Vector3 blades;
    private Vector2 sharp;
    private float scatter, clamp, threshold;
    private int bloomShift, mostLevels;
    private Vector4 bloomTint;

    public BasisCameraBlurPass()
    {
        // Last before the pipeline's own post processing, which runs its depth of field first as well.
        renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing + 40;
        profilingSampler = Sampler;
        requiresIntermediateTexture = true;
    }

    /// <summary>Takes the values as they are now: the two effects are switched off right after.</summary>
    public void Setup(int lines, Material material, DepthOfField depth, Material gaussianMaterial, Bloom bloom, Material[] bloomLevels, Vector2 sharp, float focalLength, float film)
    {
        this.lines = lines;
        this.material = material;
        this.gaussianMaterial = gaussianMaterial;
        this.bloomLevels = bloomLevels;
        this.sharp = sharp;
        mode = depth != null ? depth.mode.value : DepthOfFieldMode.Off;
        if (depth != null)
        {
            focus = depth.focusDistance.value;
            this.focalLength = focalLength;
            this.film = film;
            aperture = depth.aperture.value;
            blades = new Vector3(depth.bladeCount.value, depth.bladeCurvature.value, depth.bladeRotation.value);
            gaussianStart = depth.gaussianStart.value;
            gaussianEnd = Mathf.Max(gaussianStart, depth.gaussianEnd.value);
            gaussianRadius = depth.gaussianMaxRadius.value;
            sampleMore = depth.highQualitySampling.value;
        }
        glows = bloom != null;
        if (bloom != null)
        {
            scatter = Mathf.Lerp(0.05f, 0.95f, bloom.scatter.value);
            clamp = bloom.clamp.value;
            threshold = Mathf.GammaToLinearSpace(bloom.threshold.value);
            bloomSmooth = bloom.highQualityFiltering.value;
            bloomShift = bloom.downscale.value == BloomDownscaleMode.Quarter ? 2 : 1;
            mostLevels = Mathf.Min(MostLevels, bloom.maxIterations.value);
            Color tint = bloom.tint.value.linear;
            float luminance = ColorUtils.Luminance(tint);
            tint = luminance > 0f ? tint * (1f / luminance) : Color.white;
            bloomTint = new Vector4(bloom.intensity.value, tint.r, tint.g, tint.b);
        }
        ConfigureInput(mode != DepthOfFieldMode.Off ? ScriptableRenderPassInput.Depth : ScriptableRenderPassInput.None);
    }

    private sealed class BlurData
    {
        public Material Material, GaussianMaterial;
        public Material[] BloomLevels;
        public DepthOfFieldMode Mode;
        public bool Alpha, SampleMore, BloomSmooth, ComposeSmall;
        public Vector4 Size, Lens, Sharp, Small, Blades, CocParams, SmallSize, BloomParams, BloomTint;
        public TextureHandle Picture, Depth, SmallPicture, Amount, HalfAmount, Widest, Filled, Ping, Pong, SmallSoft, Result;
        public int Levels;
        public readonly TextureHandle[] Down = new TextureHandle[MostLevels], Up = new TextureHandle[MostLevels];
        public readonly RenderTargetIdentifier[] Targets = new RenderTargetIdentifier[2];
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
        UniversalResourceData resources = frameData.Get<UniversalResourceData>();
        if (material == null || !cameraData.postProcessEnabled || resources.isActiveTargetBackBuffer)
        {
            return;
        }
        TextureHandle picture = resources.cameraColor, depth = resources.cameraDepthTexture;
        bool blurs = mode != DepthOfFieldMode.Off && (mode == DepthOfFieldMode.Bokeh || gaussianMaterial != null) && depth.IsValid();
        if (!picture.IsValid() || (!blurs && !glows))
        {
            return;
        }

        TextureDesc source = renderGraph.GetTextureDesc(picture);
        Vector2Int small = BasisCameraBlur.WorkSize(source.width, source.height, Mathf.Max(1, Mathf.RoundToInt(lines * cameraData.renderScale)));
        // What a 1080 lines picture would be rendered at with this render scale.
        small = new Vector2Int(Mathf.Max(2, Mathf.RoundToInt(small.x * cameraData.renderScale)), Mathf.Max(2, Mathf.RoundToInt(small.y * cameraData.renderScale)));
        int halfWidth = small.x / DownSample, halfHeight = small.y / DownSample;

        using (IUnsafeRenderGraphBuilder builder = renderGraph.AddUnsafePass("Basis Camera Blur", out BlurData data, Sampler))
        {
            data.Material = material;
            data.GaussianMaterial = gaussianMaterial;
            data.BloomLevels = bloomLevels;
            data.Mode = blurs ? mode : DepthOfFieldMode.Off;
            data.Alpha = cameraData.isAlphaOutputEnabled;
            data.SampleMore = sampleMore;
            data.BloomSmooth = bloomSmooth;
            data.ComposeSmall = blurs && glows;
            // Four samples a quarter of a small pixel off the middle cover all of it, up to four times the size.
            data.Size = new Vector4(source.width, source.height, source.width > small.x ? 0.25f / small.x : 0f, source.height > small.y ? 0.25f / small.y : 0f);
            data.SmallSize = new Vector4(small.x, small.y, 1f / small.x, 1f / small.y);
            data.BloomTint = glows ? bloomTint : Vector4.zero;

            data.Picture = picture;
            builder.UseTexture(picture, AccessFlags.Read);
            data.SmallPicture = Texture(renderGraph, builder, small.x, small.y, source.format, "Basis Blur Picture");
            if (blurs)
            {
                data.Depth = depth;
                builder.UseTexture(depth, AccessFlags.Read);
                bool gaussian = mode == DepthOfFieldMode.Gaussian;
                GraphicsFormat amountFormat = gaussian ? GaussianAmountFormat() : CircleFormat();
                GraphicsFormat softFormat = gaussian ? source.format : GraphicsFormat.R16G16B16A16_SFloat;
                data.Amount = Texture(renderGraph, builder, small.x, small.y, amountFormat, "Basis Blur Amount");
                data.Ping = Texture(renderGraph, builder, halfWidth, halfHeight, softFormat, "Basis Blur Ping");
                if (gaussian)
                {
                    data.Pong = Texture(renderGraph, builder, halfWidth, halfHeight, softFormat, "Basis Blur Pong");
                    data.HalfAmount = Texture(renderGraph, builder, halfWidth, halfHeight, amountFormat, "Basis Blur Half Amount");
                    // This blur only lies behind, and starts past whoever is kept sharp.
                    data.CocParams = new Vector4(gaussianStart + sharp.y, gaussianEnd + sharp.y, Mathf.Min(gaussianRadius * (halfWidth / 1080f), 2f), 0f);
                    data.Lens = data.CocParams;
                }
                else
                {
                    data.Pong = Texture(renderGraph, builder, halfWidth, halfHeight, softFormat, "Basis Blur Pong");
                    float scale = Mathf.Min(small.x, small.y) / (float)BasisCameraBlur.ReferenceLines;
                    data.Widest = Texture(renderGraph, builder, (small.x + Tile - 1) / Tile, (small.y + Tile - 1) / Tile, softFormat, "Basis Blur Widest");
                    data.Filled = Texture(renderGraph, builder, halfWidth, halfHeight, softFormat, "Basis Blur Filled");
                    data.Small = new Vector4(small.x, small.y, halfWidth, halfHeight);
                    data.Blades = new Vector4(blades.x, 1f - blades.y, blades.z * Mathf.Deg2Rad, Mathf.Cos(Mathf.PI / blades.x));
                    data.Lens = new Vector4(CircleFarAway(focus, focalLength, aperture, film) * scale, Mathf.Min(WidestCircle * scale, Tile - 1), 0f, 0f);
                    data.Sharp = SharpFromTo(focus, sharp);
                }
                if (data.ComposeSmall)
                {
                    data.SmallSoft = Texture(renderGraph, builder, small.x, small.y, source.format, "Basis Blur Small");
                }
            }

            data.Levels = 0;
            if (glows)
            {
                int width = Mathf.Max(1, small.x >> bloomShift), height = Mathf.Max(1, small.y >> bloomShift);
                data.Levels = Mathf.Clamp(Mathf.FloorToInt(Mathf.Log(Mathf.Max(width, height), 2f) - 1f), 1, mostLevels);
                data.BloomParams = new Vector4(scatter, clamp, threshold, threshold * 0.5f);
                for (int Index = 0; Index < data.Levels; Index++)
                {
                    data.Down[Index] = Texture(renderGraph, builder, width, height, source.format, DownNames[Index]);
                    data.Up[Index] = Texture(renderGraph, builder, width, height, source.format, UpNames[Index]);
                    width = Mathf.Max(1, width >> 1);
                    height = Mathf.Max(1, height >> 1);
                }
            }

            data.Result = Texture(renderGraph, builder, source.width, source.height, source.format, "Basis Blur Result");
            builder.SetRenderFunc(static (BlurData blur, UnsafeGraphContext context) => Draw(blur, CommandBufferHelpers.GetNativeCommandBuffer(context.cmd)));
            resources.cameraColor = data.Result;
        }
    }

    private static TextureHandle Texture(RenderGraph renderGraph, IUnsafeRenderGraphBuilder builder, int width, int height, GraphicsFormat format, string name)
    {
        TextureHandle texture = renderGraph.CreateTexture(new TextureDesc(width, height)
        {
            format = format,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            msaaSamples = MSAASamples.None,
            name = name
        });
        builder.UseTexture(texture, AccessFlags.ReadWrite);
        return texture;
    }

    /// <summary>The radius a point far behind the focus spreads over in a picture with 1080 lines, before <see cref="WidestCircle"/> holds it back.</summary>
    /// <param name="film">How large it is, against film 24 mm high.</param>
    public static float CircleFarAway(float focus, float focalLength, float aperture, float film = 1f)
    {
        float metres = focalLength / 1000f;
        return focalLength / aperture * metres / Mathf.Max(focus - metres, 0.0001f) * FilmPixels * film;
    }

    /// <summary>How far round the focus distance everything is sharp at the least, in metres: half a body's depth, less for something close by. Otherwise a wide open lens softens the outline of whoever it is focused on.</summary>
    public static float LeastSharp(float focus)
    {
        return Mathf.Min(Mathf.Max(focus, 0.1f) * 0.1f, 0.15f);
    }

    private static Vector2 SharpFromTo(float focus, Vector2 sharp)
    {
        float least = LeastSharp(focus);
        return new Vector2(Mathf.Max(0.01f, focus - Mathf.Max(sharp.x, least)), focus + Mathf.Max(sharp.y, least));
    }

    /// <summary>What a point spreads over at a distance, as a radius in a picture with 1080 lines, below 0 in front of the focus. The shader has the same in Blurred.</summary>
    public static float Circle(float depth, float focus, float focalLength, float aperture, Vector2 sharp)
    {
        Vector2 zone = SharpFromTo(focus, sharp);
        float radius = (1f - Mathf.Clamp(depth, zone.x, zone.y) / depth) * CircleFarAway(focus, focalLength, aperture);
        float wide = Mathf.Min(Mathf.Abs(radius) / WidestCircle, 200f);
        return Mathf.Sign(radius) * WidestCircle * wide / Mathf.Sqrt(Mathf.Sqrt(1f + wide * wide * wide * wide));
    }

    private static GraphicsFormat CircleFormat()
    {
        return SystemInfo.IsFormatSupported(GraphicsFormat.R16_SFloat, GraphicsFormatUsage.Render) ? GraphicsFormat.R16_SFloat : GraphicsFormat.R16G16B16A16_SFloat;
    }

    private static GraphicsFormat GaussianAmountFormat()
    {
        if (SystemInfo.IsFormatSupported(GraphicsFormat.R16_UNorm, GraphicsFormatUsage.Blend))
        {
            return GraphicsFormat.R16_UNorm;
        }
        return SystemInfo.IsFormatSupported(GraphicsFormat.R16_SFloat, GraphicsFormatUsage.Blend) ? GraphicsFormat.R16_SFloat : GraphicsFormat.R8_UNorm;
    }

    // Values that change between two draws of the same material would be read at the last one, so each is set once.
    private static void Draw(BlurData data, CommandBuffer cmd)
    {
        Material own = data.Material;
        own.SetVector(SizeId, data.Size);
        own.SetVector(LensId, data.Lens);
        own.SetVector(SharpId, data.Sharp);
        own.SetVector(SmallId, data.Small);
        own.SetVector(BladesId, data.Blades);
        own.SetVector(UseId, new Vector4((float)data.Mode, data.Alpha ? 1f : 0f, 0f, 0f));
        own.SetVector(TintId, data.BloomTint);
        Blitter.BlitCameraTexture(cmd, data.Picture, data.SmallPicture, own, ResizePass);

        if (data.Mode != DepthOfFieldMode.Off)
        {
            own.SetTexture(DepthId, data.Depth);
            Blitter.BlitCameraTexture(cmd, data.SmallPicture, data.Amount, own, AmountPass);
            own.SetTexture(SoftId, data.Mode == DepthOfFieldMode.Gaussian ? data.Ping : data.Filled);
            if (data.Mode == DepthOfFieldMode.Gaussian)
            {
                DrawGaussian(data, cmd);
            }
            else
            {
                own.SetTexture(AmountId, data.Amount);
                own.SetTexture(WidestId, data.Widest);
                Blitter.BlitCameraTexture(cmd, data.Amount, data.Widest, own, WidestPass);
                Blitter.BlitCameraTexture(cmd, data.SmallPicture, data.Pong, own, HalvePass);
                own.SetTexture(HalfId, data.Pong);
                Blitter.BlitCameraTexture(cmd, data.SmallPicture, data.Ping, own, LensPass);
                Blitter.BlitCameraTexture(cmd, data.Ping, data.Filled, own, FillPass);
                if (data.ComposeSmall)
                {
                    Blitter.BlitCameraTexture(cmd, data.SmallPicture, data.SmallSoft, own, ComposeSmallPass);
                }
            }
        }
        if (data.Levels > 0)
        {
            DrawBloom(data, cmd, data.ComposeSmall ? data.SmallSoft : data.SmallPicture);
            own.SetTexture(GlowId, data.Levels == 1 ? data.Down[0] : data.Up[0]);
        }
        Blitter.BlitCameraTexture(cmd, data.Picture, data.Result, own, ComposePass);
    }

    private static void DrawGaussian(BlurData data, CommandBuffer cmd)
    {
        Material lens = data.GaussianMaterial;
        lens.SetVector(CocParamsId, data.CocParams);
        lens.SetVector(SourceSizeId, data.SmallSize);
        lens.SetVector(DownSampleId, new Vector4(1f / DownSample, 1f / DownSample, DownSample, DownSample));
        lens.SetTexture(FullCocId, data.Amount);
        CoreUtils.SetKeyword(lens, AlphaKeyword, data.Alpha);
        CoreUtils.SetKeyword(lens, SamplingKeyword, data.SampleMore);
        lens.SetTexture(HalfCocId, data.HalfAmount);
        lens.SetTexture(ColorTextureId, data.Ping);
        data.Targets[0] = data.HalfAmount;
        data.Targets[1] = data.Ping;
        CoreUtils.SetRenderTarget(cmd, data.Targets, data.HalfAmount);
        Blitter.BlitTexture(cmd, data.SmallPicture, new Vector4(1f, 1f, 0f, 0f), lens, PrefilterPass);
        Blitter.BlitCameraTexture(cmd, data.Ping, data.Pong, lens, BlurPass);
        Blitter.BlitCameraTexture(cmd, data.Pong, data.Ping, lens, SecondBlurPass);
        if (data.ComposeSmall)
        {
            Blitter.BlitCameraTexture(cmd, data.SmallPicture, data.SmallSoft, lens, PipelineComposePass);
        }
    }

    private static void DrawBloom(BlurData data, CommandBuffer cmd, TextureHandle source)
    {
        for (int Index = 0; Index < data.Levels; Index++)
        {
            Material level = data.BloomLevels[Index];
            level.SetVector(BloomParamsId, data.BloomParams);
            level.SetVector(BloomParams2Id, Vector4.zero);
            CoreUtils.SetKeyword(level, BloomKeyword, data.BloomSmooth);
            CoreUtils.SetKeyword(level, AlphaKeyword, data.Alpha);
        }

        Material first = data.BloomLevels[0];
        Blitter.BlitCameraTexture(cmd, source, data.Down[0], first, BloomPrefilterPass);
        for (int Index = 1; Index < data.Levels; Index++)
        {
            Blitter.BlitCameraTexture(cmd, data.Down[Index - 1], data.Up[Index], first, BloomAcrossPass);
            Blitter.BlitCameraTexture(cmd, data.Up[Index], data.Down[Index], first, BloomUpPass);
        }
        for (int Index = data.Levels - 2; Index >= 0; Index--)
        {
            Material level = data.BloomLevels[Index];
            level.SetTexture(LowLevelId, Index == data.Levels - 2 ? data.Down[Index + 1] : data.Up[Index + 1]);
            Blitter.BlitCameraTexture(cmd, data.Down[Index], data.Up[Index], level, BloomUpsamplePass);
        }
    }
}

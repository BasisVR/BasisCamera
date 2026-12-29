using System;
using System.Collections.Generic;
using Basis.Scripts.BasisSdk.Players;
using UnityEngine;
using UnityEngine.Rendering;

public enum BasisCameraMeshPickStart
{
    /// <summary>Nobody stands anywhere near the ray.</summary>
    Nobody,
    /// <summary>The answer comes in a few frames.</summary>
    Asked,
    /// <summary>This device cannot do it.</summary>
    Unavailable,
}

/// <summary>
/// Which avatar a ray meets first, and where, by the triangles that are drawn. The meshes along the ray are drawn into one pixel
/// that looks along it, and the pixel is read back. So it is the pose and the shape keys that are on the screen, and meshes that
/// only the graphics card holds work like any other. Nothing exists before the first press.
/// </summary>
public sealed class BasisCameraMeshPick : IDisposable
{
    private const string ShaderResource = "BasisCameraMeshPick", MissingShader = "The shader that finds the pressed avatar could not be loaded, so presses go by the bones.";
    private const int FramesToWait = 4;
    private const float Width = 0.5f, InvisibleAlpha = 0.02f;
    private static readonly int MatrixId = Shader.PropertyToID("_BasisPickMatrix"), OriginId = Shader.PropertyToID("_BasisPickOrigin"), DirectionId = Shader.PropertyToID("_BasisPickDirection"), WhoId = Shader.PropertyToID("_BasisPickWho");
    private static readonly int MapId = Shader.PropertyToID("_BasisPickMap"), MapShapeId = Shader.PropertyToID("_BasisPickMapShape"), ClipId = Shader.PropertyToID("_BasisPickClip");
    /// <summary>What the shaders of avatars call the texture, the colour and the limit their holes come from: the pipeline's, the older and toon ones, and those of loaded model files.</summary>
    private static readonly int[] Maps = { Shader.PropertyToID("_BaseMap"), Shader.PropertyToID("_MainTex"), Shader.PropertyToID("baseColorTexture") };
    private static readonly int[] Colors = { Shader.PropertyToID("_BaseColor"), Shader.PropertyToID("_Color"), Shader.PropertyToID("baseColorFactor") };
    private static readonly int[] Cutoffs = { Shader.PropertyToID("_Cutoff"), Shader.PropertyToID("alphaCutoff") };

    private readonly List<IBasisPlayer> people = new List<IBasisPlayer>();
    private readonly List<Renderer> renderers = new List<Renderer>();
    private readonly List<Material> materials = new List<Material>();
    private readonly Action<AsyncGPUReadbackRequest> read;
    private readonly Action<bool, BasisCameraSubjectHit> answer;
    private RenderTexture pixel;
    private CommandBuffer commands;
    private Material material;
    private readonly BasisCameraLateAnswers answers = new BasisCameraLateAnswers();
    private bool shaderMissing, waiting;
    private Ray ray;
    private float range;
    private int layers, askedFrame;

    /// <param name="answer">Whether there is an answer at all, and whom the ray met: nobody while the player is null.</param>
    public BasisCameraMeshPick(Action<bool, BasisCameraSubjectHit> answer)
    {
        this.answer = answer;
        read = OnRead;
    }

    /// <summary>Drops the question before, if it has no answer yet.</summary>
    public BasisCameraMeshPickStart Ask(Ray ray, float range, float padding, int layers)
    {
        Drop();
        this.ray = new Ray(ray.origin, ray.direction.normalized);
        this.range = range;
        this.layers = layers;
        if (range <= BasisCameraSubjectPicker.MinimumEntryDistance)
        {
            return BasisCameraMeshPickStart.Nobody;
        }
        BasisCameraSubjectPicker.CollectAlongRay(this.ray, range, padding, people);
        if (people.Count == 0)
        {
            return BasisCameraMeshPickStart.Nobody;
        }
        if (!SystemInfo.supportsAsyncGPUReadback || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat) || BasisCameraRenderTargets.LoadOverlayMaterial(ref material, ref shaderMissing, ShaderResource, MissingShader) == null)
        {
            people.Clear();
            return BasisCameraMeshPickStart.Unavailable;
        }
        askedFrame = Time.frameCount;
        waiting = true;
        return BasisCameraMeshPickStart.Asked;
    }

    public void Drop()
    {
        waiting = false;
        answers.Drop();
        people.Clear();
    }

    /// <summary>For a camera that does not render now: the poses of the last picture have to do.</summary>
    public void Tick()
    {
        if (waiting && Time.frameCount - askedFrame > FramesToWait)
        {
            Draw();
        }
    }

    /// <summary>Right after the camera has rendered, while the avatars are posed as they are in its picture.</summary>
    public void Draw()
    {
        if (!waiting)
        {
            return;
        }
        waiting = false;
        if (pixel == null)
        {
            pixel = new RenderTexture(1, 1, 32, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear) { name = "Basis Pressed Avatar", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
        }
        pixel.Create();
        commands ??= new CommandBuffer { name = "Basis Pressed Avatar" };
        commands.Clear();
        commands.SetRenderTarget(pixel);
        commands.ClearRenderTarget(true, true, Color.clear);
        Vector3 up = Mathf.Abs(ray.direction.y) > 0.9f ? Vector3.right : Vector3.up;
        Matrix4x4 view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(ray.origin, Quaternion.LookRotation(ray.direction, up), Vector3.one).inverse;
        commands.SetGlobalMatrix(MatrixId, GL.GetGPUProjectionMatrix(Matrix4x4.Perspective(Width, 1f, BasisCameraSubjectPicker.MinimumEntryDistance, range), true) * view);
        commands.SetGlobalVector(OriginId, ray.origin);
        commands.SetGlobalVector(DirectionId, ray.direction);
        bool any = false;
        for (int Index = 0; Index < people.Count; Index++)
        {
            Basis.Scripts.BasisSdk.BasisAvatar avatar = people[Index].IsDestroyed ? null : people[Index].BasisAvatar;
            if (avatar == null)
            {
                continue;
            }
            commands.SetGlobalFloat(WhoId, Index + 1f);
            avatar.GetComponentsInChildren(false, renderers);
            for (int Part = 0; Part < renderers.Count; Part++)
            {
                any |= Add(renderers[Part]);
            }
        }
        renderers.Clear();
        materials.Clear();
        if (!any)
        {
            Finish(true, default);
            return;
        }
        Graphics.ExecuteCommandBuffer(commands);
        answers.Ask();
        AsyncGPUReadback.Request(pixel, 0, TextureFormat.RGBAFloat, read);
    }

    private bool Add(Renderer renderer)
    {
        if (!renderer.enabled || renderer.forceRenderingOff || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly || (layers & 1 << renderer.gameObject.layer) == 0)
        {
            return false;
        }
        Mesh mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
        if (mesh == null)
        {
            return false;
        }
        renderer.GetSharedMaterials(materials);
        int parts = mesh.subMeshCount;
        bool any = false;
        // A material past the last part draws that part again.
        for (int Index = 0; Index < materials.Count && parts > 0; Index++)
        {
            if (materials[Index] == null || !Shows(materials[Index]))
            {
                continue;
            }
            commands.DrawRenderer(renderer, material, Mathf.Min(Index, parts - 1), 0);
            any = true;
        }
        return any;
    }

    /// <summary>Sets up the test for the holes of a cut out or see-through material. False when all of it is invisible.</summary>
    private bool Shows(Material worn)
    {
        float least = 0f, alpha = 1f;
        Texture map = null;
        Vector4 shape = new Vector4(1f, 1f, 0f, 0f);
        if (worn.renderQueue >= (int)RenderQueue.AlphaTest)
        {
            least = InvisibleAlpha;
            for (int Index = 0; Index < Cutoffs.Length && worn.renderQueue <= (int)RenderQueue.GeometryLast; Index++)
            {
                if (worn.HasFloat(Cutoffs[Index]))
                {
                    least = Mathf.Clamp(worn.GetFloat(Cutoffs[Index]), InvisibleAlpha, 0.99f);
                    break;
                }
            }
            for (int Index = 0; Index < Colors.Length; Index++)
            {
                if (worn.HasColor(Colors[Index]))
                {
                    alpha = worn.GetColor(Colors[Index]).a;
                    break;
                }
            }
            if (alpha < InvisibleAlpha)
            {
                return false;
            }
            for (int Index = 0; Index < Maps.Length && map == null; Index++)
            {
                int slot = Maps[Index];
                map = worn.HasTexture(slot) ? worn.GetTexture(slot) : null;
                if (map != null && map.dimension != TextureDimension.Tex2D)
                {
                    map = null;
                }
                if (map != null)
                {
                    Vector2 scale = worn.GetTextureScale(slot), offset = worn.GetTextureOffset(slot);
                    shape = new Vector4(scale.x, scale.y, offset.x, offset.y);
                }
            }
        }
        commands.SetGlobalTexture(MapId, map != null ? map : Texture2D.whiteTexture);
        commands.SetGlobalVector(MapShapeId, shape);
        commands.SetGlobalVector(ClipId, new Vector4(alpha, least, 0f, 0f));
        return true;
    }

    private void OnRead(AsyncGPUReadbackRequest request)
    {
        if (!answers.Answer())
        {
            return;
        }
        if (request.hasError)
        {
            Finish(false, default);
            return;
        }
        Vector4 found = request.GetData<Vector4>()[0];
        int who = Mathf.RoundToInt(found.x) - 1;
        if (who < 0 || who >= people.Count)
        {
            Finish(true, default);
            return;
        }
        Finish(true, new BasisCameraSubjectHit { Player = people[who], Entry = found.y, FocusDepth = found.y, Point = ray.GetPoint(found.y), FromSkeleton = false });
    }
    private void Finish(bool answered, BasisCameraSubjectHit hit)
    {
        people.Clear();
        answer(answered, hit);
    }

    public void Dispose()
    {
        Drop();
        commands?.Release();
        commands = null;
        if (pixel != null)
        {
            pixel.Release();
            CoreUtils.Destroy(pixel);
        }
        CoreUtils.Destroy(material);
    }
}

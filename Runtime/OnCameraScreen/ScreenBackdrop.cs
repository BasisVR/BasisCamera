using Basis.BasisUI;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    /// <summary>Keeps a small blurred copy of one camera's picture, and the material that shows it behind that camera's panels.</summary>
    public sealed class ScreenBackdrop
    {
        private const int HalfwayWidth = 480, HalfwayHeight = 270, Width = 160, Height = 90, HoldTicks = 2, ShrinkPass = 0, BlurPass = 1;

        private static readonly int BackdropId = Shader.PropertyToID("_Backdrop"), PhotoId = Shader.PropertyToID("_Photo"), CropId = Shader.PropertyToID("_BackdropST"), ReadyId = Shader.PropertyToID("_BackdropReady"), StepId = Shader.PropertyToID("_BlurStep");

        private static readonly int AccentAmountId = Shader.PropertyToID("_BlendFactor"), GradientId = Shader.PropertyToID("_GradientStrength"), GradientCycleId = Shader.PropertyToID("_GradientCycle"), SpeedId = Shader.PropertyToID("_TimeScale"), SheenId = Shader.PropertyToID("_SheenStrength");

        private readonly Material _shape, _blur;
        private int _hold;
        private bool _skip;
        private RenderTexture _halfway, _small, _spare, _photo;

        public ScreenBackdrop(Material shape, Material blur)
        {
            _shape = new Material(shape) { hideFlags = HideFlags.HideAndDontSave };
            _blur = new Material(blur) { hideFlags = HideFlags.HideAndDontSave };
        }
        /// <summary>Gives the panels the gradient the player has set for the menu background.</summary>
        public void ApplyMenuGradient()
        {
            _shape.SetFloat(AccentAmountId, BasisSettingsDefaults.MenuBGAccentAmount.RawValue);
            _shape.SetFloat(GradientId, BasisSettingsDefaults.MenuBGBrandGradient.RawValue);
            _shape.SetFloat(GradientCycleId, BasisSettingsDefaults.MenuBGGradientCycle.RawValue);
            _shape.SetFloat(SpeedId, BasisSettingsDefaults.MenuBGAnimationSpeed.RawValue);
            _shape.SetFloat(SheenId, BasisSettingsDefaults.MenuBGSheen.RawValue);
        }
        /// <summary>Gives every shape under <paramref name="root"/> this camera's own material.</summary>
        public void Assign(Component root)
        {
            ScreenShape[] shapes = root.GetComponentsInChildren<ScreenShape>(true);
            for (int Index = 0; Index < shapes.Length; Index++)
            {
                shapes[Index].material = _shape;
            }
        }
        /// <summary>Blurs the picture as it is now. <paramref name="viewfinder"/> is the material that shows it, crop and mirroring included.</summary>
        public void Render(Material viewfinder, bool capturing)
        {
            // The feed is resized for a capture and comes back empty, so the last good picture is held across it.
            if (capturing)
            {
                _hold = HoldTicks;
                return;
            }
            if (_hold > 0)
            {
                _hold--;
                return;
            }
            // Behind this much blur half the rate looks the same.
            _skip = !_skip;
            if (!_skip && _small != null)
            {
                return;
            }
            Texture picture = viewfinder != null ? viewfinder.mainTexture : null;
            if (picture == null)
            {
                _shape.SetFloat(ReadyId, 0f);
                return;
            }
            if (_small == null)
            {
                _halfway = Create(HalfwayWidth, HalfwayHeight);
                _small = Create(Width, Height);
                _spare = Create(Width, Height);
                _shape.SetTexture(BackdropId, _small);
            }
            RenderTexture active = RenderTexture.active;
            Graphics.Blit(picture, _halfway, _blur, ShrinkPass);
            Graphics.Blit(_halfway, _small, _blur, ShrinkPass);
            _blur.SetVector(StepId, new Vector4(1f, 0f, 0f, 0f));
            Graphics.Blit(_small, _spare, _blur, BlurPass);
            _blur.SetVector(StepId, new Vector4(0f, 1f, 0f, 0f));
            Graphics.Blit(_spare, _small, _blur, BlurPass);
            RenderTexture.active = active;

            Vector2 scale = viewfinder.mainTextureScale, offset = viewfinder.mainTextureOffset;
            _shape.SetVector(CropId, new Vector4(scale.x, scale.y, offset.x, offset.y));
            _shape.SetFloat(ReadyId, 1f);
        }
        /// <summary>Keeps the last picture shown, for the preview of a shot that was just taken. The live one is already being resized for the capture.</summary>
        public void KeepPhoto()
        {
            if (_halfway == null)
            {
                return;
            }
            if (_photo == null)
            {
                _photo = Create(HalfwayWidth, HalfwayHeight);
                _shape.SetTexture(PhotoId, _photo);
            }
            RenderTexture active = RenderTexture.active;
            Graphics.Blit(_halfway, _photo);
            RenderTexture.active = active;
        }
        private static RenderTexture Create(int width, int height)
        {
            RenderTexture texture = BasisCameraRenderTargets.Create(width, height, RenderTextureFormat.Default, 0, 1, true, "Basis Camera Backdrop");
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            return texture;
        }
        public void Release()
        {
            BasisCameraRenderTargets.Release(ref _halfway);
            BasisCameraRenderTargets.Release(ref _small);
            BasisCameraRenderTargets.Release(ref _spare);
            BasisCameraRenderTargets.Release(ref _photo);
            Object.Destroy(_shape);
            Object.Destroy(_blur);
        }
    }
}

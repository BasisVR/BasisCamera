using UnityEngine;
using UnityEngine.UI;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// A rounded box, disc, ring or set of corner brackets drawn by the screen shape shader. The outline is
    /// worked out per pixel, so it stays sharp however close the camera is held, and everything about a
    /// shape travels in its vertices, so the whole screen can share one material.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class ScreenShape : MaskableGraphic
    {
        public const AdditionalCanvasShaderChannels Channels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2;
        private const float EdgeRoom = 3f;

        [Tooltip("Corner radius. Anything past half the shorter side gives a pill or a disc.")]
        [SerializeField] private float _radius = 36f;
        [Tooltip("Line width of an outline. 0 fills the shape.")]
        [SerializeField] private float _ring;
        [Tooltip("How much of an outline is drawn, anticlockwise from the top.")]
        [Range(0f, 1f)][SerializeField] private float _arc = 1f;
        [Tooltip("Length of the corner pieces to keep from an outline. 0 keeps all of it.")]
        [SerializeField] private float _brackets;
        [Tooltip("How far the shadow and glow reach. 0 draws neither.")]
        [SerializeField] private float _soft;
        [Range(0f, 1f)][SerializeField] private float _glow;
        [Tooltip("Light caught by the top edge.")]
        [Range(0f, 1f)][SerializeField] private float _rim;
        [SerializeField] private Fill _fill;

        public enum Fill
        {
            Plain = 0,
            [InspectorName("Glass (the picture behind it, blurred)")] Glass = 1,
            [InspectorName("Photo (the last shot)")] Photo = 2
        }
        public float Radius
        {
            get => _radius;
            set => Set(ref _radius, value);
        }
        public float Arc
        {
            get => _arc;
            set => Set(ref _arc, value);
        }
        public float Glow
        {
            get => _glow;
            set => Set(ref _glow, value);
        }
        /// <summary>For a shape made in code.</summary>
        internal void Style(float radius, float soft, float rim, Fill fill)
        {
            _radius = radius;
            _soft = soft;
            _rim = rim;
            _fill = fill;
            SetVerticesDirty();
        }
        private void Set(ref float field, float value)
        {
            if (field == value)
            {
                return;
            }
            field = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = rectTransform.rect;
            Vector2 half = rect.size * 0.5f, centre = rect.center;
            if (half.x <= 0f || half.y <= 0f)
            {
                return;
            }
            float room = EdgeRoom + _soft * 1.3f;
            UIVertex vertex = UIVertex.simpleVert;
            vertex.color = color;
            vertex.uv1 = new Vector4(Mathf.Min(_radius, half.x, half.y), _ring, _arc, _brackets);
            vertex.uv2 = new Vector4(_soft, _glow, _rim, (float)_fill);
            for (int Index = 0; Index < 4; Index++)
            {
                float x = Index is 0 or 1 ? -half.x - room : half.x + room, y = Index is 0 or 3 ? -half.y - room : half.y + room;
                vertex.position = new Vector3(centre.x + x, centre.y + y, 0f);
                vertex.uv0 = new Vector4(x, y, half.x, half.y);
                vh.AddVert(vertex);
            }
            vh.AddTriangle(0, 1, 2);
            vh.AddTriangle(2, 3, 0);
        }
    }
}

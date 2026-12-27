using System.Collections.Generic;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    [CreateAssetMenu(menuName = "Basis/Handheld Camera Sprite Set")]
    public class CameraSpriteSet : ScriptableObject
    {
        [SerializeField] private Dictionary<string, Sprite> _sprites = new();

        public bool TryGetSprite(string spriteName, out Sprite sprite)
        {
            sprite = null;
            return !string.IsNullOrEmpty(spriteName) && _sprites.TryGetValue(spriteName, out sprite) && sprite != null;
        }
        public void SetSprite(string spriteName, Sprite sprite) => _sprites[spriteName] = sprite;
    }
}

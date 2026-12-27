using System;
using UnityEngine;

namespace Basis.HandheldCameraSystem
{
    [Serializable]
    public struct FocusableButtonState : IEquatable<FocusableButtonState>
    {
        /// <summary>Short text on the button itself, for a value such as 1080p.</summary>
        public string label;
        /// <summary>Localization key for the button's name, shown beside it while it is pointed at.</summary>
        public string labelKey;
        public string spriteName;
        /// <summary>A picture of your own, used instead of <see cref="spriteName"/>.</summary>
        public Sprite sprite;
        /// <summary>The button's name in plain text, used instead of <see cref="labelKey"/>.</summary>
        public string name;
        public bool isFocused;

        /// <summary>The button's name in the player's language.</summary>
        public string DisplayName => !string.IsNullOrEmpty(name) ? name : string.IsNullOrEmpty(labelKey) ? null : Basis.BasisUI.BasisLocalization.Get(labelKey);

        public bool Equals(FocusableButtonState other)
        {
            return isFocused == other.isFocused && label == other.label && labelKey == other.labelKey && spriteName == other.spriteName && name == other.name && ReferenceEquals(sprite, other.sprite);
        }
        public override bool Equals(object obj) => obj is FocusableButtonState other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(label, labelKey, spriteName, name, isFocused);
    }
}

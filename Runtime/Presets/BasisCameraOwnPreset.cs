using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Basis.Cinematics
{
    /// <summary>What is chosen on the camera itself and is no part of its settings text, for the settings file and for a preset.</summary>
    [Serializable]
    public class BasisCameraOwnPresetView
    {
        /// <summary>False in a file or a preset from before there was one: loading it leaves all of this as it is.</summary>
        public bool saved;
        public int quarterTurns;
        public bool namePlates;
        /// <summary>Layers by name. One that is in neither list stays as it is.</summary>
        public List<string> shownLayers = new List<string>(), hiddenLayers = new List<string>();

        /// <summary>False in a view from before the fields below: loading it leaves those as they are.</summary>
        public bool choicesSaved;
        /// <summary>The capture mode by name. One that is not offered leaves the camera in the mode it is in.</summary>
        public string captureMode;
        public bool closeHides;
        /// <summary>The guides drawn into the world, by <see cref="BasisCameraGizmoLayers"/>.</summary>
        public int guides;
        public bool trackLooped, trackVisible, trackColorBySpeed, trackGridSnap;
        public float trackGridSize;
    }

    /// <summary>All the camera's settings under a name of the player's choosing.</summary>
    [Serializable]
    public class BasisCameraOwnPreset
    {
        public const int MaxNameLength = 40;

        public string name;

        /// <summary>
        /// The text the camera's own settings file would hold, kept as text: it is read by the same steps as that file,
        /// however old it is by then.
        /// </summary>
        public string settings;

        public BasisCameraOwnPresetView view;

        /// <summary>Somebody else made it, so it says nothing about this machine.</summary>
        public bool received;

        /// <summary>The file it lives in. Made up, never derived from the name.</summary>
        [NonSerialized] public string file;

        public static bool NamesMatch(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

        /// <summary>One line, trimmed and no longer than a row can show. Null when nothing is left that could be read.</summary>
        public static string CleanName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;

            StringBuilder name = new StringBuilder(MaxNameLength);
            bool readable = false;
            for (int Index = 0; Index < raw.Length; Index++)
            {
                char character = raw[Index];
                if (char.IsWhiteSpace(character) || char.IsControl(character))
                {
                    if (name.Length > 0 && name[name.Length - 1] != ' ' && name.Length < MaxNameLength) name.Append(' ');
                    continue;
                }

                bool pair = char.IsHighSurrogate(character) && Index + 1 < raw.Length && char.IsLowSurrogate(raw[Index + 1]);
                if (!pair && char.IsSurrogate(character)) continue;
                // The joiners shape letters in several scripts. The other invisible ones only reorder or hide text.
                bool joiner = character == '\u200C' || character == '\u200D';
                if (!joiner && !pair && char.GetUnicodeCategory(character) == UnicodeCategory.Format) continue;

                if (name.Length + (pair ? 2 : 1) > MaxNameLength) break;
                name.Append(character);
                if (pair) name.Append(raw[++Index]);
                readable |= !joiner;
            }

            return readable ? name.ToString().TrimEnd() : null;
        }
    }
}

using System;

namespace Basis.Cinematics
{
    /// <summary>
    /// Who of a group the camera looks at while people talk. Told each frame who is heard, it waits before it goes to somebody, stays for a
    /// while, and goes back to the whole group once nobody talks.
    /// </summary>
    public sealed class BasisCameraTalkerChoice
    {
        /// <summary>Nobody in particular. Players have their network id, and you are <see cref="Me"/>.</summary>
        public const int WholeGroup = -2, Me = -1;

        /// <summary>Seconds of talking before the camera goes there. Shorter sounds fade from the count again.</summary>
        public const float StartSeconds = 0.6f;
        /// <summary>A pause up to this long is still talking.</summary>
        public const float PauseSeconds = 1.5f;
        /// <summary>How much longer somebody has to talk alone, while the one in the picture keeps talking too.</summary>
        public const float LongerSeconds = 2f;
        /// <summary>Seconds without a word before the camera goes back to everyone.</summary>
        public const float ReturnSeconds = 4f;
        /// <summary>Seconds somebody can be gone, as while an avatar changes.</summary>
        public const float GoneSeconds = 0.5f;
        // Whoever stopped longer ago than this is not gone to any more.
        private const float StillTalking = 0.4f;
        // A stutter of the game is no speech.
        private const float LongestFrame = 0.1f;
        private const float Fade = 0.5f;

        private struct Voice
        {
            public int Id;
            public float Spoken, Quiet, Lead;
            public bool Heard;
        }

        private Voice[] voices = new Voice[8];
        private int count;
        private float shot = float.PositiveInfinity, quiet, gone;

        /// <summary>Who is looked at now.</summary>
        public int Shown { get; private set; } = WholeGroup;

        public void Reset()
        {
            count = 0;
            shot = float.PositiveInfinity;
            quiet = gone = 0f;
            Shown = WholeGroup;
        }

        /// <summary>This one is heard in this frame.</summary>
        public void Hear(int id)
        {
            for (int Index = 0; Index < count; Index++)
            {
                if (voices[Index].Id == id)
                {
                    voices[Index].Heard = true;
                    return;
                }
            }
            if (count == voices.Length)
            {
                Array.Resize(ref voices, count * 2);
            }
            voices[count++] = new Voice { Id = id, Heard = true };
        }

        /// <summary>Once a frame, after everyone who is heard was told.</summary>
        /// <param name="holdSeconds">How long the camera stays with one before it goes to the next.</param>
        /// <param name="isThere">Whether the one it looks at can still be filmed.</param>
        public int Choose(float deltaTime, float holdSeconds, bool isThere)
        {
            if (!(deltaTime > 0f))
            {
                return Shown;
            }
            shot += deltaTime;
            gone = isThere || Shown == WholeGroup ? 0f : gone + deltaTime;
            bool lost = gone > GoneSeconds;
            float heard = Math.Min(deltaTime, LongestFrame);
            bool shownTalks = false;
            for (int Index = 0; Index < count; Index++)
            {
                shownTalks |= voices[Index].Heard && voices[Index].Id == Shown;
            }
            quiet = shownTalks ? 0f : quiet + deltaTime;

            int best = -1, kept = 0;
            for (int Index = 0; Index < count; Index++)
            {
                Voice voice = voices[Index];
                if (voice.Heard)
                {
                    voice.Quiet = 0f;
                    voice.Spoken += heard;
                    voice.Lead += shownTalks ? 0f : heard;
                }
                else
                {
                    voice.Quiet += deltaTime;
                    if (voice.Spoken < StartSeconds)
                    {
                        voice.Spoken -= deltaTime * Fade;
                    }
                    if (shownTalks)
                    {
                        voice.Lead = Math.Max(0f, voice.Lead - deltaTime);
                    }
                }
                voice.Heard = false;
                if (voice.Quiet > PauseSeconds || voice.Spoken <= 0f)
                {
                    continue;
                }
                if (voice.Id != Shown && voice.Spoken >= StartSeconds && voice.Quiet <= StillTalking && (best < 0 || voice.Spoken > voices[best].Spoken))
                {
                    best = kept;
                }
                voices[kept++] = voice;
            }
            count = kept;

            bool free = Shown == WholeGroup || lost || quiet > PauseSeconds;
            if (!lost && shot < holdSeconds)
            {
                return Shown;
            }
            if (best >= 0 && (free || voices[best].Lead >= LongerSeconds))
            {
                Show(voices[best].Id);
            }
            else if (lost || (Shown != WholeGroup && quiet > ReturnSeconds))
            {
                Show(WholeGroup);
            }
            return Shown;
        }

        private void Show(int id)
        {
            Shown = id;
            shot = quiet = gone = 0f;
            for (int Index = 0; Index < count; Index++)
            {
                voices[Index].Lead = 0f;
            }
        }
    }
}

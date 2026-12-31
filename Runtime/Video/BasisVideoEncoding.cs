using System;
namespace Basis
{
    /// <summary>What the pictures of a video are written as. Numbered as saved.</summary>
    public enum BasisVideoCodec
    {
        /// <summary>The best one the graphics card has.</summary>
        Auto = 0,
        H264 = 1,
        Hevc = 2,
        Av1 = 3
    }

    /// <summary>Numbered as saved.</summary>
    public enum BasisVideoRateControl
    {
        /// <summary>Every picture as good as the last; the size follows what is in it.</summary>
        Quality = 0,
        Variable = 1,
        Constant = 2
    }

    /// <summary>Numbered as saved.</summary>
    public enum BasisVideoQualityLevel
    {
        Maximum = 0,
        Indistinguishable = 1,
        VeryHigh = 2,
        High = 3,
        Balanced = 4,
        SmallerFiles = 5
    }

    /// <summary>How long an encoder may take over a picture. Numbered as saved.</summary>
    public enum BasisVideoPreset
    {
        /// <summary>Whatever the encoder does by itself.</summary>
        Automatic = 0,
        Performance = 1,
        Balanced = 2,
        Quality = 3
    }

    /// <summary>What an encoder is asked for. One that cannot do a part of it does the rest.</summary>
    public struct BasisVideoEncoding
    {
        /// <summary>The scale H.264 and HEVC count on. AV1 encoders count to 63 or to 255.</summary>
        private const int LastQuantizer = 51, LastShortAv1 = 63, LastAv1 = 255;

        /// <summary>What the menu offers. Beyond these a picture has no visible gain, or falls apart.</summary>
        public const int LeastQuantizer = 10, MostQuantizer = 40, UsualQuantizer = 18;
        public const int LeastMegabits = 1, MostMegabits = 200;
        public const float LeastKeySeconds = 0.5f, MostKeySeconds = 20f, UsualKeySeconds = 2f;
        public const int Levels = 6;

        public BasisVideoCodec Codec;
        public BasisVideoRateControl Control;

        /// <summary>For <see cref="BasisVideoRateControl.Quality"/>, on the scale of H.264: lower is better.</summary>
        public int Quantizer;

        /// <summary>Bits a second. An encoder without constant quality goes by them as well.</summary>
        public int BitRate, MaxBitRate;

        /// <summary>0 is the fastest, 100 the most careful, less than 0 leaves it to the encoder.</summary>
        public int Care;
        public float KeySeconds;

        /// <summary>Pictures keep the moment they were drawn at, instead of standing on an even beat.</summary>
        public bool Uneven;

        /// <summary>What a recording is made with when nothing else was chosen.</summary>
        public static BasisVideoEncoding Usual => new BasisVideoEncoding { Codec = BasisVideoCodec.H264, Control = BasisVideoRateControl.Variable, Care = -1, KeySeconds = 1f };

        public static int QuantizerOf(BasisVideoQualityLevel level)
        {
            switch (level)
            {
                case BasisVideoQualityLevel.Maximum: return 14;
                case BasisVideoQualityLevel.Indistinguishable: return 16;
                case BasisVideoQualityLevel.VeryHigh: return 18;
                case BasisVideoQualityLevel.High: return 20;
                case BasisVideoQualityLevel.Balanced: return 23;
                default: return 26;
            }
        }

        /// <summary>The level a number stands for, or null for one of its own.</summary>
        public static BasisVideoQualityLevel? LevelOf(int quantizer)
        {
            for (int Index = 0; Index < Levels; Index++)
            {
                if (QuantizerOf((BasisVideoQualityLevel)Index) == quantizer)
                {
                    return (BasisVideoQualityLevel)Index;
                }
            }
            return null;
        }

        public static int CareOf(BasisVideoPreset preset) => preset == BasisVideoPreset.Performance ? 0 : preset == BasisVideoPreset.Balanced ? 50 : preset == BasisVideoPreset.Quality ? 100 : -1;

        /// <summary>What a codec needs of the bits that H.264 needs for the same picture. A rough figure, for telling how large a file gets.</summary>
        public static float ShareOfH264(BasisVideoCodec codec) => codec == BasisVideoCodec.Av1 ? 0.6f : codec == BasisVideoCodec.Hevc ? 0.75f : 1f;

        /// <summary>The number for an encoder of <paramref name="codec"/> that takes <paramref name="least"/> to <paramref name="most"/>.</summary>
        public static int QuantizerFor(BasisVideoCodec codec, int quantizer, int least, int most)
        {
            int last = codec != BasisVideoCodec.Av1 ? LastQuantizer : most > LastShortAv1 ? LastAv1 : LastShortAv1;
            int scaled = (int)Math.Round(quantizer * (double)last / LastQuantizer);
            return Math.Max(least, Math.Min(most, scaled));
        }

        /// <summary>The quality slider that needs about the same bits, for encoders without constant quality.</summary>
        public static int SliderFor(int quantizer) => Math.Max(30, Math.Min(98, 90 - (quantizer - 18) * 3));

        public int PicturesBetweenKeys(int frameRate) => Math.Max(1, (int)Math.Round((KeySeconds > 0f ? KeySeconds : 2f) * frameRate));
    }
}

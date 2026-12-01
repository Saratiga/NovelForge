using UnityEngine;

namespace NovelForge.UI
{
    public static class TextEffectAnimation
    {
        public static Vector2 Sample(string name, int charIndex, float time, float fontSize)
        {
            // wave: a travelling vertical sine; shake: deterministic high-frequency jitter.
            // Amplitude scales with the font size; constants are fixed for the MVP.
            float amp = fontSize * (name == "wave" ? 0.04f : 0.06f);
            switch (name)
            {
                case "wave":
                    return new Vector2(0f, Mathf.Sin(time * 6f + charIndex * 0.6f) * amp);
                case "shake":
                    return new Vector2(
                        Mathf.Sin(time * 17f + charIndex * 12.9898f) * amp,
                        Mathf.Cos(time * 13f + charIndex * 78.233f) * amp);
                default:
                    return Vector2.zero;
            }
        }
    }
}

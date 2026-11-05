using System;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

namespace NovelForge.Runtime
{
    // Arguments shared by the screen effect commands. A bad one throws; the compiler reports it at its line.
    internal static class ScreenEffectArgs
    {
        public const float DefaultSeconds = 0.5f;
        // Ten minutes is already a mistake; a typo like 1e30 would hold the story for good.
        public const float MaxSeconds = 600f;
        public const float DefaultStrength = 0.02f;
        public const float MaxStrength = 0.2f;

        private static readonly Regex HexColor = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

        public static string[] Tokens(string rawArgs) =>
            (rawArgs ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

        // [colour] [seconds] from `start` on; anything left over is an error.
        public static (Color Color, float Seconds) ColorAndSeconds(string[] tokens, int start, Color defaultColor)
        {
            Color color = defaultColor;
            int next = start;
            if (next < tokens.Length && !IsNumber(tokens[next]))
                color = ParseColor(tokens[next++]);
            return (color, Seconds(tokens, next));
        }

        // [seconds] at `start`; anything after it is an error.
        public static float Seconds(string[] tokens, int start)
        {
            if (start < tokens.Length - 1)
                throw new ArgumentException($"unexpected '{tokens[start + 1]}'.");
            if (start >= tokens.Length)
                return DefaultSeconds;
            float seconds = ParseNumber(tokens[start]);
            if (seconds < 0f)
                throw new ArgumentException("seconds cannot be negative.");
            if (seconds > MaxSeconds)
                throw new ArgumentException($"seconds must be at most {MaxSeconds}.");
            return seconds;
        }

        public static float ParseNumber(string token)
        {
            if (!IsNumber(token))
                throw new ArgumentException($"'{token}' is not a number.");
            return float.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        private static bool IsNumber(string token) =>
            float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
            && !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool StartsLikeANumber(string token) =>
            char.IsDigit(token[0]) || token[0] == '-' || token[0] == '+' || token[0] == '.';

        private static Color ParseColor(string token)
        {
            if (token == "black")
                return Color.black;
            if (token == "white")
                return Color.white;
            if (HexColor.IsMatch(token) && ColorUtility.TryParseHtmlString(token, out Color color))
                return color;
            if (StartsLikeANumber(token))
                throw new ArgumentException($"'{token}' is not a number: write seconds with a dot, like 1.5.");
            throw new ArgumentException($"'{token}' is not a colour: use black, white or #RRGGBB.");
        }
    }
}

using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    // Recognizes the inline text-effect markers "[name]" and "[/name]" in display text. The
    // runtime parser and TextTemplate.Parse share this syntax, so a marker means the same thing
    // whether it was written in a script or in a translation.
    public static class TextEffectSyntax
    {
        // Reads one marker starting at 'index'. 'length' covers the whole marker including its
        // brackets; 'isOpen' is false for "[/name]". A malformed or incomplete marker fails.
        public static bool TryParseMarker(string s, int index, out int length, out string name, out bool isOpen)
        {
            length = 0;
            name = null;
            isOpen = false;

            if (s == null || index < 0 || index >= s.Length || s[index] != '[')
                return false;

            int i = index + 1;
            bool open = true;
            if (i < s.Length && s[i] == '/')
            {
                open = false;
                i++;
            }

            int nameStart = i;
            if (i >= s.Length || !IsNameStart(s[i]))
                return false;

            while (i < s.Length && IsNamePart(s[i]))
                i++;

            if (i >= s.Length || s[i] != ']')
                return false;

            length = i - index + 1;
            name = s.Substring(nameStart, i - nameStart);
            isOpen = open;
            return true;
        }

        // The effect names this build can animate. Ordinal, so "[Wave]" stays literal text.
        public static bool IsKnownEffect(string name) => name == "wave" || name == "shake";

        // Extracts the effect name from exactly one marker: "[wave]" -> "wave",
        // "[/shake]" -> "shake".
        public static string MarkerName(string markerText)
        {
            if (markerText == null
                || !TryParseMarker(markerText, 0, out int length, out string name, out _)
                || length != markerText.Length)
            {
                throw new ArgumentException($"Not a text effect marker: '{markerText}'.", nameof(markerText));
            }

            return name;
        }

        private static bool IsNameStart(char c) =>
            c == '_' || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

        private static bool IsNamePart(char c) => IsNameStart(c) || (c >= '0' && c <= '9');
    }

    // One "[name]"/"[/name]" marker between the literal and interpolation parts of a template.
    public readonly struct TextEffectMarker
    {
        public TextEffectMarker(string name, bool isOpen)
        {
            Name = name;
            IsOpen = isOpen;
        }

        public string Name { get; }
        public bool IsOpen { get; }
        public string Text => IsOpen ? "[" + Name + "]" : "[/" + Name + "]";
    }

    // A run of visible characters wrapped by one effect. Start/Length are indices into
    // ResolvedText.Text (visible characters only).
    public readonly struct TextEffectSpan
    {
        public TextEffectSpan(string name, int start, int length)
        {
            Name = name;
            Start = start;
            Length = length;
        }

        public string Name { get; }
        public int Start { get; }
        public int Length { get; }
    }

    // A resolved display text: the visible characters and the effect ranges over them.
    public sealed class ResolvedText
    {
        public ResolvedText(string text, IReadOnlyList<TextEffectSpan> effects)
        {
            Text = text ?? string.Empty;
            Effects = effects ?? Array.Empty<TextEffectSpan>();
        }

        public string Text { get; }
        public IReadOnlyList<TextEffectSpan> Effects { get; }
    }
}

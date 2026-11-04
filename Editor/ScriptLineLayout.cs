using System;
using System.Collections.Generic;

namespace NovelForge.Editor
{
    public enum ScriptLineMark
    {
        None,
        Warning,
        Error,
    }

    // Where each logical line of a script sits in the text area: wrapping makes lines taller, so tops add up.
    internal static class ScriptLineLayout
    {
        // measure gives the height of one line's text; an empty line is measured as one space, since it takes a row.
        public static IReadOnlyList<(float Top, float Height)> Compute(string text, Func<string, float> measure)
        {
            string[] lines = text.Split('\n');
            var layout = new List<(float Top, float Height)>(lines.Length);
            float top = 0f;
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd('\r');
                float height = measure(line.Length == 0 ? " " : line);
                layout.Add((top, height));
                top += height;
            }
            return layout;
        }
    }
}

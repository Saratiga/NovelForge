using System;
using System.Collections.Generic;
using NovelForge.Runtime;

namespace NovelForge.Editor
{
    public readonly struct ScriptTextSize
    {
        public ScriptTextSize(int words, int minutes)
        {
            Words = words;
            Minutes = minutes;
        }

        public int Words { get; }
        public int Minutes { get; }
    }

    // How much text a script holds, per label and in all: dialogue and narration, split as the walker counts them, so the
    // numbers compare with Check Script. Choice options do not count. This is all text, not one playthrough.
    public sealed class ScriptStats
    {
        public const int DefaultWordsPerMinute = 150;

        private ScriptStats(IReadOnlyDictionary<string, ScriptTextSize> perLabel, ScriptTextSize beforeFirstLabel, ScriptTextSize total)
        {
            PerLabel = perLabel;
            BeforeFirstLabel = beforeFirstLabel;
            Total = total;
        }

        public IReadOnlyDictionary<string, ScriptTextSize> PerLabel { get; }
        public ScriptTextSize BeforeFirstLabel { get; }
        public ScriptTextSize Total { get; }

        public static ScriptStats Compute(string source, int wordsPerMinute)
        {
            var words = new Dictionary<string, int>();
            int before = 0, total = 0;
            string label = null;
            foreach (string raw in (source ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (DslGrammar.TryParseLabel(line, out string name))
                {
                    label = name;
                    words.TryAdd(label, 0);
                    continue;
                }
                int count = CountWords(TextOf(line));
                total += count;
                if (label == null)
                    before += count;
                else
                    words[label] += count;
            }

            var perLabel = new Dictionary<string, ScriptTextSize>();
            foreach (var pair in words)
                perLabel[pair.Key] = Size(pair.Value, wordsPerMinute);
            return new ScriptStats(perLabel, Size(before, wordsPerMinute), Size(total, wordsPerMinute));
        }

        public static string Describe(ScriptTextSize size)
        {
            string words = size.Words == 1 ? "1 word" : $"{size.Words} words";
            string minutes = size.Minutes == 0 && size.Words > 0 ? "<1 min" : $"{size.Minutes} min";
            return $"{words} · {minutes}";
        }

        private static string TextOf(string line)
        {
            var narration = DslLinePatterns.NarrationLine.Match(line);
            if (narration.Success)
                return NovelForge.Runtime.ScriptCompiler.ParseNarrationRest(narration.Groups[1].Value).text;
            var dialogue = DslLinePatterns.DialogueLine.Match(line);
            return dialogue.Success ? NovelForge.Runtime.ScriptCompiler.ParseDialogueRest(dialogue.Groups[2].Value).text : null;
        }

        private static int CountWords(string text) => string.IsNullOrWhiteSpace(text)
            ? 0
            : text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;

        private static ScriptTextSize Size(int words, int wordsPerMinute) => new(words, wordsPerMinute > 0
            ? (int)Math.Round((double)words / wordsPerMinute, MidpointRounding.AwayFromZero)
            : 0);
    }
}

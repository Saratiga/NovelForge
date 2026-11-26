using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NovelForge.Runtime;

namespace NovelForge.Editor
{
    // Checks one source line at a time, with the compiler's own grammar and tail parsing, so the text measured is
    // the text the game shows: variables read but never set (or set but never read), lines and choice options
    // too long for the box and the buttons, and content ids missing from their libraries.
    public static class ScriptLineChecks
    {
        public static IReadOnlyList<ScriptIssue> Find(string source, CharacterLibrary characters, BackgroundLibrary backgrounds,
            AudioLibrary audio, int maxLineLength = 180, int maxChoiceLength = 60)
        {
            var lines = Lines(source).ToList();
            var issues = new List<ScriptIssue>();
            issues.AddRange(Unpaired(lines, DslLinePatterns.IfLine, DslLinePatterns.SetLine, ScriptIssueKind.ReadNeverSet, "is read but never set"));
            issues.AddRange(Unpaired(lines, DslLinePatterns.SetLine, DslLinePatterns.IfLine, ScriptIssueKind.SetNeverRead, "is set but never read"));
            foreach (var (number, text) in lines)
            {
                CheckLength(number, text, maxLineLength, maxChoiceLength, issues);
                CheckContent(number, text, characters, backgrounds, audio, issues);
            }
            return issues.OrderBy(i => i.Line).ToList();
        }

        // Each variable that `used` names and `other` never does, reported once at its first `used` line.
        private static IEnumerable<ScriptIssue> Unpaired(List<(int Number, string Text)> lines, Regex used, Regex other,
            ScriptIssueKind kind, string what)
        {
            var elsewhere = new HashSet<string>(lines.Select(l => other.Match(l.Text)).Where(m => m.Success).Select(m => m.Groups[1].Value));
            return lines.Select(l => (l.Number, Match: used.Match(l.Text)))
                .Where(u => u.Match.Success && !elsewhere.Contains(u.Match.Groups[1].Value))
                .GroupBy(u => u.Match.Groups[1].Value)
                .Select(g => new ScriptIssue(g.First().Number, kind, $"{g.Key} {what}"));
        }

        private static void CheckLength(int number, string text, int maxLine, int maxChoice, List<ScriptIssue> issues)
        {
            string shown = null;
            Match narration = DslLinePatterns.NarrationLine.Match(text);
            Match dialogue = DslLinePatterns.DialogueLine.Match(text);
            Match option = DslLinePatterns.ChoiceOptionLine.Match(text);
            if (narration.Success)
                shown = ScriptCompiler.ParseNarrationRest(narration.Groups[1].Value).text;
            else if (dialogue.Success)
                shown = ScriptCompiler.ParseDialogueRest(dialogue.Groups[2].Value).text;
            else if (option.Success && option.Groups[1].Value.Length > maxChoice)
                issues.Add(new ScriptIssue(number, ScriptIssueKind.LongChoice,
                    $"choice text is {option.Groups[1].Value.Length} characters, more than {maxChoice}"));
            if (shown != null && shown.Length > maxLine)
                issues.Add(new ScriptIssue(number, ScriptIssueKind.LongLine, $"{shown.Length} characters, more than {maxLine}"));
        }

        private static void CheckContent(int number, string text, CharacterLibrary characters, BackgroundLibrary backgrounds,
            AudioLibrary audio, List<ScriptIssue> issues)
        {
            if (text.StartsWith(">") || text.StartsWith("\""))
                return;
            int space = text.IndexOf(' ');
            string word = space < 0 ? text : text.Substring(0, space);
            // The id is everything after the command word, as the compiler hands it over, so "bg office night" or a
            // bare "bg" is reported instead of skipped.
            string id = space < 0 ? string.Empty : text.Substring(space + 1).Trim();
            bool? found = word switch
            {
                "bg" when backgrounds != null => id.Length > 0 && backgrounds.TryGetBackgroundSprite(id, out _),
                "cg" when backgrounds != null => id == "hide" || (id.Length > 0 && backgrounds.TryGetCgSprite(id, out _)),
                "music" when audio != null => id == "stop" || (id.Length > 0 && audio.TryGetMusicClip(id, out _)),
                "sfx" when audio != null => id.Length > 0 && audio.TryGetSfxClip(id, out _),
                _ => null,
            };
            if (found == false)
            {
                issues.Add(new ScriptIssue(number, ScriptIssueKind.MissingContent, $"{word} '{id}'"));
                return;
            }
            if (found != null || characters == null)
                return;

            Match dialogue = DslLinePatterns.DialogueLine.Match(text);
            if (!dialogue.Success)
                return;
            string characterId = dialogue.Groups[1].Value;
            if (!characters.TryGetCharacter(characterId, out CharacterDefinition character))
            {
                issues.Add(new ScriptIssue(number, ScriptIssueKind.MissingContent, $"character '{characterId}'"));
                return;
            }
            string emotion = ScriptCompiler.ParseDialogueRest(dialogue.Groups[2].Value).emotion;
            if (!string.IsNullOrEmpty(emotion) && !character.TryGetSprite(emotion, out _))
                issues.Add(new ScriptIssue(number, ScriptIssueKind.MissingContent, $"emotion '{characterId} #{emotion}'"));
        }

        private static IEnumerable<(int Number, string Text)> Lines(string source) =>
            (source ?? string.Empty).Replace("\r", "").Split('\n')
                .Select((text, i) => (Number: i + 1, Text: text.Trim()))
                .Where(l => l.Text.Length > 0 && !l.Text.StartsWith("//"));
    }
}

using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NovelForge.Runtime;

namespace NovelForge.Editor
{
    // A script as readable prose for proofreading: dialogue with speakers' names, narration, choices and branches,
    // without the engine's commands. Reads lines with the compiler's grammar, so it needs no script that compiles.
    public static class ScriptDraftExporter
    {
        private static readonly Regex BlankRun = new("\n{3,}", RegexOptions.Compiled);

        // Every label starting with labelPrefix becomes a section, in script order. An empty prefix takes the whole
        // script, with what comes before the first label. A null library leaves ids as names.
        public static string Export(string source, CharacterLibrary characters, string labelPrefix, string title, NovelLanguage language)
        {
            var draft = new StringBuilder("# ").Append(title).Append("\n\n");
            labelPrefix ??= string.Empty;
            bool keep = labelPrefix.Length == 0;
            foreach (string raw in (source ?? string.Empty).Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (DslGrammar.TryParseLabel(line, out string label))
                {
                    keep = label.StartsWith(labelPrefix, System.StringComparison.Ordinal);
                    if (keep)
                        draft.Append("\n## ").Append(label).Append("\n\n");
                    continue;
                }
                if (keep && line.Length > 0 && !line.StartsWith("//", System.StringComparison.Ordinal))
                    AppendLine(draft, line, characters, language);
            }
            return BlankRun.Replace(draft.ToString(), "\n\n").TrimEnd('\n') + "\n";
        }

        private static void AppendLine(StringBuilder draft, string line, CharacterLibrary characters, NovelLanguage language)
        {
            bool russian = language == NovelLanguage.Russian;
            Match narration = DslLinePatterns.NarrationLine.Match(line);
            if (narration.Success)
            {
                draft.Append(NovelForge.Runtime.ScriptCompiler.ParseNarrationRest(narration.Groups[1].Value).text).Append("\n\n");
                return;
            }
            Match option = DslLinePatterns.ChoiceOptionLine.Match(line);
            if (option.Success)
            {
                string text = option.Groups[1].Value;
                draft.Append(russian ? $"- *Выбор:* „{text}“" : $"- *Choice:* “{text}”").Append($" → `{option.Groups[3].Value}`\n");
                return;
            }
            if (line == "choice")
            {
                draft.Append('\n');
                return;
            }
            if (DslGrammar.TryParseEnd(line, out string ending))
            {
                string word = russian ? "финал" : "ending";
                draft.Append(ending != null ? $"\n*({word} `{ending}`)*\n\n" : $"\n*({word})*\n\n");
                return;
            }
            if (DslGrammar.TryParseJump(line, out string target, out bool isGosub) && isGosub)
            {
                draft.Append($"\n*({(russian ? "сцена" : "scene")} `{target}`)*\n\n");
                return;
            }
            if (DslLinePatterns.IfLine.IsMatch(line) || line == "else" || line == "endif")
            {
                draft.Append($"\n`{line}`\n\n");
                return;
            }
            Match dialogue = DslLinePatterns.DialogueLine.Match(line);
            if (dialogue.Success)
            {
                string id = dialogue.Groups[1].Value;
                string name = characters != null && characters.TryGetCharacter(id, out CharacterDefinition character) && !string.IsNullOrEmpty(character.DisplayName)
                    ? character.DisplayName
                    : id;
                draft.Append($"**{name}:** {NovelForge.Runtime.ScriptCompiler.ParseDialogueRest(dialogue.Groups[2].Value).text}\n\n");
            }
        }

        public static void WriteFile(string path, string draft)
        {
            string folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            File.WriteAllText(path, draft, new UTF8Encoding(false));
        }

        public static string DefaultFileName(string scriptPath, string labelPrefix)
        {
            string name = Path.GetFileNameWithoutExtension(scriptPath);
            return string.IsNullOrEmpty(labelPrefix) ? name + ".md" : $"{name}-{labelPrefix}.md";
        }
    }
}

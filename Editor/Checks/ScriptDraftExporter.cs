using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NovelForge.Runtime;

namespace NovelForge.Editor
{
    // A script as readable prose for proofreading: dialogue with speakers' names, narration, choices and branches,
    // without the engine's commands. Reads lines with the compiler's grammar, so it needs no script that compiles;
    // prose comes from the DslParser AST, so escapes are resolved and '{...}' interpolation stays as written.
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

            // Prose and choice text are read through the DSL parser (one line at a time, so a
            // line that does not compile costs only that line). Its TextTemplate keeps the
            // '{...}' placeholders readable and resolves the '\#', '\@', '\{' and '\left'
            // escapes; the parser also drops the emotion, position and id tags.
            if (TryParseProse(line, out SayStatement say))
            {
                if (say.CharacterId == null)
                {
                    draft.Append(say.Text.SourceText).Append("\n\n");
                    return;
                }

                string name = characters != null && characters.TryGetCharacter(say.CharacterId, out CharacterDefinition character)
                    && !string.IsNullOrEmpty(character.DisplayName)
                    ? character.DisplayName
                    : say.CharacterId;
                draft.Append($"**{name}:** {say.Text.SourceText}\n\n");
                return;
            }
            if (TryParseChoiceOption(line, out ChoiceOptionStatement option))
            {
                draft.Append(russian ? $"- *Выбор:* „{option.Text.SourceText}“" : $"- *Choice:* “{option.Text.SourceText}”")
                    .Append($" → `{option.TargetLabel}`\n");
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
            }
        }

        // A single line parsed with the compiler's own parser: dialogue (a speaker id) or
        // narration (no speaker). Lines that are code or do not parse yield no prose.
        private static bool TryParseProse(string line, out SayStatement say)
        {
            say = null;
            try
            {
                ParsedScript parsed = new DslParser().Parse(line);
                if (parsed.Statements.Count == 1 && parsed.Statements[0] is SayStatement statement)
                {
                    say = statement;
                    return true;
                }
                return false;
            }
            catch (ParseException)
            {
                return false;
            }
        }

        // A choice option only parses inside its 'choice' header, so a synthetic one is added.
        private static bool TryParseChoiceOption(string line, out ChoiceOptionStatement option)
        {
            option = null;
            if (line.Length == 0 || line[0] != '"')
                return false;
            try
            {
                ParsedScript parsed = new DslParser().Parse("choice\n" + line);
                if (parsed.Statements.Count == 1 && parsed.Statements[0] is ChoiceStatement choice
                    && choice.Options.Count == 1)
                {
                    option = choice.Options[0];
                    return true;
                }
                return false;
            }
            catch (ParseException)
            {
                return false;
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

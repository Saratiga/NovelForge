using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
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
            AddLineIssues(lines, characters, backgrounds, audio, maxLineLength, maxChoiceLength, issues);
            issues.AddRange(Structural(source));
            return issues.OrderBy(i => i.Line).ToList();
        }

        // The same checks over an include-merged script: one read/set pairing across every file, with
        // each per-line issue attributed to the file its line came from (spec §3.9).
        internal static IReadOnlyList<ScriptIssue> Find(ResolvedScript resolved, CharacterLibrary characters, BackgroundLibrary backgrounds,
            AudioLibrary audio, int maxLineLength = 180, int maxChoiceLength = 60)
        {
            var lines = MergedLines(resolved).ToList();
            var issues = new List<ScriptIssue>();
            AddLineIssues(lines, characters, backgrounds, audio, maxLineLength, maxChoiceLength, issues);
            issues.AddRange(Structural(resolved.Parsed));
            return issues.OrderBy(i => i.Line).ToList();
        }

        private static void AddLineIssues(List<(string File, int Number, string Text)> lines,
            CharacterLibrary characters, BackgroundLibrary backgrounds, AudioLibrary audio,
            int maxLineLength, int maxChoiceLength, List<ScriptIssue> issues)
        {
            issues.AddRange(Unpaired(lines, DslLinePatterns.IfLine, DslLinePatterns.SetLine, ScriptIssueKind.ReadNeverSet, "is read but never set"));
            issues.AddRange(Unpaired(lines, DslLinePatterns.SetLine, DslLinePatterns.IfLine, ScriptIssueKind.SetNeverRead, "is set but never read"));
            foreach (var (file, number, text) in lines)
            {
                CheckLength(number, text, maxLineLength, maxChoiceLength, issues, file);
                CheckContent(number, text, characters, backgrounds, audio, issues, file);
            }
            AddUnvoicedLineIssues(lines, audio, issues);
        }

        // A line with an @id but no voice clip. Only for novels that have any voice at all:
        // without clips every line would warn.
        private static void AddUnvoicedLineIssues(List<(string File, int Number, string Text)> lines, AudioLibrary audio, List<ScriptIssue> issues)
        {
            if (audio == null || audio.voiceClips == null || audio.voiceClips.Length == 0)
                return;
            foreach (var (file, number, text) in lines)
            {
                if (!DslLinePatterns.NarrationLine.IsMatch(text) && !DslLinePatterns.DialogueLine.IsMatch(text))
                    continue;
                Match id = DslGrammar.IdTag.Match(text);
                if (id.Success && !audio.TryGetVoiceClip(id.Groups[1].Value, out _))
                    issues.Add(new ScriptIssue(number, ScriptIssueKind.UnvoicedLine, $"line @{id.Groups[1].Value} has no voice clip", file));
            }
        }

        // Checks that need the statement tree rather than one line at a time: a break/continue
        // outside any loop, a valued return outside a function, a call to a name that is neither
        // a built-in nor a declared function, and a gosub whose argument count differs from the
        // target label's 'params' (read from the AST, not the runtime's merged names).
        internal static IReadOnlyList<ScriptIssue> Structural(string source)
        {
            try
            {
                return Structural(new DslParser().Parse(source ?? string.Empty));
            }
            catch (ParseException e)
            {
                var issues = new List<ScriptIssue>();
                // The parser refuses a valued return outside a function before an AST exists.
                // It reports the plain-return rule first, so read the line to tell a bare
                // 'return' (an ordinary compile error) from 'return <expr>' (this lint).
                if (e.Reason.IndexOf("return", StringComparison.Ordinal) >= 0 && HasReturnValue(source, e.LineNumber))
                {
                    issues.Add(new ScriptIssue(e.LineNumber, ScriptIssueKind.ReturnOutsideFunction,
                        "'return <value>' is only allowed inside a 'function'"));
                }
                return issues;
            }
        }

        // The merged statement tree's structural issues; the resolve already ran the parser's
        // semantic checks, so only the walk is needed here.
        internal static IReadOnlyList<ScriptIssue> Structural(ParsedScript parsed)
        {
            var issues = new List<ScriptIssue>();
            new StructuralChecker(parsed, issues).Run();
            return issues;
        }

        private static bool HasReturnValue(string source, int lineNumber)
        {
            if (lineNumber < 1)
                return false;

            string[] lines = (source ?? string.Empty).Replace("\r\n", "\n").Split('\n');
            if (lineNumber > lines.Length)
                return false;

            string text = lines[lineNumber - 1].Trim();
            const string keyword = "return";
            if (!text.StartsWith(keyword, StringComparison.Ordinal) || text.Length == keyword.Length)
                return false;

            char next = text[keyword.Length];
            if (next != ' ' && next != '\t')
                return false;
            return text.Substring(keyword.Length).Trim().Length > 0;
        }

        private sealed class StructuralChecker
        {
            private readonly ParsedScript _parsed;
            private readonly List<ScriptIssue> _issues;
            private readonly HashSet<string> _functions;
            private readonly Dictionary<string, int> _paramsByLabel = new Dictionary<string, int>(StringComparer.Ordinal);
            private readonly HashSet<(int Line, string Name)> _reportedCalls = new HashSet<(int, string)>();

            public StructuralChecker(ParsedScript parsed, List<ScriptIssue> issues)
            {
                _parsed = parsed;
                _issues = issues;
                _functions = new HashSet<string>(parsed.Functions.Keys, StringComparer.Ordinal);
                CollectParams(parsed.Statements);
            }

            public void Run()
            {
                WalkBody(_parsed.Statements, loopDepth: 0, inFunction: false);
                foreach (FunctionDefinition function in _parsed.Functions.Values)
                    WalkBody(function.Body, loopDepth: 0, inFunction: true);
            }

            // The argument count a gosub must match: the 'params' declarations directly under each
            // label, the same names the compiler binds into the call frame.
            private void CollectParams(IReadOnlyList<Statement> statements)
            {
                string currentLabel = null;
                foreach (Statement statement in statements)
                {
                    if (statement is LabelStatement label)
                    {
                        currentLabel = label.Name;
                        _paramsByLabel[currentLabel] = 0;
                    }
                    else if (currentLabel != null && statement is ParamsStatement parameters)
                    {
                        _paramsByLabel[currentLabel] += parameters.Names.Count;
                    }
                }
            }

            private void WalkBody(IReadOnlyList<Statement> statements, int loopDepth, bool inFunction)
            {
                if (statements == null)
                    return;
                foreach (Statement statement in statements)
                    Walk(statement, loopDepth, inFunction);
            }

            private void Walk(Statement statement, int loopDepth, bool inFunction)
            {
                switch (statement)
                {
                    case BreakStatement _ when loopDepth == 0:
                        _issues.Add(new ScriptIssue(statement.Source.Line, ScriptIssueKind.BreakOutsideLoop,
                            "'break' is only allowed inside a loop"));
                        break;

                    case ContinueStatement _ when loopDepth == 0:
                        _issues.Add(new ScriptIssue(statement.Source.Line, ScriptIssueKind.ContinueOutsideLoop,
                            "'continue' is only allowed inside a loop"));
                        break;

                    case ReturnStatement returned when returned.Value != null && !inFunction:
                        _issues.Add(new ScriptIssue(statement.Source.Line, ScriptIssueKind.ReturnOutsideFunction,
                            "'return <value>' is only allowed inside a 'function'"));
                        break;

                    case JumpStatement jump:
                        if (jump.IsGosub)
                            CheckGosub(jump);
                        foreach (IExpression argument in jump.Args)
                            WalkExpression(argument, statement.Source.Line);
                        break;

                    case SetStatement set:
                        WalkExpression(set.Value, statement.Source.Line);
                        break;

                    case IfStatement conditional:
                        WalkExpression(conditional.Condition, statement.Source.Line);
                        WalkBody(conditional.Then, loopDepth, inFunction);
                        foreach ((IExpression condition, IReadOnlyList<Statement> body) in conditional.ElseIfs)
                        {
                            WalkExpression(condition, statement.Source.Line);
                            WalkBody(body, loopDepth, inFunction);
                        }
                        WalkBody(conditional.ElseBody, loopDepth, inFunction);
                        break;

                    case WhileStatement loop:
                        WalkExpression(loop.Condition, statement.Source.Line);
                        WalkBody(loop.Body, loopDepth + 1, inFunction);
                        break;

                    case ForStatement loop:
                        WalkExpression(loop.Iterable, statement.Source.Line);
                        WalkBody(loop.Body, loopDepth + 1, inFunction);
                        break;

                    case SayStatement say:
                        WalkTemplate(say.Text, statement.Source.Line);
                        break;

                    case ChoiceStatement choice:
                        foreach (ChoiceOptionStatement option in choice.Options)
                        {
                            if (option.Condition != null)
                                WalkExpression(option.Condition, statement.Source.Line);
                            WalkTemplate(option.Text, statement.Source.Line);
                        }
                        break;

                    case ExprStatement expression:
                        WalkExpression(expression.Expr, statement.Source.Line);
                        break;
                }
            }

            private void CheckGosub(JumpStatement jump)
            {
                if (!_paramsByLabel.TryGetValue(jump.Label, out int declared))
                    return;   // a missing label is the compiler's error, not an arity one

                if (jump.Args.Count == declared)
                    return;

                _issues.Add(new ScriptIssue(jump.Source.Line, ScriptIssueKind.GosubArgumentCount,
                    $"gosub '{jump.Label}' passes {jump.Args.Count} argument(s) but '{jump.Label}' declares {declared}"));
            }

            private void WalkTemplate(TextTemplate template, int line)
            {
                if (template == null)
                    return;
                CheckTextEffects(template, line);
                foreach (object part in template.Parts)
                {
                    if (part is IExpression expression)
                        WalkExpression(expression, line);
                }
            }

            // The '[...]' markers around a run of text: an unknown effect, an effect opened while
            // another is still open, and an open/close pair that does not balance.
            private void CheckTextEffects(TextTemplate template, int line)
            {
                var open = new List<string>();
                var unknown = new HashSet<string>(StringComparer.Ordinal);

                foreach (object part in template.Parts)
                {
                    if (!(part is TextEffectMarker marker))
                        continue;

                    if (!TextEffectSyntax.IsKnownEffect(marker.Name))
                    {
                        if (marker.IsOpen && unknown.Add(marker.Name))
                            _issues.Add(new ScriptIssue(line, ScriptIssueKind.UnknownTextEffect,
                                $"unknown text effect '{marker.Name}'"));
                        continue;
                    }

                    if (marker.IsOpen)
                    {
                        if (open.Count > 0 && open[open.Count - 1] != marker.Name)
                            _issues.Add(new ScriptIssue(line, ScriptIssueKind.NestedTextEffect,
                                $"text effect '{marker.Name}' is nested inside '{open[open.Count - 1]}'"));
                        open.Add(marker.Name);
                        continue;
                    }

                    if (open.Count == 0 || open[open.Count - 1] != marker.Name)
                        _issues.Add(new ScriptIssue(line, ScriptIssueKind.UnbalancedTextEffect,
                            $"'{marker.Name}' is closed without a matching open"));
                    else
                        open.RemoveAt(open.Count - 1);
                }

                if (open.Count > 0)
                    _issues.Add(new ScriptIssue(line, ScriptIssueKind.UnbalancedTextEffect, $"'{open[open.Count - 1]}' is not closed"));
            }

            private void WalkExpression(IExpression expression, int line)
            {
                switch (expression)
                {
                    case UnaryExpression unary:
                        WalkExpression(unary.Operand, line);
                        break;

                    case BinaryExpression binary:
                        WalkExpression(binary.Left, line);
                        WalkExpression(binary.Right, line);
                        break;

                    case IndexExpression index:
                        WalkExpression(index.Target, line);
                        WalkExpression(index.Index, line);
                        break;

                    case MemberExpression member:
                        WalkExpression(member.Target, line);
                        break;

                    case CallExpression call:
                        if (call.Target is IExpression receiver)
                            WalkExpression(receiver, line);
                        foreach (IExpression argument in call.Args)
                            WalkExpression(argument, line);
                        CheckCall(call, line);
                        break;

                    case ListLiteralExpression list:
                        foreach (IExpression item in list.Items)
                            WalkExpression(item, line);
                        break;

                    case MapLiteralExpression map:
                        foreach ((string _, IExpression value) in map.Entries)
                            WalkExpression(value, line);
                        break;
                }
            }

            private void CheckCall(CallExpression call, int line)
            {
                // A member call ("map.get(...)") is a method, not a script function.
                if (call.Target != null || _functions.Contains(call.Name) || BuiltinFunctions.IsBuiltin(call.Name))
                    return;
                if (_reportedCalls.Add((line, call.Name)))
                    _issues.Add(new ScriptIssue(line, ScriptIssueKind.UnknownFunction, $"unknown function '{call.Name}'"));
            }
        }

        // Each variable that `used` names and `other` never does, reported once at its first `used` line.
        private static IEnumerable<ScriptIssue> Unpaired(List<(string File, int Number, string Text)> lines, Regex used, Regex other,
            ScriptIssueKind kind, string what)
        {
            var elsewhere = new HashSet<string>(lines.Select(l => other.Match(l.Text)).Where(m => m.Success).Select(m => m.Groups[1].Value));
            return lines.Select(l => (l.File, l.Number, Match: used.Match(l.Text)))
                .Where(u => u.Match.Success && !elsewhere.Contains(u.Match.Groups[1].Value))
                .GroupBy(u => u.Match.Groups[1].Value)
                .Select(g => new ScriptIssue(g.First().Number, kind, $"{g.Key} {what}", g.First().File));
        }

        private static void CheckLength(int number, string text, int maxLine, int maxChoice, List<ScriptIssue> issues, string file)
        {
            string shown = null;
            Match narration = DslLinePatterns.NarrationLine.Match(text);
            Match dialogue = DslLinePatterns.DialogueLine.Match(text);
            Match option = DslLinePatterns.ChoiceOptionLine.Match(text);
            if (narration.Success)
                shown = StripEffectMarkers(ScriptCompiler.ParseNarrationRest(narration.Groups[1].Value).text);
            else if (dialogue.Success)
                shown = StripEffectMarkers(ScriptCompiler.ParseDialogueRest(dialogue.Groups[2].Value).text);
            else if (option.Success && option.Groups[1].Value.Length > maxChoice)
                issues.Add(new ScriptIssue(number, ScriptIssueKind.LongChoice,
                    $"choice text is {option.Groups[1].Value.Length} characters, more than {maxChoice}", file));
            if (shown != null && shown.Length > maxLine)
                issues.Add(new ScriptIssue(number, ScriptIssueKind.LongLine, $"{shown.Length} characters, more than {maxLine}", file));
        }

        // Removes only the known-effect markers, so they do not count toward the line length. Unknown
        // markers like "[foo]" stay literal text because ResolveText re-emits them.
        private static string StripEffectMarkers(string text)
        {
            var result = new StringBuilder(text.Length);
            int i = 0;
            while (i < text.Length)
            {
                if (text[i] == '[' && TextEffectSyntax.TryParseMarker(text, i, out int length, out string name, out _)
                    && TextEffectSyntax.IsKnownEffect(name))
                {
                    i += length;
                    continue;
                }
                result.Append(text[i]);
                i++;
            }
            return result.ToString();
        }

        private static void CheckContent(int number, string text, CharacterLibrary characters, BackgroundLibrary backgrounds,
            AudioLibrary audio, List<ScriptIssue> issues, string file)
        {
            if (text.StartsWith(">") || text.StartsWith("\""))
                return;
            CheckStageX(number, text, issues, file);
            int space = text.IndexOf(' ');
            string word = space < 0 ? text : text.Substring(0, space);
            // The id is everything after the command word, as the compiler hands it over, so "bg office night" or a
            // bare "bg" is reported instead of skipped. show/move take further tags after the id, so only their first
            // token names the character.
            string id = space < 0 ? string.Empty : text.Substring(space + 1).Trim();
            string contentId = word is "show" or "move" ? FirstToken(id) : id;
            bool? found = word switch
            {
                "bg" when backgrounds != null => id.Length > 0 && backgrounds.TryGetBackgroundSprite(id, out _),
                "cg" when backgrounds != null => id == "hide" || (id.Length > 0 && backgrounds.TryGetCgSprite(id, out _)),
                "music" when audio != null => id == "stop" || (id.Length > 0 && audio.TryGetMusicClip(id, out _)),
                "sfx" when audio != null => id.Length > 0 && audio.TryGetSfxClip(id, out _),
                "voice" when audio != null => id.Length > 0 && audio.TryGetVoiceClip(id, out _),
                "show" or "move" when characters != null => contentId.Length > 0 && characters.TryGetCharacter(contentId, out _),
                _ => null,
            };
            if (found == false)
            {
                issues.Add(new ScriptIssue(number, ScriptIssueKind.MissingContent, $"{word} '{contentId}'", file));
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
                issues.Add(new ScriptIssue(number, ScriptIssueKind.MissingContent, $"character '{characterId}'", file));
                return;
            }
            string emotion = ScriptCompiler.ParseDialogueRest(dialogue.Groups[2].Value).emotion;
            if (!string.IsNullOrEmpty(emotion) && !character.TryGetSprite(emotion, out _))
                issues.Add(new ScriptIssue(number, ScriptIssueKind.MissingContent, $"emotion '{characterId} #{emotion}'", file));
        }

        private static string FirstToken(string args)
        {
            int space = args.IndexOf(' ');
            return space < 0 ? args : args.Substring(0, space);
        }

        // The x an 'at'/'to' tag asks for, when it leaves the stage: legal (walking off stage), but a note.
        private static void CheckStageX(int number, string text, List<ScriptIssue> issues, string file)
        {
            float? x = null;
            int space = text.IndexOf(' ');
            string word = space < 0 ? text : text.Substring(0, space);
            string rest = space < 0 ? string.Empty : text.Substring(space + 1).Trim();

            Match dialogue = DslLinePatterns.DialogueLine.Match(text);
            if (dialogue.Success)
                x = ScriptCompiler.ParseDialogueRest(dialogue.Groups[2].Value).placement?.X;
            else if (word == "show")
                x = TrailingPlacementX(rest);
            else if (word == "move")
            {
                Match to = Regex.Match(rest, @"\bto\s+(-?\d*\.?\d+(?:[eE][+-]?\d+)?)");
                if (to.Success)
                    x = float.Parse(to.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            if (x is < 0f or > 1f)
            {
                string xTagText = x.Value.ToString(CultureInfo.InvariantCulture);
                issues.Add(new ScriptIssue(number, ScriptIssueKind.OffStage,
                    $"x {xTagText} is outside the stage width 0..1", file));
            }
        }

        // The x of a 'show' line's trailing tags: the last 'at <n>' or preset in the trailing run.
        private static float? TrailingPlacementX(string args)
        {
            string first = FirstToken(args);
            string rest = first.Length == args.Length ? string.Empty : args.Substring(first.Length).Trim();
            float? x = null;
            for (;;)
            {
                Match tag = DslGrammar.TransformTag.Match(rest);
                if (tag.Success)
                {
                    if (tag.Groups[1].Value == "at" && x == null)
                        x = float.Parse(tag.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
                    rest = rest.Remove(tag.Index).TrimEnd();
                    continue;
                }
                Match preset = DslGrammar.TrailingPosition.Match(rest);
                if (preset.Success)
                {
                    x ??= ActorPlacement.PresetX(preset.Groups[1].Value);
                    rest = rest.Remove(preset.Index).TrimEnd();
                    continue;
                }
                return x;
            }
        }

        private static IEnumerable<(string File, int Number, string Text)> Lines(string source) =>
            (source ?? string.Empty).Replace("\r", "").Split('\n')
                .Select((text, i) => (File: (string)null, Number: i + 1, Text: text.Trim()))
                .Where(l => l.Text.Length > 0 && !l.Text.StartsWith("//"));

        // One entry per non-blank, non-comment line of every merged file, in merge order (the entry
        // first). Each line keeps the file it came from and its 1-based line within that file.
        private static IEnumerable<(string File, int Number, string Text)> MergedLines(ResolvedScript resolved)
        {
            foreach (string file in resolved.Files)
            {
                if (!resolved.Sources.TryGetValue(file ?? string.Empty, out IReadOnlyList<string> fileLines))
                    continue;
                for (int i = 0; i < fileLines.Count; i++)
                {
                    string text = fileLines[i].Trim();
                    if (text.Length > 0 && !text.StartsWith("//"))
                        yield return (file, i + 1, text);
                }
            }
        }
    }
}

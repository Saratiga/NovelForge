using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NovelForge.Runtime
{
    // Lowers the statement AST (ParsedScript) to the runtime command list. The parser has already
    // decided the language; this class only assigns command indexes, patches jump targets, gives
    // every line of text its localization id and records each command's source line.
    public class ScriptCompiler
    {
        private readonly CommandRegistry _registry;

        public ScriptCompiler(CommandRegistry registry = null)
        {
            _registry = registry ?? CommandRegistry.CreateDefault();
        }

        public NovelScript Compile(string source) => Compile(source, null);

        internal NovelScript Compile(string source, List<LineIdEntry> ids)
        {
            ParsedScript parsed = new DslParser().Parse(source);
            return Compile(parsed, ids, SingleSource(null, source));
        }

        public NovelScript Compile(ParsedScript parsed) => Compile(parsed, null, null);

        // Compiles an entry script together with every file it includes into one NovelScript
        // (spec §3.9). loadInclude receives the path already resolved against the including file.
        public NovelScript CompileWithIncludes(string entrySource, string entryFile, Func<string, string> loadInclude) =>
            Compile(IncludeResolver.Resolve(entrySource, entryFile, loadInclude));

        public NovelScript Compile(ResolvedScript resolved) => Compile(resolved, null);

        internal NovelScript Compile(ResolvedScript resolved, List<LineIdEntry> ids)
        {
            if (resolved == null)
                throw new ArgumentNullException(nameof(resolved));
            return Compile(resolved.Parsed, ids, resolved.Sources);
        }

        // sources, when known, gives each command the trimmed text of its own source line (LineOf and
        // SegmentHash). It maps a file name to that file's lines, so a merged (include) script
        // recovers every command's text from the file it came from.
        internal NovelScript Compile(ParsedScript parsed, List<LineIdEntry> ids,
            IReadOnlyDictionary<string, IReadOnlyList<string>> sources)
        {
            if (parsed == null)
                throw new ArgumentNullException(nameof(parsed));

            var state = new Lowering(this, parsed, ids, sources);
            state.Run(parsed.Statements);
            return state.Build();
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<string>> SingleSource(string file, string source) =>
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                [file ?? string.Empty] = SplitLines(source),
            };

        private static IReadOnlyList<string> SplitLines(string source) =>
            source.Replace("\r\n", "\n").Split('\n');

        // --- Editor helpers ---------------------------------------------------------------------
        // Shared with the editor tools that still classify source lines themselves (Tasks 11-14
        // move them onto DslParser); the compiler itself no longer calls these.

        // Only the @id tag: narration has no actor, so '#word' and a trailing 'left' stay part of the text.
        internal static (string text, string id) ParseNarrationRest(string rest)
        {
            var idMatch = DslGrammar.IdTag.Match(rest);
            if (!idMatch.Success)
                return (rest.Trim(), null);
            return (rest.Remove(idMatch.Index, idMatch.Length).Trim(), idMatch.Groups[1].Value);
        }

        internal static (string text, string emotion, ActorPlacement placement, string id) ParseDialogueRest(string rest)
        {
            string emotion = null;
            string id = null;
            string text = rest;

            var emotionMatch = DslGrammar.EmotionTag.Match(text);
            if (emotionMatch.Success)
            {
                emotion = emotionMatch.Groups[1].Value;
                text = text.Remove(emotionMatch.Index, emotionMatch.Length).TrimEnd();
            }

            var idMatch = DslGrammar.IdTag.Match(text);
            if (idMatch.Success)
            {
                id = idMatch.Groups[1].Value;
                text = text.Remove(idMatch.Index, idMatch.Length).TrimEnd();
            }

            // Known limitation, as with the position word: a line that legitimately ends in
            // 'at/y/scale/z <number>' is read as a tag — escape it ('\at') or rephrase.
            var placement = new ActorPlacement();
            for (;;)
            {
                Match tag = DslGrammar.TransformTag.Match(text);
                if (tag.Success)
                {
                    string field = tag.Groups[1].Value;
                    bool taken = field == "at" && placement.X != null
                              || field == "y" && placement.Y != null
                              || field == "scale" && placement.Scale != null
                              || field == "z" && placement.Z != null;
                    if (taken)
                        break;
                    float value = float.Parse(tag.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
                    switch (field)
                    {
                        case "at": placement.X = value; break;
                        case "y": placement.Y = value; break;
                        case "scale": placement.Scale = value; break;
                        case "z": placement.Z = (int)Math.Round(value); break;
                    }
                    text = text.Remove(tag.Index).TrimEnd();
                    continue;
                }
                Match position = DslGrammar.TrailingPosition.Match(text);
                if (position.Success)
                {
                    placement.X ??= ActorPlacement.PresetX(position.Groups[1].Value);
                    text = text.Remove(position.Index).TrimEnd();
                    continue;
                }
                break;
            }
            return (text.Trim(), emotion, placement.IsEmpty ? null : placement, id);
        }

        internal static bool TryParseLiteral(string token, out object value)
        {
            value = null;
            if (token == "true") value = true;
            else if (token == "false") value = false;
            else if (token.StartsWith("\"") && token.EndsWith("\"") && token.Length >= 2)
                value = token.Substring(1, token.Length - 2);
            else if (int.TryParse(token, System.Globalization.NumberStyles.Integer,
                         System.Globalization.CultureInfo.InvariantCulture, out int i))
                value = i;
            else if (float.TryParse(token, System.Globalization.NumberStyles.Float,
                         System.Globalization.CultureInfo.InvariantCulture, out float f))
                value = f;
            return value != null;
        }

        // --- Lowering state ---------------------------------------------------------------------

        private sealed class LoopFrame
        {
            public readonly int ContinueTarget;
            public readonly List<BreakCommand> Breaks = new List<BreakCommand>();

            public LoopFrame(int continueTarget) => ContinueTarget = continueTarget;
        }

        private sealed class Lowering
        {
            private readonly ScriptCompiler _compiler;
            private readonly List<LineIdEntry> _ids;
            private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _sources;
            private readonly IReadOnlyDictionary<string, FunctionDefinition> _functions;
            private readonly CommentMap _comments;

            private readonly List<Command> _commands = new List<Command>();
            private readonly Dictionary<string, int> _labels = new Dictionary<string, int>(StringComparer.Ordinal);
            // (command, target label, choice option index-or-null, source, command index)
            private readonly List<(Command command, string labelName, int? choiceOption, SourceRef source, int commandIndex)> _pendingRefs =
                new List<(Command, string, int?, SourceRef, int)>();
            private readonly Stack<LoopFrame> _loops = new Stack<LoopFrame>();
            private readonly List<SourceRef> _commandSources = new List<SourceRef>();
            // Ruling 16: a for body is a closed region [start, end] = [ForEachIndex, PopScopeIndex].
            // Control flow may enter only through the ForEachCommand and leave only by natural
            // exhaustion or 'break' (both target the PopScopeCommand or the head).
            private readonly List<(int start, int end)> _forRegions = new List<(int, int)>();

            // Localization: every dialogue line and choice option gets a stable id, either explicit
            // (@tag) or auto-generated as "<nearest label>_<ordinal>". usedIds enforces global
            // uniqueness; explicitIds lets an automatic id skip numbers an explicit id takes
            // anywhere in the script, so a new line among stamped ones compiles.
            private readonly HashSet<string> _explicitIds;
            private readonly HashSet<string> _usedIds = new HashSet<string>(StringComparer.Ordinal);
            private readonly Dictionary<string, List<string>> _paramNames;
            private string _currentLabel = "_start";
            private int _lineIdOrdinal;

            public Lowering(ScriptCompiler compiler, ParsedScript parsed, List<LineIdEntry> ids,
                IReadOnlyDictionary<string, IReadOnlyList<string>> sources)
            {
                _compiler = compiler;
                _ids = ids;
                _sources = sources;
                _functions = parsed.Functions;
                _comments = CommentMap.FromSources(sources);
                _explicitIds = CollectExplicitIds(parsed.Statements);
                _paramNames = CollectParamNames(parsed.Statements);
            }

            public void Run(IReadOnlyList<Statement> statements)
            {
                LowerBlock(statements);
                ResolvePendingRefs();
            }

            public NovelScript Build()
            {
                List<string> commandTexts = null;
                if (_sources != null)
                {
                    commandTexts = new List<string>(_commandSources.Count);
                    foreach (SourceRef source in _commandSources)
                        commandTexts.Add(TextOf(source));
                }

                var lines = new List<int>(_commandSources.Count);
                foreach (SourceRef source in _commandSources)
                    lines.Add(source.Line);

                return new NovelScript(_commands, _labels, lines, commandTexts, _functions);
            }

            // The trimmed text of the command's own line, read from the file it came from.
            private string TextOf(SourceRef source)
            {
                if (_sources == null || !_sources.TryGetValue(source.File ?? string.Empty, out var lines))
                    return string.Empty;
                return source.Line >= 1 && source.Line <= lines.Count ? lines[source.Line - 1].Trim() : string.Empty;
            }

            // --- Statements ---------------------------------------------------------------------

            private void LowerBlock(IReadOnlyList<Statement> statements)
            {
                foreach (Statement statement in statements)
                    Lower(statement);
            }

            private void Lower(Statement statement)
            {
                switch (statement)
                {
                    case LabelStatement label:
                        LowerLabel(label);
                        break;
                    case EndStatement end:
                        Emit(new EndCommand(end.Ending), end.Source);
                        break;
                    case JumpStatement jump:
                        LowerJump(jump);
                        break;
                    case ReturnStatement:
                        Emit(new ReturnCommand(), statement.Source);
                        break;
                    case SetStatement set:
                        Emit(new SetVariableCommand(set.Target, set.Op, set.Value), set.Source);
                        break;
                    case IfStatement ifStatement:
                        LowerIf(ifStatement);
                        break;
                    case WhileStatement whileStatement:
                        LowerWhile(whileStatement);
                        break;
                    case ForStatement forStatement:
                        LowerFor(forStatement);
                        break;
                    case BreakStatement:
                        LowerBreak(statement.Source);
                        break;
                    case ContinueStatement:
                        LowerContinue(statement.Source);
                        break;
                    case SayStatement say:
                        LowerSay(say);
                        break;
                    case ChoiceStatement choice:
                        LowerChoice(choice);
                        break;
                    case ExprStatement expression:
                        Emit(new CallFunctionCommand(expression.Expr), expression.Source);
                        break;
                    case CommandStatement command:
                        LowerCommand(command);
                        break;
                    case LocalStatement:
                    case ParamsStatement:
                        // Declarations of the enclosing gosub label; their names travel in GosubCommand.
                        break;
                    case IncludeStatement include:
                        // The resolver splices included statements in before lowering; one that gets
                        // here was compiled from a bare string, where no file loader was available.
                        throw new ParseException(include.Source,
                            "'include' needs a file loader; use ScriptCompiler.CompileWithIncludes or IncludeResolver.");
                    default:
                        throw new ParseException(statement.Source,
                            $"Unsupported statement '{statement.GetType().Name}'.");
                }
            }

            private void LowerLabel(LabelStatement label)
            {
                if (_labels.ContainsKey(label.Name))
                    throw new ParseException(label.Source, $"Duplicate label '{label.Name}'.");

                _labels[label.Name] = _commands.Count;
                _currentLabel = label.Name;
                _lineIdOrdinal = 0;
            }

            private void LowerJump(JumpStatement jump)
            {
                Command command;
                if (jump.IsGosub)
                {
                    _paramNames.TryGetValue(jump.Label, out List<string> paramNames);
                    command = new GosubCommand(-1, paramNames, jump.Args);
                }
                else
                {
                    command = new JumpCommand(-1);
                }

                _pendingRefs.Add((command, jump.Label, null, jump.Source, _commands.Count));
                Emit(command, jump.Source);
            }

            private void LowerIf(IfStatement statement)
            {
                var branches = new List<(IExpression Condition, IReadOnlyList<Statement> Body, SourceRef Source)>
                {
                    (statement.Condition, statement.Then, statement.Source),
                };
                for (int i = 0; i < statement.ElseIfs.Count; i++)
                {
                    SourceRef source = statement.ElseIfSources != null && i < statement.ElseIfSources.Count
                        ? statement.ElseIfSources[i]
                        : statement.Source;
                    branches.Add((statement.ElseIfs[i].condition, statement.ElseIfs[i].body, source));
                }

                bool hasElse = statement.ElseSource.Line != 0 || statement.ElseBody.Count > 0;
                var endJumps = new List<JumpCommand>();

                for (int i = 0; i < branches.Count; i++)
                {
                    (IExpression conditionExpression, IReadOnlyList<Statement> body, SourceRef source) = branches[i];
                    var condition = new ConditionalJumpCommand(conditionExpression, -1);
                    Emit(condition, source);
                    LowerBlock(body);

                    bool hasNext = i + 1 < branches.Count || hasElse;
                    if (!hasNext)
                    {
                        condition.FalseTargetIndex = _commands.Count;
                        break;
                    }

                    // The jump past this branch belongs to the keyword that ends it: the next
                    // 'elseif' or, for the last branch, 'else' — the same line the old compiler used.
                    SourceRef jumpSource = i + 1 < branches.Count ? branches[i + 1].Source : statement.ElseSource;
                    if (jumpSource.Line == 0)
                        jumpSource = statement.Source;
                    var jump = new JumpCommand(-1);
                    Emit(jump, jumpSource);
                    endJumps.Add(jump);
                    condition.FalseTargetIndex = _commands.Count;
                }

                if (hasElse)
                    LowerBlock(statement.ElseBody);

                foreach (JumpCommand jump in endJumps)
                    jump.TargetIndex = _commands.Count;
            }

            private void LowerWhile(WhileStatement statement)
            {
                int head = _commands.Count;
                var condition = new WhileCommand(statement.Condition, -1);
                Emit(condition, statement.Source);

                var frame = new LoopFrame(head);
                _loops.Push(frame);
                LowerBlock(statement.Body);
                _loops.Pop();

                Emit(new JumpCommand(head), EndSource(statement.EndSource, statement.Source));
                condition.ExitIndex = _commands.Count;
                CloseLoop(frame);
            }

            private void LowerFor(ForStatement statement)
            {
                int head = _commands.Count;
                var loop = new ForEachCommand(statement.Var, statement.Iterable, -1);
                Emit(loop, statement.Source);

                var frame = new LoopFrame(head);
                _loops.Push(frame);
                LowerBlock(statement.Body);
                _loops.Pop();

                SourceRef endSource = EndSource(statement.EndSource, statement.Source);
                Emit(new JumpCommand(head), endSource);

                // The loop variable lives in a frame the loop pushes on entry. Both a natural exit
                // (the exhausted ForEachCommand) and 'break' jump to this PopScopeCommand, so the
                // frame is popped exactly once and the variable cannot leak into the globals.
                int popIndex = _commands.Count;
                loop.ExitIndex = popIndex;
                CloseLoop(frame);   // breaks land on the pop, merging with the natural exit
                Emit(new PopScopeCommand(loop), endSource);

                // Record the closed region after the pop index is known; _pendingRefs are resolved
                // once every loop has been lowered, so the checks below see all regions.
                _forRegions.Add((head, popIndex));
            }

            private void LowerBreak(SourceRef source)
            {
                if (_loops.Count == 0)
                    throw new ParseException(source, "'break' is only allowed inside a loop.");

                var command = new BreakCommand(-1);
                Emit(command, source);
                _loops.Peek().Breaks.Add(command);
            }

            private void LowerContinue(SourceRef source)
            {
                if (_loops.Count == 0)
                    throw new ParseException(source, "'continue' is only allowed inside a loop.");

                Emit(new ContinueCommand(_loops.Peek().ContinueTarget), source);
            }

            private void CloseLoop(LoopFrame frame)
            {
                foreach (BreakCommand command in frame.Breaks)
                    command.TargetIndex = _commands.Count;
            }

            private void LowerSay(SayStatement say)
            {
                int lineNumber = say.Source.Line;
                string lineId = AllocateId(say.LineId, say.Source);
                _ids?.Add(new LineIdEntry(lineNumber, lineId, say.LineId != null, say.Text.SourceText, say.Source.File));
                Emit(new SayLineCommand(say.CharacterId, say.Text, say.Emotion, say.Placement, lineId), say.Source);
            }

            private void LowerChoice(ChoiceStatement choice)
            {
                var texts = new List<TextTemplate>(choice.Options.Count);
                var ids = new string[choice.Options.Count];
                var conditions = new List<IExpression>(choice.Options.Count);

                for (int i = 0; i < choice.Options.Count; i++)
                {
                    ChoiceOptionStatement option = choice.Options[i];
                    SourceRef source = option.Source.Line != 0 ? option.Source : choice.Source;
                    ids[i] = AllocateId(option.LineId, source);
                    _ids?.Add(new LineIdEntry(source.Line, ids[i], option.LineId != null, option.Text.SourceText, source.File));
                    texts.Add(option.Text);
                    conditions.Add(option.Condition);
                }

                var command = new ChoiceCommand(texts, ids, conditions, choice.Options.Count);
                int commandIndex = _commands.Count;
                for (int i = 0; i < choice.Options.Count; i++)
                {
                    SourceRef source = choice.Options[i].Source.Line != 0
                        ? choice.Options[i].Source
                        : choice.Source;
                    _pendingRefs.Add((command, choice.Options[i].TargetLabel, i, source, commandIndex));
                }
                Emit(command, choice.Source);
            }

            private void LowerCommand(CommandStatement statement)
            {
                Command command;
                try
                {
                    if (!_compiler._registry.TryCreate(statement.Name, statement.RawArgs, out command))
                        throw new ParseException(statement.Source, $"Unknown command '{statement.Name}'.");
                }
                catch (Exception e) when (e is not ParseException)
                {
                    // A registered factory (e.g. "wait"'s float.Parse) can throw its own exception
                    // type on bad arguments — re-raise as a located ParseException so every parse
                    // failure, built-in or custom, carries a line number.
                    throw new ParseException(statement.Source,
                        $"Command '{statement.Name}' rejected arguments '{statement.RawArgs}': {e.Message}");
                }

                Emit(command, statement.Source);
            }

            // --- Helpers ------------------------------------------------------------------------

            private void Emit(Command command, SourceRef source)
            {
                command.Source = source;
                command.SourceComment = _comments.Take(source);
                _commands.Add(command);
                _commandSources.Add(source);
            }

            private void ResolvePendingRefs()
            {
                foreach ((Command command, string labelName, int? choiceOption, SourceRef source, int commandIndex) in _pendingRefs)
                {
                    if (!_labels.TryGetValue(labelName, out int targetIndex))
                        throw new ParseException(source, $"Undefined label '{labelName}'.");

                    switch (command)
                    {
                        case JumpCommand jump:
                            jump.TargetIndex = targetIndex;
                            break;
                        case GosubCommand gosub:
                            // gosub/return are not restricted by Ruling 16: 'return' resumes at the
                            // call site, so the for frame caught between them stays balanced.
                            gosub.TargetIndex = targetIndex;
                            break;
                        case ChoiceCommand choice:
                            choice.ResolveTarget(choiceOption.Value, targetIndex);
                            break;
                    }

                    if (command is JumpCommand)
                        CheckForRegions(source, commandIndex, targetIndex, "jump");
                    else if (command is ChoiceCommand)
                        CheckForRegions(source, commandIndex, targetIndex, "choice option");
                }
            }

            // Ruling 16: a for body is a closed region [start, end]. Its start and end are inside,
            // so a 'continue'-style jump to the head and a 'break'-style landing on the pop stay
            // legal; anything crossing the boundary in either direction is a compile error.
            private void CheckForRegions(SourceRef source, int sourceIndex, int targetIndex, string what)
            {
                foreach ((int start, int end) in _forRegions)
                {
                    bool sourceInside = sourceIndex >= start && sourceIndex <= end;
                    bool targetInside = targetIndex >= start && targetIndex <= end;

                    if (sourceInside && !targetInside)
                        throw new ParseException(source, $"{what} escapes a 'for' loop.");
                    if (!sourceInside && targetInside)
                        throw new ParseException(source, $"{what} jumps into a 'for' loop.");
                }
            }

            private string AllocateId(string explicitId, SourceRef source)
            {
                _lineIdOrdinal++;
                string id = explicitId;
                if (id == null)
                {
                    int number = _lineIdOrdinal;
                    id = $"{_currentLabel}_{number}";
                    while (_explicitIds.Contains(id) || _usedIds.Contains(id))
                        id = $"{_currentLabel}_{++number}";
                }
                if (!_usedIds.Add(id))
                    throw new ParseException(source, $"Duplicate localization id '{id}'.");
                return id;
            }

            private static SourceRef EndSource(SourceRef end, SourceRef fallback) =>
                end.Line != 0 ? end : fallback;

            private static HashSet<string> CollectExplicitIds(IReadOnlyList<Statement> statements)
            {
                var found = new HashSet<string>(StringComparer.Ordinal);
                CollectExplicitIds(statements, found);
                return found;
            }

            private static void CollectExplicitIds(IReadOnlyList<Statement> statements, HashSet<string> found)
            {
                foreach (Statement statement in statements)
                {
                    switch (statement)
                    {
                        case SayStatement say when say.LineId != null:
                            found.Add(say.LineId);
                            break;
                        case ChoiceStatement choice:
                            foreach (ChoiceOptionStatement option in choice.Options)
                            {
                                if (option.LineId != null)
                                    found.Add(option.LineId);
                            }
                            break;
                        case IfStatement ifStatement:
                            CollectExplicitIds(ifStatement.Then, found);
                            foreach ((IExpression _, IReadOnlyList<Statement> body) in ifStatement.ElseIfs)
                                CollectExplicitIds(body, found);
                            CollectExplicitIds(ifStatement.ElseBody, found);
                            break;
                        case WhileStatement whileStatement:
                            CollectExplicitIds(whileStatement.Body, found);
                            break;
                        case ForStatement forStatement:
                            CollectExplicitIds(forStatement.Body, found);
                            break;
                    }
                }
            }

            // 'params' and 'local' at the top level of a label become the names a gosub call binds
            // into the new frame (Task 8 consumes them; the compiler only collects them here).
            private static Dictionary<string, List<string>> CollectParamNames(IReadOnlyList<Statement> statements)
            {
                var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                List<string> current = null;
                foreach (Statement statement in statements)
                {
                    if (statement is LabelStatement label)
                    {
                        current = new List<string>();
                        result[label.Name] = current;
                    }
                    else if (current != null && statement is ParamsStatement parameters)
                    {
                        current.AddRange(parameters.Names);
                    }
                    else if (current != null && statement is LocalStatement local)
                    {
                        current.AddRange(local.Names);
                    }
                }
                return result;
            }
        }

        // --- Comments ---------------------------------------------------------------------------

        // A comment attaches to the first command emitted from the line that follows it (the old
        // compiler's pendingComment). Comments are not part of the statement AST, so they are read
        // back from the source lines when the caller has them. With 'include' each file has its own
        // lines, so comments are keyed by (file, line).
        private sealed class CommentMap
        {
            private readonly Dictionary<(string file, int line), string> _byLine;
            private readonly HashSet<(string file, int line)> _taken = new HashSet<(string, int)>();

            private CommentMap(Dictionary<(string, int), string> byLine) => _byLine = byLine;

            public static CommentMap FromSources(IReadOnlyDictionary<string, IReadOnlyList<string>> sources)
            {
                var byLine = new Dictionary<(string file, int line), string>();
                if (sources == null)
                    return new CommentMap(byLine);

                foreach (KeyValuePair<string, IReadOnlyList<string>> file in sources)
                {
                    string pending = null;
                    IReadOnlyList<string> lines = file.Value;
                    for (int i = 0; i < lines.Count; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0)
                            continue;
                        if (line.StartsWith("//", StringComparison.Ordinal))
                        {
                            pending = line.Substring(2).Trim();
                            continue;
                        }
                        if (DslGrammar.TryParseLabel(line, out _))
                        {
                            pending = null;
                            continue;
                        }
                        if (pending != null)
                        {
                            byLine[(file.Key, i + 1)] = pending;
                            pending = null;
                        }
                    }
                }
                return new CommentMap(byLine);
            }

            public string Take(SourceRef source)
            {
                (string file, int line) key = (source.File ?? string.Empty, source.Line);
                return _byLine.TryGetValue(key, out string comment) && _taken.Add(key) ? comment : null;
            }
        }
    }
}

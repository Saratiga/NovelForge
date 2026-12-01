using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NovelForge.Runtime
{
    /// <summary>
    /// Recursive-descent parser for the NovelForge DSL: source text to <see cref="ParsedScript"/>.
    ///
    /// The lexer already knows which lines are prose (narration "&gt; ..." and dialogue
    /// "Speaker: ...") and splits prose interpolations into InterpolationStart/End tokens;
    /// every other line is code, lexed into ordinary tokens. This parser groups tokens by line
    /// (a Newline is a statement separator) and builds the statement tree by keyword:
    /// label/jump/gosub/set/if-elseif-else-endif/while-endwhile/for-endfor/break/continue,
    /// choice options, function-endfunction, local/params, include, dialogue/narration and
    /// generic commands.
    ///
    /// Expressions are parsed by <see cref="ExpressionParser"/> from just the tokens of their
    /// line (newlines are trivia there). Parsing never evaluates anything: the evaluator is a
    /// separate task, so this class only builds the AST.
    /// </summary>
    public class DslParser
    {
        private static readonly string[] NoStops = Array.Empty<string>();
        private static readonly string[] IfBlockStops = { "elseif", "else", "endif" };
        private static readonly string[] ElseBlockStops = { "endif" };
        private static readonly string[] WhileBlockStops = { "endwhile" };
        private static readonly string[] ForBlockStops = { "endfor" };
        private static readonly string[] FunctionBlockStops = { "endfunction" };

        private readonly List<Line> _lines = new List<Line>();
        private readonly List<ReturnInfo> _returns = new List<ReturnInfo>();
        private readonly HashSet<string> _gosubTargets = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, FunctionDefinition> _functions =
            new Dictionary<string, FunctionDefinition>(StringComparer.Ordinal);
        private readonly List<IncludeStatement> _includes = new List<IncludeStatement>();

        private string _file;
        private bool _validateSemantics = true;

        // Editor tools that only need the statement structure (the branch graph, a linter that
        // reports these errors itself) can pass validateSemantics: false to skip the
        // cross-statement rules: 'return' must sit inside a function or a gosub target, and a
        // function body must be pure. Syntax errors are always thrown.
        public ParsedScript Parse(string source, string file = null, bool validateSemantics = true)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            _file = file;
            _validateSemantics = validateSemantics;
            _lines.Clear();
            _returns.Clear();
            _gosubTargets.Clear();
            _functions.Clear();
            _includes.Clear();

            List<Token> tokens = new DslLexer(source, file).Tokenize();
            SplitLines(tokens);

            int index = 0;
            var context = new BlockContext();
            List<Statement> statements = ParseBlock(ref index, context, NoStops);

            if (index < _lines.Count)
                throw Error(_lines[index], $"Unexpected '{_lines[index].First.Text}'.");

            // A plain 'return' is legal only inside a function or a label reached by 'gosub',
            // and 'return <value>' only inside a function. Gosub targets may be declared after
            // the return, so this is checked once the whole file is known.
            if (_validateSemantics)
                ValidateReturns();

            // Spec §3.9: an include belongs at the top of its file, before any label or other
            // statement. It is a compile-time directive, so it cannot sit inside a block either.
            ValidateIncludePlacement(statements);

            return new ParsedScript(statements, _functions, _includes);
        }

        private void ValidateIncludePlacement(IReadOnlyList<Statement> statements)
        {
            bool beforeAnyStatement = true;
            foreach (Statement statement in statements)
            {
                if (statement is IncludeStatement)
                {
                    if (!beforeAnyStatement)
                        throw new ParseException(statement.Source,
                            "'include' is only allowed at the top of a script, before any other statement.");
                    continue;
                }

                beforeAnyStatement = false;
                ValidateNoNestedInclude(statement);
            }
        }

        private void ValidateNoNestedInclude(Statement statement)
        {
            switch (statement)
            {
                case IfStatement conditional:
                    ValidateNoNestedIncludeIn(conditional.Then);
                    if (conditional.ElseIfs != null)
                    {
                        foreach ((IExpression _, IReadOnlyList<Statement> body) in conditional.ElseIfs)
                            ValidateNoNestedIncludeIn(body);
                    }
                    ValidateNoNestedIncludeIn(conditional.ElseBody);
                    break;
                case WhileStatement loop:
                    ValidateNoNestedIncludeIn(loop.Body);
                    break;
                case ForStatement loop:
                    ValidateNoNestedIncludeIn(loop.Body);
                    break;
            }
        }

        private void ValidateNoNestedIncludeIn(IReadOnlyList<Statement> statements)
        {
            if (statements == null)
                return;

            foreach (Statement statement in statements)
            {
                if (statement is IncludeStatement include)
                    throw new ParseException(include.Source,
                        "'include' cannot be inside a block; it is only allowed at the top of a script.");
                ValidateNoNestedInclude(statement);
            }
        }

        // --- Line handling ---------------------------------------------------------------------

        private void SplitLines(List<Token> tokens)
        {
            var current = new List<Token>();
            int number = 1;

            foreach (Token token in tokens)
            {
                if (token.Kind == TokenKind.Eof)
                    break;

                if (token.Kind == TokenKind.Newline)
                {
                    _lines.Add(new Line(number, current));
                    current = new List<Token>();
                    number = token.Line + 1;
                    continue;
                }

                if (current.Count == 0)
                    number = token.Line;
                current.Add(token);
            }

            if (current.Count > 0)
                _lines.Add(new Line(number, current));
        }

        private sealed class Line
        {
            public readonly int Number;
            public readonly List<Token> Tokens;

            public Line(int number, List<Token> tokens)
            {
                Number = number;
                Tokens = tokens;
            }

            public Token First => Tokens[0];
        }

        private sealed class BlockContext
        {
            // Current 'label' name, for the gosub-return rule; null at file scope before a label.
            public string Label;
            // Set while parsing a function body; plain returns (and valued returns) are legal there.
            public FunctionDefinition Function;
        }

        private sealed class ReturnInfo
        {
            public readonly ReturnStatement Statement;
            public readonly Line Line;
            public readonly bool InFunction;
            public readonly string Label;

            public ReturnInfo(ReturnStatement statement, Line line, bool inFunction, string label)
            {
                Statement = statement;
                Line = line;
                InFunction = inFunction;
                Label = label;
            }
        }

        // --- Blocks ----------------------------------------------------------------------------

        private List<Statement> ParseBlock(ref int index, BlockContext context, string[] stops)
        {
            var statements = new List<Statement>();

            while (index < _lines.Count)
            {
                Line line = _lines[index];
                if (line.Tokens.Count == 0)
                {
                    index++;
                    continue;
                }

                if (!IsDialogueLine(line) && !IsNarrationLine(line))
                {
                    string keyword = KeywordOf(line);
                    if (keyword != null && Array.IndexOf(stops, keyword) >= 0)
                        break;
                }

                Statement statement = ParseStatement(ref index, context);
                if (statement != null)
                    statements.Add(statement);
            }

            return statements;
        }

        private Statement ParseStatement(ref int index, BlockContext context)
        {
            Line line = _lines[index];

            // Prose lines are recognised before keywords: "alice: ..." starts a dialogue even
            // when a character is (unwisely) named like a keyword.
            if (IsNarrationLine(line))
                return ParseNarration(line, ref index);
            if (IsDialogueLine(line))
                return ParseDialogue(line, ref index);

            switch (KeywordOf(line))
            {
                case "label":
                    return ParseLabel(line, ref index, context);
                case "end":
                    return ParseEnd(line, ref index);
                case "jump":
                    return ParseJump(line, ref index, isGosub: false);
                case "gosub":
                    return ParseJump(line, ref index, isGosub: true);
                case "set":
                    return ParseSet(line, ref index);
                case "if":
                    return ParseIf(ref index, context);
                case "while":
                    return ParseWhile(ref index, context);
                case "for":
                    return ParseFor(ref index, context);
                case "break":
                    RequireNoArguments(line, "break");
                    index++;
                    return Located(new BreakStatement(), line);
                case "continue":
                    RequireNoArguments(line, "continue");
                    index++;
                    return Located(new ContinueStatement(), line);
                case "return":
                    return ParseReturn(line, ref index, context);
                case "choice":
                    return ParseChoice(ref index);
                case "function":
                    if (context.Function != null)
                        throw Error(line,
                            "'function' cannot be declared inside another function; functions must be pure.");
                    ParseFunction(ref index);
                    return null;   // a declaration, not an executable statement
                case "local":
                    return ParseNameList(line, ref index, isParams: false);
                case "params":
                    return ParseNameList(line, ref index, isParams: true);
                case "include":
                    return ParseInclude(line, ref index);
                case "elseif":
                case "else":
                case "endif":
                case "endwhile":
                case "endfor":
                case "endfunction":
                    throw Error(line, $"Unexpected '{KeywordOf(line)}' without a matching block opener.");
            }

            if (line.First.Kind == TokenKind.String)
                throw Error(line, "A choice option must appear inside a 'choice' block.");

            return ParseExpressionOrCommand(line, ref index);
        }

        private Statement ParseLabel(Line line, ref int index, BlockContext context)
        {
            if (line.Tokens.Count != 2 || line.Tokens[1].Kind != TokenKind.Identifier)
                throw Error(line, "'label' needs exactly one name, like 'label start'.");

            var statement = Located(new LabelStatement(line.Tokens[1].Text), line);
            context.Label = statement.Name;
            index++;
            return statement;
        }

        private Statement ParseEnd(Line line, ref int index)
        {
            if (line.Tokens.Count > 2 || (line.Tokens.Count == 2 && line.Tokens[1].Kind != TokenKind.Identifier))
                throw Error(line, "'end' takes at most one ending name, like 'end good'.");

            string ending = line.Tokens.Count == 2 ? line.Tokens[1].Text : null;
            index++;
            return Located(new EndStatement(ending), line);
        }

        private Statement ParseJump(Line line, ref int index, bool isGosub)
        {
            string keyword = isGosub ? "gosub" : "jump";
            if (line.Tokens.Count < 2 || line.Tokens[1].Kind != TokenKind.Identifier)
                throw Error(line, $"'{keyword}' needs a label name.");

            string label = line.Tokens[1].Text;
            var args = new List<IExpression>();

            if (line.Tokens.Count > 2)
            {
                if (!IsSymbol(line.Tokens[2], "("))
                    throw Error(line, $"Unexpected '{line.Tokens[2].Text}' after '{keyword} {label}'.");

                int close = FindClosing(line.Tokens, 2, "(", ")");
                if (close < 0)
                    throw Error(line, $"Unclosed argument list in '{keyword} {label}'.");
                if (close != line.Tokens.Count - 1)
                    throw Error(line, $"Unexpected '{line.Tokens[close + 1].Text}' after the argument list.");

                List<Token> inner = Slice(line.Tokens, 3, close);
                if (inner.Count > 0)
                {
                    foreach (List<Token> segment in SplitTopLevel(inner, ","))
                    {
                        if (segment.Count == 0)
                            throw Error(line, $"Empty argument in '{keyword} {label}'.");
                        args.Add(ParseExpression(segment, line));
                    }
                }
            }

            if (isGosub)
                _gosubTargets.Add(label);

            index++;
            return Located(new JumpStatement(label, isGosub, args), line);
        }

        private Statement ParseSet(Line line, ref int index)
        {
            int opIndex = FindAssignOperator(line.Tokens, 1);
            if (opIndex < 0)
                throw Error(line, "'set' needs an assignment, like 'set x = 1'.");

            AssignOp op = AssignOpAt(line, opIndex, out int opLength);
            LValue target = ParseLValue(Slice(line.Tokens, 1, opIndex), line);

            List<Token> valueTokens = Slice(line.Tokens, opIndex + opLength, line.Tokens.Count);
            if (valueTokens.Count == 0)
                throw Error(line, "'set' needs a value after the assignment operator.");

            IExpression value = ParseExpression(valueTokens, line);
            index++;
            return Located(new SetStatement(target, op, value), line);
        }

        private LValue ParseLValue(List<Token> tokens, Line line)
        {
            if (tokens.Count == 0 || tokens[0].Kind != TokenKind.Identifier)
                throw Error(line, "'set' needs a variable name.");

            var path = new List<object>();
            int i = 1;

            while (i < tokens.Count)
            {
                if (IsSymbol(tokens[i], "."))
                {
                    if (i + 1 >= tokens.Count || tokens[i + 1].Kind != TokenKind.Identifier)
                        throw Error(line, "Expected a member name after '.' in a 'set' target.");
                    path.Add(tokens[i + 1].Text);
                    i += 2;
                    continue;
                }

                if (IsSymbol(tokens[i], "["))
                {
                    int close = FindClosing(tokens, i, "[", "]");
                    if (close < 0)
                        throw Error(line, "Unclosed '[' in a 'set' target.");

                    IExpression indexExpression = ParseExpression(Slice(tokens, i + 1, close), line);
                    if (!(indexExpression is LiteralExpression literal))
                        throw Error(line, "'set' target indexes must be literals (a whole number or a string).");
                    if (literal.Value is string key)
                        path.Add(key);
                    else if (literal.Value is double number && !double.IsNaN(number) && !double.IsInfinity(number)
                             && number == Math.Floor(number))
                        path.Add((int)number);
                    else
                        throw Error(line, "'set' target indexes must be a whole number or a string literal.");

                    i = close + 1;
                    continue;
                }

                throw Error(line, $"Unexpected '{tokens[i].Text}' in a 'set' target.");
            }

            return new LValue(tokens[0].Text, path);
        }

        private Statement ParseIf(ref int index, BlockContext context)
        {
            Line line = _lines[index];
            List<Token> conditionTokens = Slice(line.Tokens, 1, line.Tokens.Count);
            if (conditionTokens.Count == 0)
                throw Error(line, "'if' needs a condition.");
            IExpression condition = ParseExpression(conditionTokens, line);

            index++;
            List<Statement> then = ParseBlock(ref index, context, IfBlockStops);

            var elseIfs = new List<(IExpression, IReadOnlyList<Statement>)>();
            var elseIfSources = new List<SourceRef>();
            while (index < _lines.Count && IsKeyword(_lines[index], "elseif"))
            {
                Line elseIfLine = _lines[index];
                elseIfSources.Add(SourceOf(elseIfLine));
                List<Token> elseIfConditionTokens = Slice(elseIfLine.Tokens, 1, elseIfLine.Tokens.Count);
                if (elseIfConditionTokens.Count == 0)
                    throw Error(elseIfLine, "'elseif' needs a condition.");
                IExpression elseIfCondition = ParseExpression(elseIfConditionTokens, elseIfLine);

                index++;
                List<Statement> body = ParseBlock(ref index, context, IfBlockStops);
                elseIfs.Add((elseIfCondition, body));
            }

            var elseBody = new List<Statement>();
            SourceRef elseSource = default;
            if (index < _lines.Count && IsKeyword(_lines[index], "else"))
            {
                elseSource = SourceOf(_lines[index]);
                index++;
                elseBody = ParseBlock(ref index, context, ElseBlockStops);
            }

            SourceRef endSource = index < _lines.Count ? SourceOf(_lines[index]) : default;
            ExpectKeyword(ref index, "endif", line, "if");
            index++;
            return Located(new IfStatement(condition, then, elseIfs, elseBody)
            {
                ElseIfSources = elseIfSources,
                ElseSource = elseSource,
                EndSource = endSource,
            }, line);
        }

        private Statement ParseWhile(ref int index, BlockContext context)
        {
            Line line = _lines[index];
            List<Token> conditionTokens = Slice(line.Tokens, 1, line.Tokens.Count);
            if (conditionTokens.Count == 0)
                throw Error(line, "'while' needs a condition.");
            IExpression condition = ParseExpression(conditionTokens, line);

            index++;
            List<Statement> body = ParseBlock(ref index, context, WhileBlockStops);
            SourceRef endSource = index < _lines.Count ? SourceOf(_lines[index]) : default;
            ExpectKeyword(ref index, "endwhile", line, "while");
            index++;
            return Located(new WhileStatement(condition, body) { EndSource = endSource }, line);
        }

        private Statement ParseFor(ref int index, BlockContext context)
        {
            Line line = _lines[index];
            if (line.Tokens.Count < 4 || line.Tokens[1].Kind != TokenKind.Identifier
                || !IsKeywordText(line.Tokens[2], "in"))
                throw Error(line, "'for' needs 'for <name> in <expression>'.");

            string variable = line.Tokens[1].Text;
            IExpression iterable = ParseExpression(Slice(line.Tokens, 3, line.Tokens.Count), line);

            index++;
            List<Statement> body = ParseBlock(ref index, context, ForBlockStops);
            SourceRef endSource = index < _lines.Count ? SourceOf(_lines[index]) : default;
            ExpectKeyword(ref index, "endfor", line, "for");
            index++;
            return Located(new ForStatement(variable, iterable, body) { EndSource = endSource }, line);
        }

        private Statement ParseReturn(Line line, ref int index, BlockContext context)
        {
            IExpression value = null;
            if (line.Tokens.Count > 1)
                value = ParseExpression(Slice(line.Tokens, 1, line.Tokens.Count), line);

            var statement = Located(new ReturnStatement(value), line);
            _returns.Add(new ReturnInfo(statement, line, context.Function != null, context.Label));
            index++;
            return statement;
        }

        private Statement ParseChoice(ref int index)
        {
            Line line = _lines[index];
            index++;

            var options = new List<ChoiceOptionStatement>();
            while (index < _lines.Count)
            {
                Line optionLine = _lines[index];
                if (optionLine.Tokens.Count == 0)
                {
                    index++;
                    continue;
                }
                if (optionLine.First.Kind != TokenKind.String)
                    break;

                options.Add(ParseChoiceOption(optionLine));
                index++;
            }

            if (options.Count == 0)
                throw Error(line, "'choice' has no options.");

            return Located(new ChoiceStatement(options), line);
        }

        private ChoiceOptionStatement ParseChoiceOption(Line line)
        {
            List<Token> tokens = line.Tokens;
            TextTemplate text = BuildStringTemplate(tokens[0], line);

            int arrow = FindSymbol(tokens, "->", 1);
            if (arrow < 0)
                throw Error(line, "A choice option needs '-> label'.");

            int i = 1;
            string lineId = null;
            if (i + 1 < arrow && IsSymbol(tokens[i], "@"))
            {
                if (tokens[i + 1].Kind != TokenKind.Identifier)
                    throw Error(line, "Expected an id after '@' in a choice option.");
                lineId = tokens[i + 1].Text;
                i += 2;
            }

            // Also accept the id just before the arrow, so both "text" @id if c -> x and
            // "text" if c @id -> x parse.
            int conditionEnd = arrow;
            if (conditionEnd - 2 >= i && IsSymbol(tokens[conditionEnd - 2], "@")
                && tokens[conditionEnd - 1].Kind == TokenKind.Identifier)
            {
                if (lineId != null)
                    throw Error(line, "A choice option has more than one '@id'.");
                lineId = tokens[conditionEnd - 1].Text;
                conditionEnd -= 2;
            }

            IExpression condition = null;
            if (i < conditionEnd)
            {
                if (!IsKeywordText(tokens[i], "if"))
                    throw Error(line, $"Unexpected '{tokens[i].Text}' in a choice option.");

                List<Token> conditionTokens = Slice(tokens, i + 1, conditionEnd);
                if (conditionTokens.Count == 0)
                    throw Error(line, "'if' needs a condition in a choice option.");
                condition = ParseExpression(conditionTokens, line);
            }

            int target = arrow + 1;
            if (target >= tokens.Count || tokens[target].Kind != TokenKind.Identifier)
                throw Error(line, "A choice option needs a target label after '->'.");

            string targetLabel = tokens[target].Text;
            target++;
            if (target != tokens.Count)
                throw Error(line, $"Unexpected '{tokens[target].Text}' after the choice option target.");

            return new ChoiceOptionStatement(text, lineId, condition, targetLabel) { Source = SourceOf(line) };
        }

        private void ParseFunction(ref int index)
        {
            Line line = _lines[index];
            List<Token> tokens = line.Tokens;

            if (tokens.Count < 4 || tokens[1].Kind != TokenKind.Identifier || !IsSymbol(tokens[2], "("))
                throw Error(line, "'function' needs a name and a parameter list, like 'function f(a, b)'.");

            string name = tokens[1].Text;
            if (_functions.ContainsKey(name))
                throw Error(line, $"Duplicate function '{name}'.");

            var parameters = new List<string>();
            int i = 3;
            if (!IsSymbol(tokens[i], ")"))
            {
                while (true)
                {
                    if (i >= tokens.Count || tokens[i].Kind != TokenKind.Identifier)
                        throw Error(line, "Expected a parameter name in the function parameter list.");
                    parameters.Add(tokens[i].Text);
                    i++;
                    if (i < tokens.Count && IsSymbol(tokens[i], ","))
                    {
                        i++;
                        continue;
                    }
                    break;
                }
            }

            if (i >= tokens.Count || !IsSymbol(tokens[i], ")"))
                throw Error(line, "Expected ')' to close the function parameter list.");
            i++;
            if (i != tokens.Count)
                throw Error(line, $"Unexpected '{tokens[i].Text}' after the function parameter list.");

            var definition = new FunctionDefinition
            {
                Name = name,
                Params = parameters,
                Source = SourceOf(line),
            };

            index++;
            var bodyContext = new BlockContext { Function = definition };
            List<Statement> body = ParseBlock(ref index, bodyContext, FunctionBlockStops);
            ExpectKeyword(ref index, "endfunction", line, $"function {name}");
            index++;

            definition.Body = body;
            ValidateFunctionBody(definition);
            _functions.Add(name, definition);
        }

        // --- Function purity -------------------------------------------------------------------

        // A function is called synchronously from an expression, so it must not need the runtime:
        // no prose, no choice, no jumps, no commands, no include. Checking the body once at parse
        // time keeps ScriptFunctionEvaluator (and its call sites) simple.
        private void ValidateFunctionBody(FunctionDefinition definition)
        {
            if (_validateSemantics)
                ValidatePureStatements(definition.Body, definition);
        }

        private void ValidatePureStatements(IReadOnlyList<Statement> statements, FunctionDefinition definition)
        {
            if (statements == null)
                return;

            foreach (Statement statement in statements)
                ValidatePureStatement(statement, definition);
        }

        private void ValidatePureStatement(Statement statement, FunctionDefinition definition)
        {
            switch (statement)
            {
                case null:
                    return;

                // The allowed statements: everything an expression evaluator can run by itself.
                case SetStatement _:
                case ExprStatement _:
                case LocalStatement _:
                case BreakStatement _:
                case ContinueStatement _:
                case ReturnStatement _:
                    return;

                case IfStatement conditional:
                    ValidatePureStatements(conditional.Then, definition);
                    if (conditional.ElseIfs != null)
                    {
                        foreach ((IExpression _, IReadOnlyList<Statement> body) branch in conditional.ElseIfs)
                            ValidatePureStatements(branch.body, definition);
                    }
                    ValidatePureStatements(conditional.ElseBody, definition);
                    return;

                case WhileStatement loop:
                    ValidatePureStatements(loop.Body, definition);
                    return;

                case ForStatement loop:
                    ValidatePureStatements(loop.Body, definition);
                    return;

                case SayStatement _:
                    throw ImpureFunction(statement, definition, "dialogue or narration");
                case ChoiceStatement _:
                    throw ImpureFunction(statement, definition, "'choice'");
                case JumpStatement jump:
                    throw ImpureFunction(statement, definition, jump.IsGosub ? "'gosub'" : "'jump'");
                case EndStatement _:
                    throw ImpureFunction(statement, definition, "'end'");
                case IncludeStatement _:
                    throw ImpureFunction(statement, definition, "'include'");
                case CommandStatement command:
                    throw ImpureFunction(statement, definition, $"the '{command.Name}' command");
                case LabelStatement _:
                    throw ImpureFunction(statement, definition, "'label'");
                case ParamsStatement _:
                    throw ImpureFunction(statement, definition,
                        "'params' (a function declares its parameters in the 'function' header)");

                default:
                    throw ImpureFunction(statement, definition, statement.GetType().Name);
            }
        }

        private static ParseException ImpureFunction(
            Statement statement, FunctionDefinition definition, string what)
        {
            SourceRef source = statement.Source.Line > 0 ? statement.Source : definition.Source;
            return new ParseException(source,
                $"Function '{definition.Name}' cannot contain {what}; a function body must be pure.");
        }

        private Statement ParseNameList(Line line, ref int index, bool isParams)
        {
            string keyword = isParams ? "params" : "local";
            var names = new List<string>();

            for (int i = 1; i < line.Tokens.Count; i++)
            {
                if ((i - 1) % 2 == 0)
                {
                    if (line.Tokens[i].Kind != TokenKind.Identifier)
                        throw Error(line, $"'{keyword}' expects a comma-separated list of names.");
                    names.Add(line.Tokens[i].Text);
                }
                else if (!IsSymbol(line.Tokens[i], ","))
                {
                    throw Error(line, $"'{keyword}' expects a comma-separated list of names.");
                }
            }

            if (names.Count == 0)
                throw Error(line, $"'{keyword}' needs at least one name.");

            index++;
            Statement statement = isParams ? (Statement)new ParamsStatement(names) : new LocalStatement(names);
            return Located(statement, line);
        }

        private Statement ParseInclude(Line line, ref int index)
        {
            if (line.Tokens.Count != 2 || line.Tokens[1].Kind != TokenKind.String)
                throw Error(line, "'include' needs exactly one quoted path.");

            string path = UnescapeQuoted(line.Tokens[1].Text);
            var statement = Located(new IncludeStatement(path), line);
            _includes.Add(statement);
            index++;
            return statement;
        }

        // --- Prose (dialogue and narration) ----------------------------------------------------

        private Statement ParseDialogue(Line line, ref int index)
        {
            string characterId = line.First.Text;
            ProseText prose = AnalyzeProse(Slice(line.Tokens, 2, line.Tokens.Count), allowEmotion: true,
                allowPosition: true);

            if (prose.TextTokens.Count == 0)
                throw Error(line, "Dialogue line has no text.");

            TextTemplate text = BuildProseTemplate(prose.TextTokens, line);
            index++;
            return Located(new SayStatement(characterId, text, prose.Emotion, prose.Placement, prose.Id), line);
        }

        private Statement ParseNarration(Line line, ref int index)
        {
            ProseText prose = AnalyzeProse(Slice(line.Tokens, 1, line.Tokens.Count), allowEmotion: false,
                allowPosition: false);

            if (prose.TextTokens.Count == 0)
                throw Error(line, "Narration line '>' has no text.");

            TextTemplate text = BuildProseTemplate(prose.TextTokens, line);
            index++;
            return Located(new SayStatement(null, text, null, null, prose.Id), line);
        }

        private sealed class ProseText
        {
            public List<Token> TextTokens;
            public string Emotion;
            public ActorPlacement Placement;
            public string Id;
        }

        // Strips trailing tags from the prose. Ruling: '#emotion', the position word 'left/right/center'
        // and the transform pairs 'at/y/scale/z <number>' are recognised only as trailing
        // whitespace-delimited tokens; an escaped token ('\#', '\left', '\at') stays literal text.
        // Narration accepts only an '@id' tag.
        private static ProseText AnalyzeProse(List<Token> tokens, bool allowEmotion, bool allowPosition)
        {
            var result = new ProseText { TextTokens = new List<Token>(tokens) };

            while (result.TextTokens.Count > 0)
            {
                int last = result.TextTokens.Count - 1;
                Token token = result.TextTokens[last];

                if (token.Kind == TokenKind.Symbol && token.Text == "@" && last >= 1
                    && result.TextTokens[last - 1].Kind == TokenKind.Identifier
                    && !result.TextTokens[last - 1].Escaped && result.Id == null)
                {
                    result.Id = result.TextTokens[last - 1].Text;
                    result.TextTokens.RemoveRange(last - 1, 2);
                    continue;
                }

                // A transform pair '<at|y|scale|z> <number>', consumed from the end; the rightmost
                // tag for a field wins, an earlier duplicate stays text.
                if (allowPosition && token.Kind == TokenKind.Number && last >= 1
                    && result.TextTokens[last - 1].Kind == TokenKind.Identifier && !result.TextTokens[last - 1].Escaped)
                {
                    string keyword = result.TextTokens[last - 1].Text;
                    if (keyword == "at" || keyword == "y" || keyword == "scale" || keyword == "z")
                    {
                        float value = float.Parse(token.Text, NumberStyles.Float, CultureInfo.InvariantCulture);
                        result.Placement ??= new ActorPlacement();
                        bool consumed = true;
                        switch (keyword)
                        {
                            case "at" when result.Placement.X == null: result.Placement.X = value; break;
                            case "y" when result.Placement.Y == null: result.Placement.Y = value; break;
                            case "scale" when result.Placement.Scale == null: result.Placement.Scale = value; break;
                            case "z" when result.Placement.Z == null: result.Placement.Z = (int)Math.Round(value); break;
                            default: consumed = false; break;
                        }
                        if (!consumed)
                            break;
                        result.TextTokens.RemoveRange(last - 1, 2);
                        continue;
                    }
                }

                if (token.Kind != TokenKind.Identifier || token.Escaped)
                    break;

                string text = token.Text;

                if (text.Length > 1 && text[0] == '@' && result.Id == null && IsIdentifierText(text.Substring(1)))
                {
                    result.Id = text.Substring(1);
                    result.TextTokens.RemoveAt(last);
                    continue;
                }

                if (allowEmotion && text.Length > 1 && text[0] == '#' && result.Emotion == null
                    && IsIdentifierText(text.Substring(1)))
                {
                    result.Emotion = text.Substring(1);
                    result.TextTokens.RemoveAt(last);
                    continue;
                }

                if (allowPosition && IsPosition(text) && (result.Placement == null || result.Placement.X == null))
                {
                    result.Placement ??= new ActorPlacement();
                    result.Placement.X = ActorPlacement.PresetX(text);
                    result.TextTokens.RemoveAt(last);
                    continue;
                }

                break;
            }

            return result;
        }

        // Rebuilds prose from tokens. The lexer keeps every token's raw source slice and its
        // 1-based column, so the gaps between tokens give back the exact spacing.
        private TextTemplate BuildProseTemplate(List<Token> tokens, Line line)
        {
            var parts = new List<object>();
            var literal = new StringBuilder();
            var source = new StringBuilder();
            Token previous = default;
            bool hasPrevious = false;

            for (int i = 0; i < tokens.Count; i++)
            {
                Token token = tokens[i];

                if (hasPrevious && token.Kind != TokenKind.InterpolationEnd)
                {
                    AppendGap(literal, token, previous);
                    AppendGap(source, token, previous);
                }

                if (token.Kind == TokenKind.InterpolationStart)
                {
                    FlushLiteral(parts, literal);

                    int end = FindInterpolationEnd(tokens, i + 1, line);
                    List<Token> expressionTokens = Slice(tokens, i + 1, end);
                    if (expressionTokens.Count == 0)
                        throw Error(line, "Empty '{}' interpolation.");
                    parts.Add(ParseExpression(expressionTokens, line));
                    source.Append('{').Append(RawText(tokens, i + 1, end)).Append('}');

                    previous = tokens[end];
                    hasPrevious = true;
                    i = end;
                    continue;
                }

                if (token.Kind == TokenKind.EffectStart || token.Kind == TokenKind.EffectEnd)
                {
                    FlushLiteral(parts, literal);
                    bool isOpen = token.Kind == TokenKind.EffectStart;
                    parts.Add(new TextEffectMarker(TextEffectSyntax.MarkerName(token.Text), isOpen));
                    source.Append(token.Text);
                    previous = token;
                    hasPrevious = true;
                    continue;
                }

                string text = UnescapeToken(token);
                literal.Append(text);
                source.Append(text);
                previous = token;
                hasPrevious = true;
            }

            FlushLiteral(parts, literal);
            TrimTemplate(parts);
            return new TextTemplate(parts, source.ToString().Trim());
        }

        // The source text of the tokens in [start, end): raw token slices with their spacing.
        private static string RawText(List<Token> tokens, int start, int end)
        {
            var text = new StringBuilder();
            for (int i = start; i < end; i++)
            {
                if (i > start)
                {
                    int gap = tokens[i].Column - (tokens[i - 1].Column + tokens[i - 1].Text.Length);
                    if (gap > 0)
                        text.Append(' ', gap);
                }
                text.Append(tokens[i].Text);
            }
            return text.ToString();
        }

        private int FindInterpolationEnd(List<Token> tokens, int start, Line line)
        {
            for (int i = start; i < tokens.Count; i++)
            {
                if (tokens[i].Kind == TokenKind.InterpolationEnd)
                    return i;
            }
            throw Error(line, "Unterminated '{' interpolation.");
        }

        private static void AppendGap(StringBuilder literal, Token token, Token previous)
        {
            int gap = token.Column - (previous.Column + previous.Text.Length);
            if (gap > 0)
                literal.Append(' ', gap);
        }

        private static void FlushLiteral(List<object> parts, StringBuilder literal)
        {
            if (literal.Length == 0)
                return;
            parts.Add(literal.ToString());
            literal.Clear();
        }

        private static void TrimTemplate(List<object> parts)
        {
            if (parts.Count > 0 && parts[0] is string first)
            {
                string trimmed = first.TrimStart();
                if (trimmed.Length == 0)
                    parts.RemoveAt(0);
                else
                    parts[0] = trimmed;
            }

            if (parts.Count > 0 && parts[parts.Count - 1] is string last)
            {
                string trimmed = last.TrimEnd();
                if (trimmed.Length == 0)
                    parts.RemoveAt(parts.Count - 1);
                else
                    parts[parts.Count - 1] = trimmed;
            }
        }

        // Resolves the escapes the lexer marks: \#, \@, \{, \left, \right, \center and the transform
        // keywords \at, \y, \scale, \z. Unknown escapes keep their backslash, matching the
        // expression parser's string rule.
        private static string UnescapeToken(Token token)
        {
            string text = token.Text;
            if (text.IndexOf('\\') < 0)
                return text;

            var result = new StringBuilder(text.Length);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '\\' && i + 1 < text.Length)
                {
                    if (MatchesAt(text, i + 1, "left"))
                    {
                        result.Append("left");
                        i += 5;
                        continue;
                    }
                    if (MatchesAt(text, i + 1, "right"))
                    {
                        result.Append("right");
                        i += 6;
                        continue;
                    }
                    if (MatchesAt(text, i + 1, "center"))
                    {
                        result.Append("center");
                        i += 7;
                        continue;
                    }
                    if (MatchesAt(text, i + 1, "scale"))
                    {
                        result.Append("scale");
                        i += 6;
                        continue;
                    }
                    if (MatchesAt(text, i + 1, "at"))
                    {
                        result.Append("at");
                        i += 3;
                        continue;
                    }
                    if (MatchesAt(text, i + 1, "y"))
                    {
                        result.Append("y");
                        i += 2;
                        continue;
                    }
                    if (MatchesAt(text, i + 1, "z"))
                    {
                        result.Append("z");
                        i += 2;
                        continue;
                    }

                    char next = text[i + 1];
                    if (next == '#' || next == '@' || next == '{')
                    {
                        result.Append(next);
                        i += 2;
                        continue;
                    }
                }

                result.Append(c);
                i++;
            }

            return result.ToString();
        }

        // --- String templates (choice options, include paths) ----------------------------------

        // The lexer keeps a quoted string as one raw token, so '{...}' inside it is not split.
        // Scan the body for interpolations, respecting \\ escapes and quoted strings nested in
        // an interpolation's expression.
        private TextTemplate BuildStringTemplate(Token stringToken, Line line)
        {
            string quoted = stringToken.Text;
            int end = quoted.Length - 1;   // index of the closing quote

            var parts = new List<object>();
            var literal = new StringBuilder();
            var source = new StringBuilder();
            int i = 1;

            while (i < end)
            {
                char c = quoted[i];

                if (c == '\\' && i + 1 < end)
                {
                    int before = literal.Length;
                    AppendStringEscape(literal, quoted, ref i);
                    source.Append(literal.ToString(before, literal.Length - before));
                    continue;
                }

                if (c == '{')
                {
                    int close = FindClosingBrace(quoted, i, end, line);
                    FlushLiteral(parts, literal);

                    string inner = quoted.Substring(i + 1, close - i - 1);
                    if (inner.Trim().Length == 0)
                        throw Error(line, "Empty '{}' interpolation.");

                    parts.Add(ParseInterpolatedExpression(inner, line));
                    source.Append('{').Append(inner).Append('}');
                    i = close + 1;
                    continue;
                }

                literal.Append(c);
                source.Append(c);
                i++;
            }

            FlushLiteral(parts, literal);
            return new TextTemplate(parts, source.ToString());
        }

        private IExpression ParseInterpolatedExpression(string inner, Line line)
        {
            try
            {
                List<Token> tokens = new DslLexer(inner, _file).Tokenize();
                var expressionTokens = new List<Token>();
                foreach (Token token in tokens)
                {
                    if (token.Kind != TokenKind.Newline && token.Kind != TokenKind.Eof)
                        expressionTokens.Add(token);
                }

                if (expressionTokens.Count == 0)
                    throw Error(line, "Empty '{}' interpolation.");

                return ParseExpression(expressionTokens, line);
            }
            catch (ParseException e)
            {
                throw new ParseException(SourceOf(line), e.Reason);
            }
        }

        private static void AppendStringEscape(StringBuilder literal, string text, ref int i)
        {
            char next = text[i + 1];
            switch (next)
            {
                case 'n':
                    literal.Append('\n');
                    i += 2;
                    return;
                case 't':
                    literal.Append('\t');
                    i += 2;
                    return;
                case '"':
                    literal.Append('"');
                    i += 2;
                    return;
                case '\\':
                    literal.Append('\\');
                    i += 2;
                    return;
                case '{':
                    literal.Append('{');
                    i += 2;
                    return;
                case '#':
                    literal.Append('#');
                    i += 2;
                    return;
                case '@':
                    literal.Append('@');
                    i += 2;
                    return;
            }

            if (MatchesAt(text, i + 1, "left"))
            {
                literal.Append("left");
                i += 5;
                return;
            }
            if (MatchesAt(text, i + 1, "right"))
            {
                literal.Append("right");
                i += 6;
                return;
            }
            if (MatchesAt(text, i + 1, "center"))
            {
                literal.Append("center");
                i += 7;
                return;
            }

            literal.Append('\\').Append(next);
            i += 2;
        }

        private int FindClosingBrace(string text, int openIndex, int endExclusive, Line line)
        {
            int depth = 0;
            bool inString = false;

            for (int i = openIndex; i < endExclusive; i++)
            {
                char c = text[i];

                if (c == '\\')
                {
                    i++;   // skip the escaped character, whatever it is
                    continue;
                }
                if (c == '"')
                {
                    inString = !inString;
                    continue;
                }
                if (inString)
                    continue;

                if (c == '{')
                    depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0)
                        return i;
                }
            }

            throw Error(line, "Unterminated '{' interpolation in a string.");
        }

        private static string UnescapeQuoted(string quoted)
        {
            var literal = new StringBuilder(quoted.Length);
            int end = quoted.Length - 1;
            int i = 1;
            while (i < end)
            {
                if (quoted[i] == '\\' && i + 1 < end)
                    AppendStringEscape(literal, quoted, ref i);
                else
                    literal.Append(quoted[i++]);
            }
            return literal.ToString();
        }

        // --- Expressions and commands ----------------------------------------------------------

        private IExpression ParseExpression(List<Token> tokens, Line line)
        {
            try
            {
                return new ExpressionParser().Parse(tokens);
            }
            catch (ParseException e)
            {
                throw new ParseException(SourceOf(line), e.Reason);
            }
        }

        private Statement ParseExpressionOrCommand(Line line, ref int index)
        {
            // "name(args)" is a call statement (a function invoked for its effect); anything
            // else on an unrecognised line is a generic command whose arguments stay raw.
            if (line.First.Kind == TokenKind.Identifier && line.Tokens.Count > 1
                && FindSymbol(line.Tokens, "(", 1) >= 0)
            {
                IExpression expression = null;
                try
                {
                    expression = new ExpressionParser().Parse(line.Tokens);
                }
                catch (ParseException)
                {
                    expression = null;
                }

                if (expression is CallExpression)
                {
                    index++;
                    return Located(new ExprStatement(expression), line);
                }
            }

            string name = line.First.Text;
            string rawArgs = ReconstructRaw(line.Tokens, 1);
            index++;
            return Located(new CommandStatement(name, rawArgs), line);
        }

        private static string ReconstructRaw(List<Token> tokens, int start)
        {
            var result = new StringBuilder();
            for (int i = start; i < tokens.Count; i++)
            {
                if (i > start)
                {
                    Token previous = tokens[i - 1];
                    int gap = tokens[i].Column - (previous.Column + previous.Text.Length);
                    if (gap > 0)
                        result.Append(' ', gap);
                }
                result.Append(tokens[i].Text);
            }
            return result.ToString();
        }

        // --- Return validation -----------------------------------------------------------------

        private void ValidateReturns()
        {
            foreach (ReturnInfo info in _returns)
            {
                bool inGosubLabel = info.Label != null && _gosubTargets.Contains(info.Label);

                if (!info.InFunction && !inGosubLabel)
                    throw Error(info.Line, "'return' is only allowed inside a 'function' or a 'gosub' target label.");

                if (!info.InFunction && info.Statement.Value != null)
                    throw Error(info.Line, "'return <value>' is only allowed inside a 'function'.");
            }
        }

        // --- Tokens ----------------------------------------------------------------------------

        private static string KeywordOf(Line line)
        {
            Token first = line.First;
            return first.Kind == TokenKind.Identifier && !first.Escaped ? first.Text : null;
        }

        private static bool IsKeyword(Line line, string keyword)
        {
            if (line.Tokens.Count == 0)
                return false;
            return IsKeywordText(line.First, keyword);
        }

        private static bool IsKeywordText(Token token, string keyword) =>
            token.Kind == TokenKind.Identifier && !token.Escaped && token.Text == keyword;

        private static bool IsDialogueLine(Line line) =>
            line.Tokens.Count >= 2
            && line.First.Kind == TokenKind.Identifier
            && IsSymbol(line.Tokens[1], ":");

        private static bool IsNarrationLine(Line line) => IsSymbol(line.First, ">");

        private static bool IsSymbol(Token token, string symbol) =>
            token.Kind == TokenKind.Symbol && token.Text == symbol;

        private static int FindAssignOperator(List<Token> tokens, int start)
        {
            for (int i = start; i < tokens.Count; i++)
            {
                if (tokens[i].Kind != TokenKind.Symbol)
                    continue;

                string text = tokens[i].Text;
                if (text == "=")
                    return i;
                if ((text == "+" || text == "-" || text == "*" || text == "/" || text == "%")
                    && i + 1 < tokens.Count && IsSymbol(tokens[i + 1], "="))
                    return i;
            }
            return -1;
        }

        private AssignOp AssignOpAt(Line line, int index, out int length)
        {
            string text = line.Tokens[index].Text;
            if (text == "=")
            {
                length = 1;
                return AssignOp.Assign;
            }

            length = 2;
            switch (text)
            {
                case "+": return AssignOp.Add;
                case "-": return AssignOp.Subtract;
                case "*": return AssignOp.Multiply;
                case "/": return AssignOp.Divide;
                case "%": return AssignOp.Modulo;
                default:
                    throw Error(line, $"Unknown assignment operator '{text}'.");
            }
        }

        private static int FindSymbol(List<Token> tokens, string symbol, int start)
        {
            for (int i = start; i < tokens.Count; i++)
            {
                if (IsSymbol(tokens[i], symbol))
                    return i;
            }
            return -1;
        }

        // Returns the index of the symbol that closes the one at 'open', or -1.
        private static int FindClosing(List<Token> tokens, int open, string opening, string closing)
        {
            int depth = 0;
            for (int i = open; i < tokens.Count; i++)
            {
                if (IsSymbol(tokens[i], opening))
                    depth++;
                else if (IsSymbol(tokens[i], closing))
                {
                    depth--;
                    if (depth == 0)
                        return i;
                }
            }
            return -1;
        }

        private static List<Token> Slice(List<Token> tokens, int start, int end)
        {
            if (start >= end)
                return new List<Token>();
            return tokens.GetRange(start, end - start);
        }

        // Splits a token list on a top-level separator (commas inside (), [] and {} stay put).
        private static List<List<Token>> SplitTopLevel(List<Token> tokens, string separator)
        {
            var result = new List<List<Token>>();
            var current = new List<Token>();
            int depth = 0;

            foreach (Token token in tokens)
            {
                if (token.Kind == TokenKind.Symbol)
                {
                    if (token.Text == "(" || token.Text == "[" || token.Text == "{")
                        depth++;
                    else if (token.Text == ")" || token.Text == "]" || token.Text == "}")
                        depth--;
                    else if (depth == 0 && token.Text == separator)
                    {
                        result.Add(current);
                        current = new List<Token>();
                        continue;
                    }
                }
                current.Add(token);
            }

            result.Add(current);
            return result;
        }

        private static bool IsIdentifierText(string text)
        {
            if (string.IsNullOrEmpty(text) || !IsIdentifierStart(text[0]))
                return false;
            for (int i = 1; i < text.Length; i++)
            {
                if (!IsIdentifierPart(text[i]))
                    return false;
            }
            return true;
        }

        private static bool IsPosition(string text) =>
            text == "left" || text == "right" || text == "center";

        private static bool IsIdentifierStart(char c) =>
            (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';

        private static bool IsIdentifierPart(char c) => IsIdentifierStart(c) || (c >= '0' && c <= '9');

        private static bool MatchesAt(string text, int index, string word)
        {
            if (index < 0 || index + word.Length > text.Length)
                return false;
            return string.CompareOrdinal(text, index, word, 0, word.Length) == 0;
        }

        private void RequireNoArguments(Line line, string keyword)
        {
            if (line.Tokens.Count != 1)
                throw Error(line, $"'{keyword}' takes no arguments.");
        }

        private void ExpectKeyword(ref int index, string keyword, Line opener, string blockName)
        {
            if (index >= _lines.Count)
                throw Error(opener, $"Unclosed '{blockName}' block - missing '{keyword}'.");

            if (!IsKeyword(_lines[index], keyword))
                throw Error(_lines[index], $"Expected '{keyword}' to close the '{blockName}' block.");
        }

        private T Located<T>(T statement, Line line) where T : Statement
        {
            statement.Source = SourceOf(line);
            return statement;
        }

        private SourceRef SourceOf(Line line) =>
            new SourceRef { File = _file, Line = line.Number, Column = line.First.Column };

        private ParseException Error(Line line, string message) => new ParseException(SourceOf(line), message);
    }
}

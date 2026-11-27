using System;
using System.Collections.Generic;
using NovelForge.Runtime;

namespace NovelForge.Editor
{
    public readonly struct ChoiceOption
    {
        public string Text { get; }
        public string ExplicitId { get; }
        public string TargetLabel { get; }

        // The option's condition as it was written (the part after 'if'), or null. The port UI
        // only edits Text/TargetLabel; the formatter writes the condition back so a graph edit
        // cannot silently turn a conditional option into an unconditional one.
        public string ConditionSource { get; }

        public ChoiceOption(string text, string explicitId, string targetLabel)
            : this(text, explicitId, targetLabel, null)
        {
        }

        public ChoiceOption(string text, string explicitId, string targetLabel, string conditionSource)
        {
            Text = text;
            ExplicitId = explicitId;
            TargetLabel = targetLabel;
            ConditionSource = conditionSource;
        }
    }

    public class GraphNode
    {
        public string LabelName { get; }
        public string Body { get; }
        public IReadOnlyList<ChoiceOption> Choices { get; }
        public string TrailingJumpTarget { get; }
        public bool TrailingIsGosub { get; }
        public bool EndsInReturn { get; }
        public string LeadingComment { get; }

        // The trailing statement's exact source line, when it carries details the structured
        // fields cannot reproduce ('gosub helper("x")' has the target 'helper' plus arguments).
        // The formatter writes it verbatim so a graph edit preserves the arguments.
        public string TrailingSource { get; }

        private readonly IReadOnlyList<string> _referencedLabels;

        public GraphNode(string labelName, string body, IReadOnlyList<ChoiceOption> choices,
            string trailingJumpTarget, bool trailingIsGosub, bool endsInReturn, string leadingComment,
            string trailingSource = null, IReadOnlyList<string> referencedLabels = null)
        {
            LabelName = labelName;
            Body = body;
            Choices = choices;
            TrailingJumpTarget = trailingJumpTarget;
            TrailingIsGosub = trailingIsGosub;
            EndsInReturn = endsInReturn;
            LeadingComment = leadingComment;
            TrailingSource = trailingSource;
            _referencedLabels = referencedLabels;
        }

        // A block whose last content line is 'end <name>' finishes the story and falls through to nothing.
        public bool EndsInEnd
        {
            get
            {
                if (string.IsNullOrEmpty(Body))
                    return false;
                string[] lines = Body.Split('\n');
                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    string trimmed = lines[i].Trim();
                    if (trimmed.Length == 0 || trimmed.StartsWith("//"))
                        continue;
                    return DslGrammar.TryParseEnd(trimmed, out string name) && name != null;
                }
                return false;
            }
        }

        // Every label this block can transfer control to, wherever the reference sits: a
        // gosub in the middle of Body, a jump inside if/elseif/while/for, choice options in any
        // branch, plus the trailing jump/gosub/choice. Each label once, in source order.
        // Fall-through is not included — it depends on the next node (GraphDocument.GetFallThroughTarget).
        // The list comes from the statement AST the parser built, so 'gosub helper("x")' resolves
        // to 'helper' and a conditional option still counts as an edge. Nodes the graph window
        // builds by hand (it always re-serializes and re-parses) may leave it null, in which case
        // only the trailing fields are known.
        public IReadOnlyList<string> GetReferencedLabels()
        {
            if (_referencedLabels != null)
                return _referencedLabels;

            var seen = new HashSet<string>();
            var labels = new List<string>();
            if (TrailingJumpTarget != null && seen.Add(TrailingJumpTarget))
                labels.Add(TrailingJumpTarget);
            foreach (ChoiceOption choice in Choices)
                if (seen.Add(choice.TargetLabel))
                    labels.Add(choice.TargetLabel);
            return labels;
        }
    }

    public class GraphDocument
    {
        public IReadOnlyList<GraphNode> Nodes { get; }

        public GraphDocument(IReadOnlyList<GraphNode> nodes)
        {
            Nodes = nodes;
        }

        // The DSL has no explicit "end of block" marker — a block that ends without
        // jump/gosub/choice/return simply falls through into whatever is physically next,
        // exactly like the compiled runtime does (ScriptCompiler never stops appending
        // commands at a label boundary). Surfaced separately from the other trailing fields
        // so the window can render it as a distinct (dashed) edge.
        public string GetFallThroughTarget(int nodeIndex)
        {
            if (nodeIndex < 0 || nodeIndex >= Nodes.Count - 1)
                return null;
            GraphNode node = Nodes[nodeIndex];
            if (node.EndsInReturn || node.EndsInEnd || node.TrailingJumpTarget != null || node.Choices.Count > 0)
                return null;
            return Nodes[nodeIndex + 1].LabelName;
        }

        public IReadOnlyList<(string SourceLabel, string TargetLabel)> GetBrokenReferences()
        {
            var defined = new HashSet<string>();
            foreach (GraphNode n in Nodes)
                if (n.LabelName != null)
                    defined.Add(n.LabelName);

            var broken = new List<(string, string)>();
            foreach (GraphNode node in Nodes)
                foreach (string target in node.GetReferencedLabels())
                    if (!defined.Contains(target))
                        broken.Add((node.LabelName, target));
            return broken;
        }

        public IReadOnlyList<string> GetUnreachableLabels()
        {
            var referenced = new HashSet<string>();
            for (int i = 0; i < Nodes.Count; i++)
            {
                referenced.UnionWith(Nodes[i].GetReferencedLabels());

                string fallThrough = GetFallThroughTarget(i);
                if (fallThrough != null)
                    referenced.Add(fallThrough);
            }

            var unreachable = new List<string>();
            for (int i = 1; i < Nodes.Count; i++) // node 0 is the entry point, always reachable
            {
                if (Nodes[i].LabelName != null && !referenced.Contains(Nodes[i].LabelName))
                    unreachable.Add(Nodes[i].LabelName);
            }
            return unreachable;
        }
    }

    // Builds the branch-graph model from the unified DslParser's statement AST. The parser
    // decides which statements exist (and therefore which labels a block references); the
    // original source lines are sliced verbatim into GraphNode.Body, so the graph window's
    // text round-trip keeps comments, blank lines and line layout untouched.
    //
    // The graph is an overview, not a validator: a script whose semantics are not final (a
    // plain 'return' in a label that is not a gosub target, an impure function) must still
    // render, so parsing runs without DslParser's semantic checks. Text the parser cannot
    // understand at all degrades to opaque label blocks instead of throwing — the writer is
    // editing that text, and a graph that refuses to open is worse than one without edges.
    public static class GraphDocumentParser
    {
        public static GraphDocument Parse(string source)
        {
            if (string.IsNullOrEmpty(source))
                return new GraphDocument(new List<GraphNode>());

            // Keep line endings uniform so a SourceRef.Line maps straight to lines[Line - 1].
            string[] lines = source.Replace("\r\n", "\n").Split('\n');

            ParsedScript script = ParseWithoutSemanticChecks(source);
            if (script == null)
                return new GraphDocument(BuildOpaqueBlocks(lines));

            return new GraphDocument(BuildFromStatements(lines, script.Statements));
        }

        private static ParsedScript ParseWithoutSemanticChecks(string source)
        {
            try
            {
                return new DslParser().Parse(source, null, validateSemantics: false);
            }
            catch (ParseException)
            {
                return null;
            }
        }

        // --- AST-driven building ---------------------------------------------------------------

        private static List<GraphNode> BuildFromStatements(string[] lines, IReadOnlyList<Statement> statements)
        {
            var nodes = new List<GraphNode>();

            // The parser drops comments from the statement stream, so leading comments (the
            // contiguous "//" lines right above a label) are still recovered from the text.
            var labelStarts = new List<(int StatementIndex, int LineIndex, string Name, int CommentStart)>();
            for (int i = 0; i < statements.Count; i++)
            {
                if (!(statements[i] is LabelStatement label))
                    continue;

                int lineIndex = label.Source.Line - 1;
                if (lineIndex < 0 || lineIndex >= lines.Length)
                    continue;
                labelStarts.Add((i, lineIndex, label.Name, FindCommentStart(lines, lineIndex)));
            }

            int firstBoundary = labelStarts.Count > 0 ? labelStarts[0].CommentStart : lines.Length;
            int firstLabelStatement = labelStarts.Count > 0 ? labelStarts[0].StatementIndex : statements.Count;
            if (HasContent(lines, 0, firstBoundary))
                nodes.Add(BuildNode(lines, 0, firstBoundary, null, null, statements, 0, firstLabelStatement));

            for (int k = 0; k < labelStarts.Count; k++)
            {
                (int statementIndex, int lineIndex, string name, int commentStart) = labelStarts[k];
                int blockEnd = k + 1 < labelStarts.Count ? labelStarts[k + 1].CommentStart : lines.Length;
                int statementStart = statementIndex + 1;
                int statementEnd = k + 1 < labelStarts.Count
                    ? labelStarts[k + 1].StatementIndex
                    : statements.Count;

                string leadingComment = ExtractComment(lines, commentStart, lineIndex);
                nodes.Add(BuildNode(lines, lineIndex + 1, blockEnd, name, leadingComment,
                    statements, statementStart, statementEnd));
            }

            return nodes;
        }

        // Finds the block's trailing control-flow element (return / jump / gosub / choice) from
        // the AST: it has to be the block's last top-level statement *and* have no source line
        // after it (a function declaration between it and the next label keeps the block a
        // fall-through, matching the old text scan). Everything before it is Body, preserved
        // verbatim; comments after it belong to Body too, as before.
        private static GraphNode BuildNode(string[] lines, int start, int end, string labelName,
            string leadingComment, IReadOnlyList<Statement> statements, int statementStart, int statementEnd)
        {
            IReadOnlyList<string> references = CollectReferencedLabels(statements, statementStart, statementEnd);
            Statement trailing = FindTrailingStatement(statements, statementStart, statementEnd, lines, end);
            int trailingLine = trailing == null ? -1 : trailing.Source.Line - 1;

            if (trailing is ReturnStatement)
            {
                string body = BodyWithTrailingExtra(lines, start, trailingLine, trailingLine, end);
                return new GraphNode(labelName, body, Array.Empty<ChoiceOption>(), null, false, true,
                    leadingComment, lines[trailingLine], references);
            }

            if (trailing is JumpStatement jump)
            {
                string body = BodyWithTrailingExtra(lines, start, trailingLine, trailingLine, end);
                return new GraphNode(labelName, body, Array.Empty<ChoiceOption>(), jump.Label, jump.IsGosub,
                    false, leadingComment, lines[trailingLine], references);
            }

            if (trailing is ChoiceStatement choice)
            {
                int lastOptionLine = trailingLine;
                var options = new List<ChoiceOption>();
                foreach (ChoiceOptionStatement option in choice.Options)
                {
                    if (option.Source.Line > 0 && option.Source.Line - 1 > lastOptionLine)
                        lastOptionLine = option.Source.Line - 1;
                    options.Add(BuildChoiceOption(option, lines));
                }

                string body = BodyWithTrailingExtra(lines, start, trailingLine, lastOptionLine, end);
                return new GraphNode(labelName, body, options, null, false, false, leadingComment,
                    null, references);
            }

            return new GraphNode(labelName, TrimTrailingBlankLines(lines, start, end),
                Array.Empty<ChoiceOption>(), null, false, false, leadingComment, null, references);
        }

        private static Statement FindTrailingStatement(IReadOnlyList<Statement> statements, int start, int end,
            string[] lines, int blockEnd)
        {
            Statement last = null;
            for (int i = start; i < end; i++)
                last = statements[i];

            if (last == null)
                return null;

            int lineIndex = last.Source.Line - 1;
            if (lineIndex < 0 || lineIndex >= lines.Length || lineIndex >= blockEnd)
                return null;

            // A 'choice' statement spans from its keyword through its last option, so the
            // "nothing but comments may follow the trailing element" check starts after that.
            int lastLineIndex = lineIndex;
            if (last is ChoiceStatement choice)
                foreach (ChoiceOptionStatement option in choice.Options)
                    if (option.Source.Line > 0)
                        lastLineIndex = Math.Max(lastLineIndex, option.Source.Line - 1);

            if (HasCodeAfter(lines, lastLineIndex, blockEnd))
                return null;

            switch (last)
            {
                case ReturnStatement _:
                case JumpStatement _:
                case ChoiceStatement _:
                    return last;
                default:
                    return null;
            }
        }

        private static ChoiceOption BuildChoiceOption(ChoiceOptionStatement option, string[] lines)
        {
            int lineIndex = option.Source.Line - 1;
            string line = lineIndex >= 0 && lineIndex < lines.Length ? lines[lineIndex] : null;

            // The raw inner text (escapes intact) is what the formatter must write back; the
            // template's SourceText has already unescaped it.
            string text = ExtractOptionText(line) ?? option.Text?.SourceText ?? string.Empty;
            string condition = option.Condition == null ? null : ExtractOptionCondition(line);
            return new ChoiceOption(text, option.LineId, option.TargetLabel, condition);
        }

        // The text between the option's opening quote and its closing quote, escapes included.
        private static string ExtractOptionText(string line)
        {
            if (string.IsNullOrEmpty(line))
                return null;

            int open = line.IndexOf('"');
            if (open < 0)
                return null;

            var text = new System.Text.StringBuilder();
            for (int i = open + 1; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '\\' && i + 1 < line.Length)
                {
                    text.Append(c).Append(line[++i]);
                    continue;
                }
                if (c == '"')
                    return text.ToString();
                text.Append(c);
            }
            return null;
        }

        // The condition exactly as written: the source between the 'if' keyword and the '@id'
        // or '->' that ends it. Re-lexing the single option line is enough to find both.
        private static string ExtractOptionCondition(string line)
        {
            if (string.IsNullOrEmpty(line))
                return null;

            List<Token> tokens = new DslLexer(line).Tokenize();
            int ifColumn = -1;
            int endColumn = -1;
            foreach (Token token in tokens)
            {
                if (ifColumn < 0)
                {
                    if (token.Kind == TokenKind.Identifier && !token.Escaped && token.Text == "if")
                        ifColumn = token.Column;
                    continue;
                }

                if (token.Kind == TokenKind.Symbol && !token.Escaped
                    && (token.Text == "->" || token.Text == "@"))
                {
                    endColumn = token.Column;
                    break;
                }
            }

            if (ifColumn < 0)
                return null;

            int start = ifColumn - 1 + "if".Length;
            int end = endColumn > 0 ? endColumn - 1 : line.Length;
            if (end <= start)
                return null;

            string condition = line.Substring(start, end - start).Trim();
            return condition.Length == 0 ? null : condition;
        }

        // Walks the block's top-level statements in source order; block statements recurse into
        // their bodies, so a jump nested three 'if's deep still contributes an edge.
        private static IReadOnlyList<string> CollectReferencedLabels(IReadOnlyList<Statement> statements,
            int start, int end)
        {
            var seen = new HashSet<string>();
            var labels = new List<string>();
            for (int i = start; i < end; i++)
                CollectReferences(statements[i], seen, labels);
            return labels;
        }

        private static void CollectReferences(Statement statement, HashSet<string> seen, List<string> labels)
        {
            switch (statement)
            {
                case JumpStatement jump:
                    AddReference(jump.Label, seen, labels);
                    break;
                case ChoiceStatement choice:
                    foreach (ChoiceOptionStatement option in choice.Options)
                        AddReference(option.TargetLabel, seen, labels);
                    break;
                case IfStatement conditional:
                    AddReferences(conditional.Then, seen, labels);
                    if (conditional.ElseIfs != null)
                        foreach ((IExpression _, IReadOnlyList<Statement> body) in conditional.ElseIfs)
                            AddReferences(body, seen, labels);
                    AddReferences(conditional.ElseBody, seen, labels);
                    break;
                case WhileStatement loop:
                    AddReferences(loop.Body, seen, labels);
                    break;
                case ForStatement loop:
                    AddReferences(loop.Body, seen, labels);
                    break;
            }
        }

        private static void AddReferences(IReadOnlyList<Statement> statements, HashSet<string> seen,
            List<string> labels)
        {
            if (statements == null)
                return;
            foreach (Statement statement in statements)
                CollectReferences(statement, seen, labels);
        }

        private static void AddReference(string label, HashSet<string> seen, List<string> labels)
        {
            if (label != null && seen.Add(label))
                labels.Add(label);
        }

        // --- Text slicing ----------------------------------------------------------------------

        private static bool HasCodeAfter(string[] lines, int lineIndex, int end)
        {
            for (int i = lineIndex + 1; i < end; i++)
                if (!IsBlankOrComment(lines[i].Trim()))
                    return true;
            return false;
        }

        private static int FindCommentStart(string[] lines, int lineIndex)
        {
            int commentStart = lineIndex;
            int i = lineIndex - 1;
            while (i >= 0 && lines[i].Trim().StartsWith("//", StringComparison.Ordinal))
            {
                commentStart = i;
                i--;
            }
            return commentStart;
        }

        private static bool HasContent(string[] lines, int start, int end)
        {
            for (int i = start; i < end; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length > 0 && !trimmed.StartsWith("//", StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static string ExtractComment(string[] lines, int start, int end)
        {
            if (start >= end)
                return null;
            var commentLines = new List<string>();
            for (int i = start; i < end; i++)
                commentLines.Add(lines[i].Trim().Substring(2).Trim());
            return string.Join("\n", commentLines);
        }

        private static string BodyWithTrailingExtra(string[] lines, int start, int bodyEnd, int lastContentIndex,
            int end) =>
            CombineBodyWithTrailingExtra(JoinLines(lines, start, bodyEnd),
                TrimTrailingBlankLines(lines, lastContentIndex + 1, end));

        private static string TrimTrailingBlankLines(string[] lines, int start, int end)
        {
            int trimmedEnd = end;
            while (trimmedEnd > start && lines[trimmedEnd - 1].Trim().Length == 0)
                trimmedEnd--;
            return JoinLines(lines, start, trimmedEnd);
        }

        private static string CombineBodyWithTrailingExtra(string mainBody, string trailingExtra)
        {
            if (string.IsNullOrEmpty(trailingExtra))
                return mainBody;
            return string.IsNullOrEmpty(mainBody) ? trailingExtra : mainBody + "\n" + trailingExtra;
        }

        private static string JoinLines(string[] lines, int start, int end)
        {
            if (end <= start)
                return string.Empty;
            return string.Join("\n", lines, start, end - start);
        }

        private static bool IsBlankOrComment(string trimmed) =>
            trimmed.Length == 0 || trimmed.StartsWith("//", StringComparison.Ordinal);

        // --- Fallback for text DslParser rejects -----------------------------------------------

        // Still gives the window one node per label with the text preserved; it just cannot
        // offer edges, because the text has no trustworthy statement structure. This is what
        // keeps a half-written script openable instead of failing the whole graph.
        private static List<GraphNode> BuildOpaqueBlocks(string[] lines)
        {
            var nodes = new List<GraphNode>();
            var labelStarts = new List<(int LineIndex, string Name, int CommentStart)>();
            for (int i = 0; i < lines.Length; i++)
            {
                if (DslGrammar.TryParseLabel(lines[i].Trim(), out string name))
                    labelStarts.Add((i, name, FindCommentStart(lines, i)));
            }

            IReadOnlyList<string> noReferences = Array.Empty<string>();
            int firstBoundary = labelStarts.Count > 0 ? labelStarts[0].CommentStart : lines.Length;
            if (HasContent(lines, 0, firstBoundary))
                nodes.Add(new GraphNode(null, TrimTrailingBlankLines(lines, 0, firstBoundary),
                    Array.Empty<ChoiceOption>(), null, false, false, null, null, noReferences));

            for (int k = 0; k < labelStarts.Count; k++)
            {
                (int lineIndex, string name, int commentStart) = labelStarts[k];
                int blockEnd = k + 1 < labelStarts.Count ? labelStarts[k + 1].CommentStart : lines.Length;
                nodes.Add(new GraphNode(name, TrimTrailingBlankLines(lines, lineIndex + 1, blockEnd),
                    Array.Empty<ChoiceOption>(), null, false, false,
                    ExtractComment(lines, commentStart, lineIndex), null, noReferences));
            }

            return nodes;
        }

        // --- Merged (include) graph -------------------------------------------------------------

        // The checker's graph questions over an include-merged script (spec §3.9): labels are global
        // across files and fall-through follows the merged statement order. Body text is not needed
        // for these two questions, so nodes are not built — the window still parses the entry text
        // alone through Parse(string).
        internal static IReadOnlyList<(string SourceLabel, string TargetLabel)> BrokenReferences(ResolvedScript resolved)
        {
            IReadOnlyList<Statement> statements = resolved.Parsed.Statements;
            var defined = new HashSet<string>(StringComparer.Ordinal);
            foreach (Statement statement in statements)
                if (statement is LabelStatement label)
                    defined.Add(label.Name);

            var broken = new List<(string, string)>();
            string currentLabel = null;
            foreach (Statement statement in statements)
            {
                if (statement is LabelStatement label)
                {
                    currentLabel = label.Name;
                    continue;
                }
                foreach (string target in ReferencedLabels(statement))
                    if (!defined.Contains(target))
                        broken.Add((currentLabel, target));
            }
            return broken;
        }

        internal static IReadOnlyList<string> UnreachableLabels(ResolvedScript resolved)
        {
            IReadOnlyList<Statement> statements = resolved.Parsed.Statements;

            var labels = new List<(string Name, int Index)>();
            for (int i = 0; i < statements.Count; i++)
                if (statements[i] is LabelStatement label)
                    labels.Add((label.Name, i));

            // A block is the statements between one label and the next (the leading block is before
            // the first label). A block references every label its statements name and, when it does
            // not hard-terminate, falls through to the next block's label.
            var referenced = new HashSet<string>(StringComparer.Ordinal);
            int blockStart = 0;
            for (int b = 0; b <= labels.Count; b++)
            {
                int blockEnd = b < labels.Count ? labels[b].Index : statements.Count;
                for (int j = blockStart; j < blockEnd; j++)
                    referenced.UnionWith(ReferencedLabels(statements[j]));
                if (b < labels.Count && FallsThrough(statements, blockStart, blockEnd))
                    referenced.Add(labels[b].Name);
                blockStart = b < labels.Count ? labels[b].Index + 1 : statements.Count;
            }

            // The entry (the leading block, or the first label when there is no leading content) is
            // always reachable; every other label must be referenced somewhere to count as reached.
            var unreachable = new List<string>();
            int firstChecked = labels.Count > 0 && labels[0].Index == 0 ? 1 : 0;
            for (int i = firstChecked; i < labels.Count; i++)
                if (!referenced.Contains(labels[i].Name))
                    unreachable.Add(labels[i].Name);
            return unreachable;
        }

        private static bool FallsThrough(IReadOnlyList<Statement> statements, int start, int end)
        {
            Statement last = null;
            for (int i = start; i < end; i++)
                last = statements[i];
            return last switch
            {
                ReturnStatement => false,
                EndStatement ending when ending.Ending != null => false,
                JumpStatement => false,
                ChoiceStatement => false,
                _ => true,
            };
        }

        private static IEnumerable<string> ReferencedLabels(Statement statement)
        {
            switch (statement)
            {
                case JumpStatement jump:
                    if (jump.Label != null)
                        yield return jump.Label;
                    break;
                case ChoiceStatement choice:
                    foreach (ChoiceOptionStatement option in choice.Options)
                        if (option.TargetLabel != null)
                            yield return option.TargetLabel;
                    break;
                case IfStatement conditional:
                    foreach (string label in ReferencedLabels(conditional.Then))
                        yield return label;
                    foreach ((IExpression _, IReadOnlyList<Statement> body) in conditional.ElseIfs)
                        foreach (string label in ReferencedLabels(body))
                            yield return label;
                    foreach (string label in ReferencedLabels(conditional.ElseBody))
                        yield return label;
                    break;
                case WhileStatement loop:
                    foreach (string label in ReferencedLabels(loop.Body))
                        yield return label;
                    break;
                case ForStatement loop:
                    foreach (string label in ReferencedLabels(loop.Body))
                        yield return label;
                    break;
            }
        }

        private static IEnumerable<string> ReferencedLabels(IReadOnlyList<Statement> statements)
        {
            if (statements == null)
                yield break;
            foreach (Statement statement in statements)
                foreach (string label in ReferencedLabels(statement))
                    yield return label;
        }
    }
}

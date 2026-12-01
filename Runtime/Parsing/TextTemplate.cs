using System;
using System.Collections.Generic;
using System.Text;

namespace NovelForge.Runtime
{
    // A piece of display text: literal strings, '{expr}' interpolations and inline effect
    // markers, in source order. The parser decides which source constructs produce a template
    // (dialogue, narration, choice options); ResolveText renders it as visible text plus the
    // effect ranges, while Resolve renders it with the markers left in place as plain text.
    public sealed class TextTemplate
    {
        public IReadOnlyList<object> Parts { get; }

        // The template as it was written: literals plus '{...}' placeholders. Translation tools key
        // on this text, so a translator can move an interpolated value around.
        public string SourceText { get; }

        public TextTemplate(IReadOnlyList<object> parts) : this(parts, LiteralText(parts))
        {
        }

        public TextTemplate(IReadOnlyList<object> parts, string sourceText)
        {
            Parts = parts;
            SourceText = sourceText ?? LiteralText(parts);
        }

        // Builds a template from raw display text, so '{expr}' placeholders that only exist in a
        // translation are interpolated too (spec §3.7). '\{' is a literal '{'. The expression
        // bodies are lexed and parsed by the same DslLexer + ExpressionParser the parser uses.
        public static TextTemplate Parse(string text)
        {
            if (text == null)
                throw new ArgumentNullException(nameof(text));

            var parts = new List<object>();
            var literal = new StringBuilder();
            int i = 0;

            while (i < text.Length)
            {
                char c = text[i];

                if (c == '\\' && i + 1 < text.Length && text[i + 1] == '{')
                {
                    literal.Append('{');
                    i += 2;
                    continue;
                }

                if (c == '[' && TextEffectSyntax.TryParseMarker(text, i, out int len, out string name, out bool isOpen))
                {
                    FlushLiteral(parts, literal);
                    parts.Add(new TextEffectMarker(name, isOpen));
                    i += len;
                    continue;
                }

                if (c == '{')
                {
                    int close = FindClosingBrace(text, i);
                    FlushLiteral(parts, literal);

                    string inner = text.Substring(i + 1, close - i - 1);
                    if (inner.Trim().Length == 0)
                        throw new ParseException(1, "Empty '{}' interpolation.");

                    parts.Add(ParseExpression(inner));
                    i = close + 1;
                    continue;
                }

                literal.Append(c);
                i++;
            }

            FlushLiteral(parts, literal);
            return new TextTemplate(parts, text);
        }

        public string Resolve(EvalContext ctx)
        {
            var text = new StringBuilder();
            foreach (object part in Parts)
            {
                if (part is string literal)
                    text.Append(literal);
                else if (part is TextEffectMarker marker)
                    text.Append(marker.Text);
                else
                    text.Append(ValueOps.ValueToString(((IExpression)part).Evaluate(ctx)));
            }
            return text.ToString();
        }

        // Resolves the visible characters and the effect ranges over them. Known effects become
        // spans; an unknown effect stays literal text, and a stray close marker is ignored.
        public ResolvedText ResolveText(EvalContext ctx)
        {
            var text = new StringBuilder();
            var spans = new List<TextEffectSpan>();
            var open = new List<(string Name, int Start)>();

            foreach (object part in Parts)
            {
                switch (part)
                {
                    case string literal:
                        text.Append(literal);
                        break;
                    case IExpression expression:
                        text.Append(ValueOps.ValueToString(expression.Evaluate(ctx)));
                        break;
                    case TextEffectMarker marker:
                        if (!TextEffectSyntax.IsKnownEffect(marker.Name))
                        {
                            text.Append(marker.Text);          // an unknown effect stays visible text
                        }
                        else if (marker.IsOpen)
                        {
                            open.Add((marker.Name, text.Length));
                        }
                        else
                        {
                            for (int i = open.Count - 1; i >= 0; i--)
                            {
                                if (open[i].Name == marker.Name)
                                {
                                    spans.Add(new TextEffectSpan(marker.Name, open[i].Start, text.Length - open[i].Start));
                                    open.RemoveAt(i);
                                    break;
                                }
                            }
                        }
                        break;
                }
            }

            foreach (var (name, start) in open)
                spans.Add(new TextEffectSpan(name, start, text.Length - start));   // unclosed runs to the end

            return new ResolvedText(text.ToString(), spans);
        }

        // Finds the '}' matching the '{' at openIndex, skipping quoted strings and escaped
        // characters inside the expression (a string literal may contain '}').
        private static int FindClosingBrace(string text, int openIndex)
        {
            int depth = 0;
            bool inString = false;

            for (int i = openIndex; i < text.Length; i++)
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

            throw new ParseException(1, "Unterminated '{' interpolation.");
        }

        private static IExpression ParseExpression(string inner)
        {
            List<Token> tokens = new DslLexer(inner).Tokenize();
            var expressionTokens = new List<Token>(tokens.Count);
            foreach (Token token in tokens)
            {
                if (token.Kind != TokenKind.Newline && token.Kind != TokenKind.Eof)
                    expressionTokens.Add(token);
            }

            if (expressionTokens.Count == 0)
                throw new ParseException(1, "Empty '{}' interpolation.");

            return new ExpressionParser().Parse(expressionTokens);
        }

        private static void FlushLiteral(List<object> parts, StringBuilder literal)
        {
            if (literal.Length == 0)
                return;
            parts.Add(literal.ToString());
            literal.Clear();
        }

        private static string LiteralText(IReadOnlyList<object> parts)
        {
            var text = new StringBuilder();
            if (parts != null)
            {
                foreach (object part in parts)
                {
                    if (part is string literal)
                        text.Append(literal);
                }
            }
            return text.ToString();
        }
    }
}

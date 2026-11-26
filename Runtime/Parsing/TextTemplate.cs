using System.Collections.Generic;
using System.Text;

namespace NovelForge.Runtime
{
    // A piece of display text: literal strings and '{expr}' interpolations, in source order.
    // The parser decides which source constructs produce a template (dialogue, narration,
    // choice options); the interpreter renders it with Resolve.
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

        public string Resolve(EvalContext ctx)
        {
            var text = new StringBuilder();
            foreach (object part in Parts)
            {
                if (part is string literal)
                    text.Append(literal);
                else
                    text.Append(ValueOps.ValueToString(((IExpression)part).Evaluate(ctx)));
            }
            return text.ToString();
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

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

        public TextTemplate(IReadOnlyList<object> parts) => Parts = parts;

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
    }
}

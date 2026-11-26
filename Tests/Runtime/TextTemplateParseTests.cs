using NUnit.Framework;
using NovelForge.Runtime;

namespace NovelForge.Runtime.Tests
{
    // TextTemplate.Parse turns a raw string (typically a translation) into literal and
    // expression parts, so '{expr}' in the *localized* text is interpolated at display time
    // (spec §3.7).
    public class TextTemplateParseTests
    {
        private static EvalContext Context()
        {
            var context = new StoryContext();
            context.Variables.Set("name", "Bob");
            context.Variables.Set("count", 3.0);
            return new EvalContext(context.Variables, context.Scopes);
        }

        [Test]
        public void Parse_TextWithoutPlaceholders_IsOneLiteral()
        {
            TextTemplate template = TextTemplate.Parse("Привет!");

            Assert.That(template.Parts, Is.EqualTo(new object[] { "Привет!" }));
            Assert.That(template.Resolve(Context()), Is.EqualTo("Привет!"));
        }

        [Test]
        public void Parse_MixedLiteralsAndExpressions_ResolveInOrder()
        {
            TextTemplate template = TextTemplate.Parse("Привет, {name}! У тебя {count + 1} письма.");

            Assert.That(template.Resolve(Context()), Is.EqualTo("Привет, Bob! У тебя 4 письма."));
        }

        [Test]
        public void Parse_EscapedBrace_IsALiteralBrace()
        {
            TextTemplate template = TextTemplate.Parse("\\{name} and {name}");

            Assert.That(template.Resolve(Context()), Is.EqualTo("{name} and Bob"));
        }

        [Test]
        public void Parse_BraceInsideAStringInTheExpression_DoesNotEndIt()
        {
            TextTemplate template = TextTemplate.Parse("{ \"}\" }");

            Assert.That(template.Resolve(Context()), Is.EqualTo("}"));
        }

        [Test]
        public void Parse_KeepsTheRawSourceText()
        {
            TextTemplate template = TextTemplate.Parse("Привет, {name}!");

            Assert.That(template.SourceText, Is.EqualTo("Привет, {name}!"));
        }

        [Test]
        public void Parse_UnterminatedInterpolation_ThrowsParseException()
        {
            Assert.Throws<ParseException>(() => TextTemplate.Parse("Привет, {name"));
        }
    }
}

using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class TextTemplateResolveTextTests
    {
        private static EvalContext Context()
        {
            var context = new StoryContext();
            return new EvalContext(context.Variables, context.Scopes);
        }

        [Test]
        public void Parse_RecognizesMarkersAroundText()
        {
            var t = TextTemplate.Parse("[wave]Hello[/wave]");

            Assert.That(t.Parts, Has.Count.EqualTo(3));
            Assert.That(t.Parts[0], Is.TypeOf<TextEffectMarker>());
            Assert.That(t.Parts[2], Is.TypeOf<TextEffectMarker>());
            Assert.That(((string)t.Parts[1]), Is.EqualTo("Hello"));
        }

        [Test]
        public void ResolveText_ProducesVisibleTextAndSpan()
        {
            var resolved = TextTemplate.Parse("[wave]Hello[/wave]").ResolveText(Context());

            Assert.That(resolved.Text, Is.EqualTo("Hello"));
            Assert.That(resolved.Effects, Has.Count.EqualTo(1));
            Assert.That(resolved.Effects[0].Name, Is.EqualTo("wave"));
            Assert.That(resolved.Effects[0].Start, Is.EqualTo(0));
            Assert.That(resolved.Effects[0].Length, Is.EqualTo(5));
        }

        [Test]
        public void ResolveText_InterpolationInsideTheEffect_IsPartOfIt()
        {
            var context = new StoryContext();
            context.Variables.Set("n", 3.0);
            var ctx = new EvalContext(context.Variables, context.Scopes);

            var resolved = TextTemplate.Parse("[wave]{n} lives[/wave]").ResolveText(ctx);

            Assert.That(resolved.Text, Is.EqualTo("3 lives"));
            Assert.That(resolved.Effects[0].Start, Is.EqualTo(0));
            Assert.That(resolved.Effects[0].Length, Is.EqualTo(7));
        }

        [Test]
        public void ResolveText_UnknownEffect_StaysLiteralText()
        {
            var resolved = TextTemplate.Parse("[foo]bar[/foo]").ResolveText(Context());

            Assert.That(resolved.Text, Is.EqualTo("[foo]bar[/foo]"));
            Assert.That(resolved.Effects, Is.Empty);
        }

        [Test]
        public void ResolveText_UnclosedEffect_RunsToTheEnd()
        {
            var resolved = TextTemplate.Parse("[wave]abc").ResolveText(Context());

            Assert.That(resolved.Text, Is.EqualTo("abc"));
            Assert.That(resolved.Effects[0].Start, Is.EqualTo(0));
            Assert.That(resolved.Effects[0].Length, Is.EqualTo(3));
        }

        [Test]
        public void ResolveText_StrayClose_IsIgnored()
        {
            var resolved = TextTemplate.Parse("abc[/wave]").ResolveText(Context());

            Assert.That(resolved.Text, Is.EqualTo("abc"));
            Assert.That(resolved.Effects, Is.Empty);
        }

        [Test]
        public void Resolve_ReEmitsMarkersLiterally()
        {
            Assert.That(TextTemplate.Parse("[wave]Hi[/wave]").Resolve(Context()), Is.EqualTo("[wave]Hi[/wave]"));
        }
    }
}

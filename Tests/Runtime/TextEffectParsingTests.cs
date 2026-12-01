using NUnit.Framework;
using NovelForge.Runtime;

namespace NovelForge.Runtime.Tests
{
    public class TextEffectParsingTests
    {
        private static EvalContext Context()
        {
            var context = new StoryContext();
            return new EvalContext(context.Variables, context.Scopes);
        }

        private static TextTemplate Say(string source)
        {
            var parsed = new DslParser().Parse(source);
            foreach (var s in parsed.Statements)
                if (s is SayStatement say) return say.Text;
            return null;
        }

        [Test]
        public void Dialogue_MarkerTokensBecomeParts()
        {
            var template = Say("alice: [wave]Hi[/wave]\n");

            Assert.That(template, Is.Not.Null);
            Assert.That(template.Parts, Has.Count.EqualTo(3));
            Assert.That(template.Parts[0], Is.TypeOf<TextEffectMarker>());
            Assert.That(template.Parts[2], Is.TypeOf<TextEffectMarker>());
        }

        [Test]
        public void Dialogue_NoSpaceAroundMarker_StillSplits()
        {
            var template = Say("alice: [wave]Hi[/wave]\n");
            var resolved = template.ResolveText(Context());

            Assert.That(resolved.Text, Is.EqualTo("Hi"));
        }

        [Test]
        public void Narration_MarkerWorks()
        {
            var template = Say("> [shake]Run[/shake]\n");

            Assert.That(template.Parts[0], Is.TypeOf<TextEffectMarker>());
            Assert.That(template.Parts[2], Is.TypeOf<TextEffectMarker>());
        }

        [Test]
        public void Interpolation_ListLiteralInsideBraces_IsNotAMarker()
        {
            // {[1,2]} stays a list expression, not an effect marker.
            var template = Say("alice: {[1,2]}\n");
            Assert.That(template.ResolveText(Context()).Text, Does.Contain("1"));
        }

        [Test]
        public void TrailingIdTag_AfterAMarker_IsStillStripped()
        {
            var parsed = new DslParser().Parse("alice: [wave]Hi[/wave] @greet\n");
            var say = (SayStatement)System.Linq.Enumerable.First(parsed.Statements, s => s is SayStatement);
            Assert.That(say.Text.ResolveText(Context()).Text, Is.EqualTo("Hi"));
        }
    }
}

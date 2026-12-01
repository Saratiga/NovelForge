using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class TextEffectSyntaxTests
    {
        [TestCase("[wave]", "wave", true)]
        [TestCase("[/wave]", "wave", false)]
        [TestCase("[shake]", "shake", true)]
        [TestCase("[x2]", "x2", true)]
        public void TryParseMarker_Recognizes(string s, string name, bool isOpen)
        {
            Assert.That(TextEffectSyntax.TryParseMarker(s, 0, out int len, out string n, out bool o), Is.True);
            Assert.That(len, Is.EqualTo(s.Length));
            Assert.That(n, Is.EqualTo(name));
            Assert.That(o, Is.EqualTo(isOpen));
        }

        [TestCase("[ wave ]")]
        [TestCase("[1,2]")]
        [TestCase("[wave")]
        [TestCase("wave]")]
        [TestCase("[]")]
        [TestCase("[/]")]
        [TestCase("[wa ve]")]
        public void TryParseMarker_Rejects(string s) =>
            Assert.That(TextEffectSyntax.TryParseMarker(s, 0, out _, out _, out _), Is.False);

        [Test]
        public void TryParseMarker_MidString_FindsOnlyTheMarker()
        {
            Assert.That(TextEffectSyntax.TryParseMarker("say [wave] hi", 4, out int len, out string n, out _), Is.True);
            Assert.That(len, Is.EqualTo(6));
            Assert.That(n, Is.EqualTo("wave"));
        }

        [TestCase("wave", true)]
        [TestCase("shake", true)]
        [TestCase("foo", false)]
        public void IsKnownEffect(string name, bool known) =>
            Assert.That(TextEffectSyntax.IsKnownEffect(name), Is.EqualTo(known));

        [TestCase("[wave]", "wave")]
        [TestCase("[/shake]", "shake")]
        public void MarkerName(string text, string name) =>
            Assert.That(TextEffectSyntax.MarkerName(text), Is.EqualTo(name));
    }
}

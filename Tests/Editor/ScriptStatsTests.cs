using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class ScriptStatsTests
    {
        [Test]
        public void LabelsAreCountedSeparately()
        {
            ScriptStats stats = ScriptStats.Compute("label a\n> one two\nlabel b\nalice: three four five\n", 150);

            Assert.AreEqual(2, stats.PerLabel["a"].Words);
            Assert.AreEqual(3, stats.PerLabel["b"].Words);
        }

        [Test]
        public void ThePartBeforeTheFirstLabel_HasItsOwnCount()
        {
            ScriptStats stats = ScriptStats.Compute("> one two\nlabel a\n> three\n", 150);

            Assert.AreEqual(2, stats.BeforeFirstLabel.Words);
            Assert.AreEqual(1, stats.PerLabel["a"].Words);
        }

        [Test]
        public void TagsAreNotWords()
        {
            ScriptStats stats = ScriptStats.Compute("alice: one two #sad left @id_1\n> three @id_2\n", 150);

            Assert.AreEqual(3, stats.Total.Words);
        }

        [Test]
        public void OnlyTextCounts()
        {
            const string source =
                "// a comment here\n" +
                "bg room\n" +
                "set note = \"a: b\"\n" +
                "if note == \"a: b\"\n" +
                "endif\n" +
                "choice\n" +
                "\"Option: words here\" -> a\n" +
                "label a\n" +
                "end good\n";

            Assert.AreEqual(0, ScriptStats.Compute(source, 150).Total.Words);
        }

        [Test]
        public void HandlesCrlfAndIndentation()
        {
            ScriptStats stats = ScriptStats.Compute("label a\r\n  > one two\r\n", 150);

            Assert.AreEqual(2, stats.PerLabel["a"].Words);
        }

        [Test]
        public void TheTotalIsTheSumOfAllParts()
        {
            ScriptStats stats = ScriptStats.Compute("> a\nlabel x\n> b c\nlabel y\n> d e f\n", 150);

            Assert.AreEqual(6, stats.Total.Words);
        }

        [TestCase(150, 150, 1)]
        [TestCase(224, 150, 1)]
        [TestCase(225, 150, 2)]
        [TestCase(10, 0, 0)]
        public void MinutesRoundLikeTheScriptCheck(int words, int perMinute, int minutes)
        {
            string text = string.Join(" ", new string[words + 1]).Replace(" ", "w ");

            Assert.AreEqual(minutes, ScriptStats.Compute("> " + text, perMinute).Total.Minutes);
        }

        [TestCase(120, 1, "120 words · 1 min")]
        [TestCase(74, 0, "74 words · <1 min")]
        [TestCase(1, 0, "1 word · <1 min")]
        [TestCase(0, 0, "0 words · 0 min")]
        public void Describe_ReadsLikeANodeCaption(int words, int minutes, string expected)
        {
            Assert.AreEqual(expected, ScriptStats.Describe(new ScriptTextSize(words, minutes)));
        }
    }
}

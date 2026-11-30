using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class DslGrammarTests
    {
        [Test]
        public void TryParseLabel_Valid()
        {
            Assert.IsTrue(DslGrammar.TryParseLabel("label start", out string name));
            Assert.AreEqual("start", name);
        }

        [Test]
        public void TryParseLabel_TabSeparated_IsRejected()
        {
            Assert.IsFalse(DslGrammar.TryParseLabel("label\tstart", out _));
        }

        [Test]
        public void TryParseLabel_NoName_IsRejected()
        {
            Assert.IsFalse(DslGrammar.TryParseLabel("label", out _));
        }

        [Test]
        public void TryParseJump_Jump()
        {
            Assert.IsTrue(DslGrammar.TryParseJump("jump end", out string target, out bool isGosub));
            Assert.AreEqual("end", target);
            Assert.IsFalse(isGosub);
        }

        [Test]
        public void TryParseJump_Gosub()
        {
            Assert.IsTrue(DslGrammar.TryParseJump("gosub sub", out string target, out bool isGosub));
            Assert.AreEqual("sub", target);
            Assert.IsTrue(isGosub);
        }

        [Test]
        public void TryParseJump_OtherLine()
        {
            Assert.IsFalse(DslGrammar.TryParseJump("jumper x", out _, out _));
        }

        [TestCase("Hello there left", "left")]
        [TestCase("I went right", "right")]
        [TestCase("Stand in the center", "center")]
        public void TrailingPosition_MatchesOnlyAtTheEnd(string text, string expected)
        {
            var match = DslGrammar.TrailingPosition.Match(text);

            Assert.IsTrue(match.Success);
            Assert.AreEqual(expected, match.Groups[1].Value);
        }

        [TestCase("left behind")]
        [TestCase("leftover")]
        [TestCase("upright")]
        public void TrailingPosition_IgnoresPositionWordsNotAtTheEndOrInsideWords(string text)
        {
            Assert.IsFalse(DslGrammar.TrailingPosition.IsMatch(text));
        }

        [TestCase("Hi @greet_1", "greet_1")]
        [TestCase("@first then text", "first")]
        public void IdTag_ReadsStandaloneId(string text, string expected)
        {
            var match = DslGrammar.IdTag.Match(text);

            Assert.IsTrue(match.Success);
            Assert.AreEqual(expected, match.Groups[1].Value);
        }

        [TestCase("Mail bob@example.com")]
        [TestCase("Price @5")]
        public void IdTag_IgnoresEmailsAndNonIdentifiers(string text)
        {
            Assert.IsFalse(DslGrammar.IdTag.IsMatch(text));
        }

        [Test]
        public void Keywords_CannotBeMutatedThroughACast()
        {
            Assert.IsNotInstanceOf<string[]>(DslGrammar.Keywords);
        }

        [Test]
        public void TrailingTagsStart_CoversTransformPairsAndPosition()
        {
            Assert.AreEqual(2, DslGrammar.TrailingTagsStart("Hi at 0.5"));
            Assert.AreEqual(2, DslGrammar.TrailingTagsStart("Hi left"));
            Assert.AreEqual(2, DslGrammar.TrailingTagsStart("Hi scale 2 left"));
            Assert.AreEqual(2, DslGrammar.TrailingTagsStart("Hi"));
            Assert.AreEqual("Hi 5".Length, DslGrammar.TrailingTagsStart("Hi 5"));
        }

        [TestCase("Hi at .5", ".5")]
        [TestCase("Hi at 1e3", "1e3")]
        [TestCase("Hi at -1e3", "-1e3")]
        [TestCase("Hi at -.5", "-.5")]
        [TestCase("Hi at -0.3", "-0.3")]
        public void TransformTag_AcceptsEveryNumberFormTheLexerDoes(string text, string number)
        {
            var match = DslGrammar.TransformTag.Match(text);

            Assert.IsTrue(match.Success);
            Assert.AreEqual(number, match.Groups[2].Value);
        }

        [TestCase("Hi at abc")]
        [TestCase("Hi at 1.2.3")]
        [TestCase("Hi at .")]
        public void TransformTag_RejectsNonNumbers(string text)
        {
            Assert.IsFalse(DslGrammar.TransformTag.IsMatch(text));
        }

        [Test]
        public void ChoiceOption_ParsesTextIdAndTarget()
        {
            var choice = (ChoiceStatement)new DslParser().Parse("choice\n\"Go\" @go_id -> forest").Statements[0];
            ChoiceOptionStatement option = choice.Options[0];

            Assert.AreEqual("Go", option.Text.SourceText);
            Assert.AreEqual("go_id", option.LineId);
            Assert.AreEqual("forest", option.TargetLabel);
        }
    }
}

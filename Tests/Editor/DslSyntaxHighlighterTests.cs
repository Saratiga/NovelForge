using System.Text.RegularExpressions;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class DslSyntaxHighlighterTests
    {
        private static void AssertColored(string richText, string expectedToken)
        {
            var pattern = $@"<color=#[0-9A-Fa-f]{{6}}>{Regex.Escape(expectedToken)}</color>";
            StringAssert.IsMatch(pattern, richText);
        }

        [Test]
        public void CommentLine_IsColoredAsWhole()
        {
            string result = DslSyntaxHighlighter.ToRichText("// a note");

            AssertColored(result, "// a note");
        }

        [Test]
        public void LabelLine_ColorsOnlyTheKeyword()
        {
            string result = DslSyntaxHighlighter.ToRichText("label start");

            AssertColored(result, "label");
            StringAssert.Contains(" start", result);
        }

        [Test]
        public void DialogueLine_ColorsCharacterIdEmotionIdTagAndPosition()
        {
            string result = DslSyntaxHighlighter.ToRichText("Alice: Привет! #happy @greet left");

            AssertColored(result, "Alice");
            AssertColored(result, "#happy");
            AssertColored(result, "@greet");
            AssertColored(result, "left");
        }

        [Test]
        public void ChoiceOptionLine_ColorsQuotedTextExplicitIdAndTargetLabel()
        {
            string result = DslSyntaxHighlighter.ToRichText("\"Yes\" @yes_opt -> yes_label");

            AssertColored(result, "\"Yes\"");
            AssertColored(result, "@yes_opt");
            AssertColored(result, "yes_label");
        }

        [Test]
        public void GenericCommandLine_ColorsFirstWord()
        {
            string result = DslSyntaxHighlighter.ToRichText("bg park_day");

            AssertColored(result, "bg");
            StringAssert.Contains(" park_day", result);
        }

        [Test]
        public void UnrecognizedWordLine_StillColorsFirstWord()
        {
            string result = DslSyntaxHighlighter.ToRichText("frobnicate foo");

            AssertColored(result, "frobnicate");
        }

        [Test]
        public void EmptyOrNullSource_ReturnsEmptyStringWithoutThrowing()
        {
            Assert.AreEqual(string.Empty, DslSyntaxHighlighter.ToRichText(null));
            Assert.AreEqual(string.Empty, DslSyntaxHighlighter.ToRichText(string.Empty));
        }

        [Test]
        public void TextContainingAngleBracketsAndAmpersand_IsNotEscaped()
        {
            // Unity's rich text tag parser does not decode HTML entities, so escaping
            // '<'/'>'/'&' would display the literal entity text instead of the original
            // characters — this would corrupt "->" (choice-option syntax) on every line
            // that uses it. Plain, unescaped characters render correctly instead.
            string result = DslSyntaxHighlighter.ToRichText("Alice: 1 < 2 & 3 > 0");

            StringAssert.Contains("1 < 2 & 3 > 0", result);
        }

        [Test]
        public void ChoiceOptionLine_ArrowIsNotEscaped()
        {
            string result = DslSyntaxHighlighter.ToRichText("\"Yes\" -> yes_label");

            StringAssert.Contains("->", result);
            StringAssert.DoesNotContain("&gt;", result);
        }

        [Test]
        public void NarrationLine_ColorsMarkerAndIdTagButNotHashWordsInText()
        {
            string result = DslSyntaxHighlighter.ToRichText("> Room #3, again. @rain_1");

            AssertColored(result, ">");
            AssertColored(result, "@rain_1");
            StringAssert.Contains(" Room #3, again. ", result);
        }

        [Test]
        public void ExpressionKeywords_AreColoredAnywhereOnACodeLine()
        {
            // 'not'/'and'/'true' are expression keywords, not first words: they must be colored
            // wherever they appear in code.
            string result = DslSyntaxHighlighter.ToRichText("if not ready and flag != true");

            AssertColored(result, "if");
            AssertColored(result, "not");
            AssertColored(result, "and");
            AssertColored(result, "true");
        }

        [Test]
        public void ForInLine_ColorsBothKeywords()
        {
            string result = DslSyntaxHighlighter.ToRichText("for item in items");

            AssertColored(result, "for");
            AssertColored(result, "in");
        }

        [Test]
        public void ComparisonAndArithmeticOperators_AreColored()
        {
            string result = DslSyntaxHighlighter.ToRichText("elseif count >= 2 and count < 10 or count == 7");

            AssertColored(result, ">=");
            AssertColored(result, "<");
            AssertColored(result, "==");
        }

        [Test]
        public void CompoundAssignmentOperators_AreColored()
        {
            AssertColored(DslSyntaxHighlighter.ToRichText("set hp += 1"), "+=");
            AssertColored(DslSyntaxHighlighter.ToRichText("set hp -= 1"), "-=");
            AssertColored(DslSyntaxHighlighter.ToRichText("set hp *= 2"), "*=");
            AssertColored(DslSyntaxHighlighter.ToRichText("set hp /= 2"), "/=");
            AssertColored(DslSyntaxHighlighter.ToRichText("set hp %= 2"), "%=");
        }

        [Test]
        public void StringLiteralAndAssignment_AreColored()
        {
            string result = DslSyntaxHighlighter.ToRichText("set name = \"Alice\"");

            AssertColored(result, "set");
            AssertColored(result, "=");
            AssertColored(result, "\"Alice\"");
        }

        [Test]
        public void EscapesInProse_AreColored()
        {
            string result = DslSyntaxHighlighter.ToRichText("Alice: a \\# b \\@c \\{d \\left e \\right f \\center g");

            AssertColored(result, "\\#");
            AssertColored(result, "\\@");
            AssertColored(result, "\\{");
            AssertColored(result, "\\left");
            AssertColored(result, "\\right");
            AssertColored(result, "\\center");
        }

        [Test]
        public void InterpolationInProse_ColorsBracesAndInnerExpression()
        {
            string result = DslSyntaxHighlighter.ToRichText("Alice: value {health + 1} now");

            AssertColored(result, "{");
            AssertColored(result, "}");
            AssertColored(result, "+");
        }

        [Test]
        public void InterpolationInProse_ColorsInnerKeywords()
        {
            string result = DslSyntaxHighlighter.ToRichText("> the door {not locked} opens");

            AssertColored(result, "not");
        }

        [Test]
        public void ConditionalChoiceOption_ColorsTextConditionAndTarget()
        {
            string result = DslSyntaxHighlighter.ToRichText("\"Yes\" if score >= 2 -> yes_label");

            AssertColored(result, "\"Yes\"");
            AssertColored(result, "if");
            AssertColored(result, ">=");
            AssertColored(result, "yes_label");
        }

        [Test]
        public void InlineComment_IsColoredAndCodeBeforeItStillHighlighted()
        {
            string result = DslSyntaxHighlighter.ToRichText("set hp = 3 // max");

            AssertColored(result, "set");
            AssertColored(result, "// max");
        }

        [Test]
        public void ProseText_DoesNotColorKeywordsOrOperators()
        {
            string result = DslSyntaxHighlighter.ToRichText("> and or not 1 < 2");

            AssertColored(result, ">");
            StringAssert.DoesNotMatch(@"<color=#[0-9A-Fa-f]{6}>and</color>", result);
            StringAssert.DoesNotMatch(@"<color=#[0-9A-Fa-f]{6}>or</color>", result);
            StringAssert.DoesNotMatch(@"<color=#[0-9A-Fa-f]{6}>not</color>", result);
        }
    }
}

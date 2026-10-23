using System.Linq;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class GraphDocumentParserTests
    {
        [Test]
        public void Parse_EmptyOrNullSource_ReturnsEmptyDocumentWithoutThrowing()
        {
            Assert.AreEqual(0, GraphDocumentParser.Parse(null).Nodes.Count);
            Assert.AreEqual(0, GraphDocumentParser.Parse(string.Empty).Nodes.Count);
        }

        [Test]
        public void Parse_SingleLabelWithBodyAndJump_ProducesOneNodeWithTrailingJump()
        {
            string source = "label start\nAlice: Hello!\njump ending\n";

            var doc = GraphDocumentParser.Parse(source);

            Assert.AreEqual(1, doc.Nodes.Count);
            var node = doc.Nodes[0];
            Assert.AreEqual("start", node.LabelName);
            Assert.AreEqual("Alice: Hello!", node.Body);
            Assert.AreEqual("ending", node.TrailingJumpTarget);
            Assert.IsFalse(node.TrailingIsGosub);
            Assert.IsFalse(node.EndsInReturn);
            CollectionAssert.IsEmpty(node.Choices);
        }

        [Test]
        public void Parse_TrailingGosub_SetsTrailingIsGosubTrue()
        {
            var doc = GraphDocumentParser.Parse("label a\ngosub helper\n");

            Assert.AreEqual("helper", doc.Nodes[0].TrailingJumpTarget);
            Assert.IsTrue(doc.Nodes[0].TrailingIsGosub);
        }

        [Test]
        public void Parse_TrailingReturn_SetsEndsInReturnTrue()
        {
            var doc = GraphDocumentParser.Parse("label a\nAlice: Bye!\nreturn\n");

            Assert.IsTrue(doc.Nodes[0].EndsInReturn);
            Assert.IsNull(doc.Nodes[0].TrailingJumpTarget);
            Assert.AreEqual("Alice: Bye!", doc.Nodes[0].Body);
        }

        [Test]
        public void Parse_CommentAfterTrailingJump_IsPreservedInBody_NotDropped()
        {
            string source = "label a\nAlice: Bye!\nreturn\n// dangling comment\n\nlabel b\nAlice: Hi!\n";

            var doc = GraphDocumentParser.Parse(source);

            Assert.IsTrue(doc.Nodes[0].EndsInReturn);
            StringAssert.Contains("// dangling comment", doc.Nodes[0].Body);
            Assert.IsNull(doc.Nodes[1].LeadingComment);
        }

        [Test]
        public void Parse_TrailingChoiceBlock_ExtractsAllOptionsWithExplicitIdAndImplicit()
        {
            string source = "label a\nAlice: Pick one.\nchoice\n  \"Yes\" @yes_opt -> good\n  \"No\" -> bad\n";

            var doc = GraphDocumentParser.Parse(source);

            var node = doc.Nodes[0];
            Assert.AreEqual("Alice: Pick one.", node.Body);
            Assert.AreEqual(2, node.Choices.Count);
            Assert.AreEqual("Yes", node.Choices[0].Text);
            Assert.AreEqual("yes_opt", node.Choices[0].ExplicitId);
            Assert.AreEqual("good", node.Choices[0].TargetLabel);
            Assert.AreEqual("No", node.Choices[1].Text);
            Assert.IsNull(node.Choices[1].ExplicitId);
            Assert.AreEqual("bad", node.Choices[1].TargetLabel);
        }

        [Test]
        public void Parse_BlockWithNoTrailingElement_LeavesTrailingFieldsNull_ForFallThrough()
        {
            string source = "label a\nAlice: Hi!\nlabel b\nAlice: Bye!\n";

            var doc = GraphDocumentParser.Parse(source);

            var first = doc.Nodes[0];
            Assert.IsNull(first.TrailingJumpTarget);
            Assert.IsFalse(first.EndsInReturn);
            CollectionAssert.IsEmpty(first.Choices);
            Assert.AreEqual("b", doc.GetFallThroughTarget(0));
        }

        [Test]
        public void Parse_LeadingCommentImmediatelyBeforeLabel_IsCapturedAndJoinedMultiline()
        {
            string source = "// first line\n// second line\nlabel a\nAlice: Hi!\n";

            var doc = GraphDocumentParser.Parse(source);

            Assert.AreEqual("first line\nsecond line", doc.Nodes[0].LeadingComment);
        }

        [Test]
        public void Parse_CommentSeparatedFromLabelByBlankLine_IsNotTreatedAsLeadingComment()
        {
            string source = "label a\nAlice: Hi!\n// orphan, stays in previous block's body\n\nlabel b\nAlice: Bye!\n";

            var doc = GraphDocumentParser.Parse(source);

            Assert.IsNull(doc.Nodes[1].LeadingComment);
            StringAssert.Contains("// orphan", doc.Nodes[0].Body);
        }

        [Test]
        public void Parse_ContentBeforeFirstLabel_BecomesUnlabeledLeadingNode()
        {
            string source = "set intro_seen = true\nlabel start\nAlice: Hi!\n";

            var doc = GraphDocumentParser.Parse(source);

            Assert.AreEqual(2, doc.Nodes.Count);
            Assert.IsNull(doc.Nodes[0].LabelName);
            Assert.AreEqual("set intro_seen = true", doc.Nodes[0].Body);
            Assert.AreEqual("start", doc.Nodes[1].LabelName);
        }

        [Test]
        public void Parse_NoContentBeforeFirstLabel_DoesNotEmitEmptyPreambleNode()
        {
            var doc = GraphDocumentParser.Parse("label start\nAlice: Hi!\n");

            Assert.AreEqual(1, doc.Nodes.Count);
            Assert.AreEqual("start", doc.Nodes[0].LabelName);
        }

        [Test]
        public void GetBrokenReferences_JumpAndChoiceToUndefinedLabel_AreBothReported()
        {
            string source = "label a\njump missing\nlabel b\nchoice\n  \"x\" -> also_missing\n";

            var doc = GraphDocumentParser.Parse(source);
            var broken = doc.GetBrokenReferences();

            Assert.AreEqual(2, broken.Count);
            Assert.IsTrue(broken.Any(r => r.SourceLabel == "a" && r.TargetLabel == "missing"));
            Assert.IsTrue(broken.Any(r => r.SourceLabel == "b" && r.TargetLabel == "also_missing"));
        }

        [Test]
        public void GetBrokenReferences_ValidTargets_ReportsNothing()
        {
            var doc = GraphDocumentParser.Parse("label a\njump b\nlabel b\nreturn\n");

            CollectionAssert.IsEmpty(doc.GetBrokenReferences());
        }

        [Test]
        public void GetUnreachableLabels_NodeWithNoIncomingReference_IsReported_ExceptTheFirstNode()
        {
            string source = "label start\nreturn\nlabel orphan\nreturn\n";

            var doc = GraphDocumentParser.Parse(source);

            CollectionAssert.AreEqual(new[] { "orphan" }, doc.GetUnreachableLabels());
        }

        [Test]
        public void GetUnreachableLabels_FallThroughTargetCountsAsReachable()
        {
            string source = "label start\nAlice: Hi!\nlabel next\nreturn\n";

            var doc = GraphDocumentParser.Parse(source);

            CollectionAssert.IsEmpty(doc.GetUnreachableLabels());
        }

        [Test]
        public void GetUnreachableLabels_GosubInMiddleOfBlock_CountsAsReference_AndBodyIsUnchanged()
        {
            string source = "label start\ngosub helper\nAlice: Back.\nreturn\nlabel helper\nreturn\n";

            var doc = GraphDocumentParser.Parse(source);

            CollectionAssert.IsEmpty(doc.GetUnreachableLabels());
            Assert.AreEqual("gosub helper\nAlice: Back.", doc.Nodes[0].Body);
            Assert.IsTrue(doc.Nodes[0].EndsInReturn);
        }

        [Test]
        public void GetUnreachableLabels_JumpInsideIf_CountsAsReference()
        {
            string source = "label start\nif seen == true\n  jump secret\nendif\nreturn\nlabel secret\nreturn\n";

            var doc = GraphDocumentParser.Parse(source);

            CollectionAssert.IsEmpty(doc.GetUnreachableLabels());
        }

        [Test]
        public void GetUnreachableLabels_ChoicesInsideIfElse_CountAsReferences()
        {
            string source =
                "label start\n" +
                "if seen == true\n" +
                "  choice\n" +
                "    \"Left\" -> go_left\n" +
                "else\n" +
                "  choice\n" +
                "    \"Right\" -> go_right\n" +
                "endif\n" +
                "return\n" +
                "label go_left\nreturn\n" +
                "label go_right\nreturn\n";

            var doc = GraphDocumentParser.Parse(source);

            CollectionAssert.IsEmpty(doc.GetUnreachableLabels());
            CollectionAssert.IsEmpty(doc.Nodes[0].Choices);
        }

        [Test]
        public void GetUnreachableLabels_ChoiceThatIsNotLastElement_CountsAsReference()
        {
            string source = "label start\nchoice\n  \"Go\" -> next\nset seen = true\nreturn\nlabel next\nreturn\n";

            var doc = GraphDocumentParser.Parse(source);

            CollectionAssert.IsEmpty(doc.GetUnreachableLabels());
        }

        [Test]
        public void GetBrokenReferences_UndefinedTargetsInBody_AreReported()
        {
            string source =
                "label start\n" +
                "gosub missing_sub\n" +
                "if seen == true\n" +
                "  choice\n" +
                "    \"x\" -> missing_choice\n" +
                "endif\n" +
                "return\n";

            var doc = GraphDocumentParser.Parse(source);
            var broken = doc.GetBrokenReferences();

            Assert.AreEqual(2, broken.Count);
            Assert.IsTrue(broken.Any(r => r.SourceLabel == "start" && r.TargetLabel == "missing_sub"));
            Assert.IsTrue(broken.Any(r => r.SourceLabel == "start" && r.TargetLabel == "missing_choice"));
        }

        [Test]
        public void GetReferencedLabels_ListsBodyAndTrailingTargetsOnceEach_InSourceOrder()
        {
            string source =
                "label start\n" +
                "// jump not_a_reference\n" +
                "gosub helper\n" +
                "if seen == true\n" +
                "  jump secret\n" +
                "endif\n" +
                "gosub helper\n" +
                "choice\n" +
                "  \"A\" -> a\n" +
                "  \"B\" @b_opt -> b\n";

            var node = GraphDocumentParser.Parse(source).Nodes[0];

            CollectionAssert.AreEqual(new[] { "helper", "secret", "a", "b" }, node.GetReferencedLabels());
        }
    }
}

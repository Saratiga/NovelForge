using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    // The branch graph is a structural view: each label is a node, and every jump/gosub/choice
    // target is an edge. These tests pin the statements the unified DslParser introduced —
    // 'gosub' arguments, if/elseif, while, for and conditional choice options — as sources of
    // those edges, while the node text stays the verbatim source lines.
    public class GraphDocumentParserExpressionTests
    {
        [Test]
        public void Parse_TrailingGosubWithArguments_ResolvesTheTargetLabelOnly()
        {
            string source = "label start\nAlice: Go.\ngosub helper(\"x\", 1)\n";

            GraphNode node = GraphDocumentParser.Parse(source).Nodes[0];

            Assert.AreEqual("helper", node.TrailingJumpTarget);
            Assert.IsTrue(node.TrailingIsGosub);
            Assert.AreEqual("Alice: Go.", node.Body);
        }

        [Test]
        public void GetReferencedLabels_GosubWithArguments_ListsOnlyTheLabelName()
        {
            string source = "label start\ngosub helper(\"x\")\nreturn\nlabel helper\nreturn\n";

            GraphNode node = GraphDocumentParser.Parse(source).Nodes[0];

            CollectionAssert.AreEqual(new[] { "helper" }, node.GetReferencedLabels());
        }

        [Test]
        public void GetUnreachableLabels_GosubWithArgumentsInBody_CountsTheTargetAsReachable()
        {
            string source = "label start\ngosub helper(\"x\")\nreturn\nlabel helper\nreturn\n";

            GraphDocument document = GraphDocumentParser.Parse(source);

            CollectionAssert.IsEmpty(document.GetUnreachableLabels());
        }

        [Test]
        public void GetReferencedLabels_IfElseifElseBranches_FindEveryTargetInSourceOrder()
        {
            string source =
                "label start\n" +
                "if flag == true\n" +
                "  jump alpha\n" +
                "elseif other == true\n" +
                "  gosub beta(\"v\")\n" +
                "else\n" +
                "  jump alpha\n" +
                "endif\n" +
                "jump gamma\n" +
                "label alpha\nend a\n" +
                "label beta\nend b\n" +
                "label gamma\nend g\n";

            GraphNode node = GraphDocumentParser.Parse(source).Nodes[0];

            CollectionAssert.AreEqual(new[] { "alpha", "beta", "gamma" }, node.GetReferencedLabels());
            StringAssert.Contains("elseif other == true", node.Body);
        }

        [Test]
        public void Parse_WhileLoopWithGosubArguments_KeepsTheLoopInBodyAndFindsItsTarget()
        {
            string source =
                "label start\n" +
                "while count < 3\n" +
                "  gosub tick(\"x\")\n" +
                "  set count = count + 1\n" +
                "endwhile\n" +
                "jump done\n" +
                "label tick\nreturn\n" +
                "label done\nend\n";

            GraphNode node = GraphDocumentParser.Parse(source).Nodes[0];

            CollectionAssert.AreEqual(new[] { "tick", "done" }, node.GetReferencedLabels());
            StringAssert.Contains("while count < 3", node.Body);
            StringAssert.Contains("endwhile", node.Body);
            Assert.AreEqual("done", node.TrailingJumpTarget);
        }

        [Test]
        public void Parse_ForLoopWithGosubArguments_KeepsTheLoopInBodyAndFindsItsTarget()
        {
            string source =
                "label start\n" +
                "for item in items\n" +
                "  gosub visit(item)\n" +
                "endfor\n" +
                "jump done\n" +
                "label visit\nreturn\n" +
                "label done\nend\n";

            GraphNode node = GraphDocumentParser.Parse(source).Nodes[0];

            CollectionAssert.AreEqual(new[] { "visit", "done" }, node.GetReferencedLabels());
            StringAssert.Contains("for item in items", node.Body);
            StringAssert.Contains("endfor", node.Body);
        }

        [Test]
        public void Parse_TrailingConditionalChoice_ExtractsOptionsAndTargets()
        {
            string source =
                "label start\n" +
                "Alice: Pick.\n" +
                "choice\n" +
                "  \"Yes\" if seen -> good\n" +
                "  \"No\" -> bad\n" +
                "label good\nend\n" +
                "label bad\nend\n";

            GraphNode node = GraphDocumentParser.Parse(source).Nodes[0];

            Assert.AreEqual("Alice: Pick.", node.Body);
            Assert.AreEqual(2, node.Choices.Count);
            Assert.AreEqual("Yes", node.Choices[0].Text);
            Assert.AreEqual("good", node.Choices[0].TargetLabel);
            Assert.AreEqual("No", node.Choices[1].Text);
            Assert.AreEqual("bad", node.Choices[1].TargetLabel);
            CollectionAssert.AreEqual(new[] { "good", "bad" }, node.GetReferencedLabels());
        }

        [Test]
        public void GetBrokenReferences_GosubWithArgumentsToUndefinedLabel_ReportsTheLabelNotTheCall()
        {
            string source = "label start\ngosub missing(\"x\")\nreturn\n";

            var broken = GraphDocumentParser.Parse(source).GetBrokenReferences();

            Assert.AreEqual(1, broken.Count);
            Assert.AreEqual("start", broken[0].SourceLabel);
            Assert.AreEqual("missing", broken[0].TargetLabel);
        }

        [Test]
        public void GetBrokenReferences_ConditionalChoiceToUndefinedLabel_IsReported()
        {
            string source = "label start\nchoice\n  \"Go\" if seen -> nowhere\n";

            var broken = GraphDocumentParser.Parse(source).GetBrokenReferences();

            Assert.AreEqual(1, broken.Count);
            Assert.AreEqual("nowhere", broken[0].TargetLabel);
        }

        [Test]
        public void GetFallThroughTarget_BlockEndingInIf_StillFallsThroughLikeBefore()
        {
            string source = "label start\nif seen == true\n  jump a\nendif\n\nlabel a\nend\n";

            GraphDocument document = GraphDocumentParser.Parse(source);

            Assert.AreEqual("a", document.GetFallThroughTarget(0));
            CollectionAssert.IsEmpty(document.Nodes[0].Choices);
        }

        [Test]
        public void Parse_IncludeAtTheTop_KeepsTheDirectiveAsOpaquePreambleText()
        {
            string source = "include \"shared/chars\"\nlabel start\nAlice: Hi.\nend good\n";

            GraphDocument document = GraphDocumentParser.Parse(source);

            Assert.AreEqual(2, document.Nodes.Count);
            Assert.IsNull(document.Nodes[0].LabelName);
            Assert.AreEqual("include \"shared/chars\"", document.Nodes[0].Body);
            Assert.AreEqual("start", document.Nodes[1].LabelName);
        }

        [Test]
        public void Parse_MalformedOptionLineOutsideChoice_DoesNotThrowAndKeepsItAsBody()
        {
            string source = "label a\n\"Go\" -> b\n\nlabel b\nreturn\n";

            GraphDocument document = GraphDocumentParser.Parse(source);

            Assert.AreEqual(2, document.Nodes.Count);
            Assert.AreEqual("\"Go\" -> b", document.Nodes[0].Body);
            CollectionAssert.IsEmpty(document.Nodes[0].Choices);
        }

        // The graph window rewrites the whole script on every structural edit. Recognising a
        // trailing gosub's arguments as arguments must not make them disappear from the file.
        [Test]
        public void Parse_TrailingGosubWithArguments_KeepsTheArgumentListThroughAFormatterRoundTrip()
        {
            string source = "label start\nAlice: Go.\ngosub helper(\"x\", 1)\n";

            string serialized = GraphDocumentFormatter.Serialize(GraphDocumentParser.Parse(source));

            Assert.AreEqual(source, serialized);
        }

        [Test]
        public void Parse_TrailingConditionalChoice_KeepsTheConditionThroughAFormatterRoundTrip()
        {
            string source =
                "label start\n" +
                "choice\n" +
                "  \"Yes\" if seen -> good\n" +
                "  \"No\" -> bad\n";

            string serialized = GraphDocumentFormatter.Serialize(GraphDocumentParser.Parse(source));

            Assert.AreEqual(source, serialized);
            GraphNode reparsed = GraphDocumentParser.Parse(serialized).Nodes[0];
            Assert.AreEqual(2, reparsed.Choices.Count);
            Assert.AreEqual("good", reparsed.Choices[0].TargetLabel);
            Assert.AreEqual("bad", reparsed.Choices[1].TargetLabel);
        }
    }
}

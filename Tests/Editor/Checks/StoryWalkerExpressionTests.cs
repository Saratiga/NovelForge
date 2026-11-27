using System;
using System.Diagnostics;
using System.Linq;
using NovelForge.Runtime;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    // The walker must play the expression language, not just the old literal conditions: choice
    // guards, if/while conditions and for loops whose iteration state has to survive a choice.
    public class StoryWalkerExpressionTests
    {
        private static NovelScript Compile(string source) => new ScriptCompiler().Compile(source);

        private static ScriptIssue[] Of(WalkResult result, ScriptIssueKind kind) =>
            result.Issues.Where(i => i.Kind == kind).ToArray();

        [Test]
        public void ChoiceIf_HidesTheOptionWhoseConditionIsFalse()
        {
            var result = StoryWalker.Explore(Compile(
                "label start\n" +
                "set flag = false\n" +
                "choice\n" +
                "\"Yes\" if flag -> a\n" +
                "\"No\" -> b\n" +
                "label a\nend a\n" +
                "label b\nend b\n"));

            Assert.That(result.Endings, Is.EquivalentTo(new[] { "b" }));
            Assert.That(result.Issues, Is.Empty);
        }

        [Test]
        public void IfExpression_ConditionChoosesTheBranch()
        {
            var result = StoryWalker.Explore(Compile(
                "label start\n" +
                "set n = 3\n" +
                "if n > 2 and not false\nend high\nelse\nend low\nendif\n"));

            Assert.That(result.Endings, Is.EquivalentTo(new[] { "high" }));
            Assert.That(result.Issues, Is.Empty);
        }

        [Test]
        public void WhileLoop_RunsToItsEnd()
        {
            var result = StoryWalker.Explore(Compile(
                "label start\n" +
                "set i = 0\n" +
                "while i < 3\nset i = i + 1\nendwhile\n" +
                "end done\n"));

            Assert.That(result.Endings, Is.EquivalentTo(new[] { "done" }));
            Assert.That(result.Issues, Is.Empty);
        }

        [Test]
        public void WhileLoopWithoutAChoice_IsReportedAsALoop()
        {
            var watch = Stopwatch.StartNew();

            var result = StoryWalker.Explore(
                Compile("label start\nwhile true\n> again\nendwhile\nend done\n"), maxStepsPerSegment: 200);

            Assert.That(Of(result, ScriptIssueKind.Loop), Is.Not.Empty);
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(10));
        }

        [Test]
        public void ForLoop_IteratesOverAList()
        {
            var result = StoryWalker.Explore(Compile(
                "label start\n" +
                "set total = 0\n" +
                "for x in [1, 2, 3]\nset total = total + x\nendfor\n" +
                "if total == 6\nend done\nelse\nend wrong\nendif\n"));

            Assert.That(result.Endings, Is.EquivalentTo(new[] { "done" }));
            Assert.That(result.Issues, Is.Empty);
        }

        [Test]
        public void ChoiceInsideForLoop_KeepsTheLoopVariableForEveryBranch()
        {
            var result = StoryWalker.Explore(Compile(
                "label start\n" +
                "set total = 0\n" +
                "for x in [1, 2]\n" +
                "choice\n\"Add\" -> add\n\"Skip\" -> skip\n" +
                "label add\nset total = total + x\n" +
                "label skip\n" +
                "endfor\n" +
                "if total == 3\nend done\nendif\n" +
                "end wrong\n"));

            Assert.That(result.Endings, Is.EquivalentTo(new[] { "done", "wrong" }));
            Assert.That(Of(result, ScriptIssueKind.DeadEnd), Is.Empty, string.Join("\n", result.Issues));
            Assert.That(Of(result, ScriptIssueKind.Loop), Is.Empty, string.Join("\n", result.Issues));
        }

        [Test]
        public void ChoiceInsideForLoop_SeesTheLoopVariableInItsConditions()
        {
            var result = StoryWalker.Explore(Compile(
                "label start\n" +
                "set total = 0\n" +
                "for x in [1, 2]\n" +
                "choice\n\"Add\" if x >= 1 -> add\n\"Never\" if x > 99 -> add\n" +
                "label add\nset total = total + x\n" +
                "endfor\n" +
                "if total == 3\nend done\nendif\n" +
                "end wrong\n"));

            Assert.That(result.Endings, Is.EquivalentTo(new[] { "done" }));
            Assert.That(Of(result, ScriptIssueKind.DeadEnd), Is.Empty, string.Join("\n", result.Issues));
        }

        [Test]
        public void BreakInsideWhile_LeavesTheLoop()
        {
            var result = StoryWalker.Explore(Compile(
                "label start\n" +
                "set i = 0\n" +
                "while i < 10\n" +
                "set i = i + 1\n" +
                "if i == 3\nbreak\nendif\n" +
                "endwhile\n" +
                "if i == 3\nend done\nendif\n" +
                "end wrong\n"));

            Assert.That(result.Endings, Is.EquivalentTo(new[] { "done" }));
            Assert.That(result.Issues, Is.Empty);
        }

        [Test]
        public void EndlessWhileThatAChoiceLeaves_IsNotReportedAsALoop()
        {
            var result = StoryWalker.Explore(Compile(
                "label hub\n" +
                "while true\n" +
                "choice\n\"Again\" -> hub\n\"Leave\" -> leave\n" +
                "endwhile\n" +
                "label leave\nend done\n"));

            Assert.That(result.Endings, Is.EquivalentTo(new[] { "done" }));
            Assert.That(Of(result, ScriptIssueKind.Loop), Is.Empty, string.Join("\n", result.Issues));
        }

        [Test]
        public void LoopDetection_StillFindsAJumpCycle()
        {
            var result = StoryWalker.Explore(Compile("label a\n> again\njump a\n"), maxStepsPerSegment: 200);

            Assert.That(Of(result, ScriptIssueKind.Loop), Is.Not.Empty);
        }
    }
}

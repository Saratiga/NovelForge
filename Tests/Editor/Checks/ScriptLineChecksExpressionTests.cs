using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    // The linter's new structural checks: statements the old line parser could not see, and calls
    // that only the AST knows about (unknown functions, gosub argument counts).
    public class ScriptLineChecksExpressionTests
    {
        private static IReadOnlyList<ScriptIssue> Find(string source) =>
            ScriptLineChecks.Find(source, null, null, null);

        private static ScriptIssue[] Of(IEnumerable<ScriptIssue> issues, ScriptIssueKind kind) =>
            issues.Where(i => i.Kind == kind).ToArray();

        [Test]
        public void BreakOutsideLoop_IsReported()
        {
            var issues = Find("label a\nbreak\nend good\n");

            Assert.That(Of(issues, ScriptIssueKind.BreakOutsideLoop).Select(i => i.Line), Is.EqualTo(new[] { 2 }));
        }

        [Test]
        public void ContinueOutsideLoop_IsReported()
        {
            var issues = Find("label a\ncontinue\nend good\n");

            Assert.That(Of(issues, ScriptIssueKind.ContinueOutsideLoop).Select(i => i.Line), Is.EqualTo(new[] { 2 }));
        }

        [Test]
        public void BreakAndContinueInsideWhileAndFor_AreNotReported()
        {
            string source =
                "label start\n" +
                "while true\nbreak\ncontinue\nendwhile\n" +
                "for x in [1]\nbreak\ncontinue\nendfor\n" +
                "end good\n";

            Assert.That(Find(source), Is.Empty, string.Join("\n", Find(source)));
        }

        [Test]
        public void ReturnValueOutsideFunction_IsReported()
        {
            var issues = Find("label a\nreturn 1\nend good\n");

            Assert.That(Of(issues, ScriptIssueKind.ReturnOutsideFunction).Select(i => i.Line), Is.EqualTo(new[] { 2 }));
        }

        [Test]
        public void ReturnValueInsideFunction_IsNotReported()
        {
            var issues = Find("function twice(n)\nreturn n * 2\nendfunction\nset x = twice(2)\nend good\n");

            Assert.That(Of(issues, ScriptIssueKind.ReturnOutsideFunction), Is.Empty);
        }

        [Test]
        public void UnknownFunction_IsReportedOnceAtItsLine()
        {
            var issues = Find("set x = mystery(1) + another(2)\nend good\n");

            Assert.That(Of(issues, ScriptIssueKind.UnknownFunction).Select(i => i.Message),
                Is.EqualTo(new[] { "unknown function 'mystery'", "unknown function 'another'" }));
            Assert.That(Of(issues, ScriptIssueKind.UnknownFunction).Select(i => i.Line), Is.EqualTo(new[] { 1, 1 }));
        }

        [Test]
        public void KnownBuiltinsAndUserFunctions_AreNotReported()
        {
            string source =
                "function twice(n)\nreturn n * 2\nendfunction\n" +
                "set a = twice(2)\nset b = abs(-1) + len(\"ab\")\nend good\n";

            Assert.That(Of(Find(source), ScriptIssueKind.UnknownFunction), Is.Empty);
        }

        [Test]
        public void GosubWithTooFewArguments_IsReported()
        {
            string source = "gosub greet(\"Vera\")\nend good\nlabel greet\nparams name, mood\nreturn\n";

            ScriptIssue issue = Of(Find(source), ScriptIssueKind.GosubArgumentCount).Single();

            Assert.That(issue.Line, Is.EqualTo(1));
            StringAssert.Contains("greet", issue.Message);
            StringAssert.Contains("1", issue.Message);
            StringAssert.Contains("2", issue.Message);
        }

        [Test]
        public void GosubWithTooManyArguments_IsReported()
        {
            string source = "gosub greet(\"Vera\", \"happy\")\nend good\nlabel greet\nparams name\nreturn\n";

            Assert.That(Of(Find(source), ScriptIssueKind.GosubArgumentCount), Has.Length.EqualTo(1));
        }

        [Test]
        public void GosubWithMatchingArguments_IsNotReported()
        {
            string source = "gosub greet(\"Vera\", \"happy\")\nend good\nlabel greet\nparams name, mood\nreturn\n";

            Assert.That(Of(Find(source), ScriptIssueKind.GosubArgumentCount), Is.Empty);
        }

        [Test]
        public void GosubWithoutParams_AndNoArguments_IsNotReported()
        {
            string source = "gosub intro\nend good\nlabel intro\n> Hello.\nreturn\n";

            Assert.That(Of(Find(source), ScriptIssueKind.GosubArgumentCount), Is.Empty);
        }

        [Test]
        public void IncludeStatement_DoesNotThrow()
        {
            var issues = Find("include \"chapter2.nfscript\"\nend good\n");

            Assert.That(issues, Is.Empty);
        }

        [Test]
        public void StructuralChecks_CombineWithTheExistingLineChecks()
        {
            var issues = Find("set x = mystery(1)\n> " + new string('a', 181) + "\nend good\n");

            Assert.That(issues.Select(i => i.Kind),
                Is.EquivalentTo(new[] { ScriptIssueKind.SetNeverRead, ScriptIssueKind.UnknownFunction, ScriptIssueKind.LongLine }));
        }

        [Test]
        public void Quick_SurfacesBreakOutsideLoop_WithoutADuplicateCompileError()
        {
            var issues = ScriptChecker.Quick("label a\nbreak\nend good\n", null);

            Assert.That(issues.Select(i => i.Kind), Is.EqualTo(new[] { ScriptIssueKind.BreakOutsideLoop }));
        }

        [Test]
        public void Quick_SurfacesReturnValueOutsideFunction_WithoutADuplicateCompileError()
        {
            var issues = ScriptChecker.Quick("label a\nreturn 1\nend good\n", null);

            Assert.That(issues.Select(i => i.Kind), Is.EqualTo(new[] { ScriptIssueKind.ReturnOutsideFunction }));
        }

        [Test]
        public void Quick_ReportsGosubArgumentMismatch_OnACompilingScript()
        {
            var issues = ScriptChecker.Quick(
                "gosub greet(\"Vera\")\nend good\nlabel greet\nparams name, mood\nreturn\n", null);

            Assert.That(issues.Select(i => i.Kind), Does.Contain(ScriptIssueKind.GosubArgumentCount));
        }

        [Test]
        public void Quick_ReportsUnknownFunction_OnACompilingScript()
        {
            var issues = ScriptChecker.Quick("set x = mystery(1)\nend good\n", null);

            Assert.That(issues.Select(i => i.Kind), Does.Contain(ScriptIssueKind.UnknownFunction));
        }

        [Test]
        public void Quick_IncludeStatement_IsACompileErrorRatherThanACrash()
        {
            IReadOnlyList<ScriptIssue> issues = null;

            Assert.DoesNotThrow(() => issues = ScriptChecker.Quick("include \"chapter2.nfscript\"\nend good\n", null));
            Assert.That(issues.Single().Kind, Is.EqualTo(ScriptIssueKind.CompileError));
        }

        [TestCase(ScriptIssueKind.BreakOutsideLoop)]
        [TestCase(ScriptIssueKind.ContinueOutsideLoop)]
        [TestCase(ScriptIssueKind.ReturnOutsideFunction)]
        [TestCase(ScriptIssueKind.UnknownFunction)]
        [TestCase(ScriptIssueKind.GosubArgumentCount)]
        public void NewStructuralKinds_BreakTheStory(ScriptIssueKind kind)
        {
            Assert.That(new ScriptIssue(1, kind, "message").IsError, Is.True);
        }
    }
}

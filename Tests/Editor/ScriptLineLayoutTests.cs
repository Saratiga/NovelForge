using System.IO;
using System.Linq;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class ScriptLineLayoutTests
    {
        private static float OneRow(string line) => 10f;

        // A domain reload keeps private strings and floats while the issues and layout they describe reset to empty, so
        // the window would claim "No problems." and draw from a null layout.
        [TestCase("_checkedText")]
        [TestCase("_layoutText")]
        [TestCase("_layoutWidth")]
        public void WhatDescribesTheCaches_DoesNotSurviveADomainReload(string name)
        {
            var field = typeof(NovelScriptEditorWindow).GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            Assert.IsTrue(field.IsNotSerialized, name);
        }

        [Test]
        public void EmptyText_IsOneLine()
        {
            var layout = ScriptLineLayout.Compute(string.Empty, OneRow);

            Assert.AreEqual(1, layout.Count);
            Assert.AreEqual(0f, layout[0].Top);
            Assert.AreEqual(10f, layout[0].Height);
        }

        [Test]
        public void EmptyLines_TakeARow_AndAreMeasuredAsOne()
        {
            string measured = null;
            var layout = ScriptLineLayout.Compute("a\n\nb", line =>
            {
                measured ??= line == "a" ? null : line;
                return 10f;
            });

            Assert.AreEqual(3, layout.Count);
            Assert.AreEqual(20f, layout[2].Top);
            Assert.AreEqual(" ", measured);
        }

        [Test]
        public void Crlf_AddsNoLineAndIsNotMeasured()
        {
            var seen = new System.Collections.Generic.List<string>();
            var layout = ScriptLineLayout.Compute("a\r\nb\r\n", line =>
            {
                seen.Add(line);
                return 10f;
            });

            Assert.AreEqual(3, layout.Count);
            CollectionAssert.AreEqual(new[] { "a", "b", " " }, seen);
        }

        [Test]
        public void WrappedLines_PushTheNextOnesDown()
        {
            var layout = ScriptLineLayout.Compute("short\nlong line\nshort", line => line.StartsWith("long") ? 30f : 10f);

            CollectionAssert.AreEqual(new[] { 0f, 10f, 40f }, layout.Select(l => l.Top));
            CollectionAssert.AreEqual(new[] { 10f, 30f, 10f }, layout.Select(l => l.Height));
        }

        [Test]
        public void MarkForLine_ErrorWinsOverWarning()
        {
            var issues = new[]
            {
                new ScriptIssue(2, ScriptIssueKind.LongLine, "long"),
                new ScriptIssue(2, ScriptIssueKind.MissingContent, "missing"),
                new ScriptIssue(3, ScriptIssueKind.LongLine, "long"),
            };

            Assert.AreEqual(ScriptLineMark.None, NovelScriptEditorWindow.MarkForLine(issues, 1));
            Assert.AreEqual(ScriptLineMark.Error, NovelScriptEditorWindow.MarkForLine(issues, 2));
            Assert.AreEqual(ScriptLineMark.Warning, NovelScriptEditorWindow.MarkForLine(issues, 3));
        }

        [Test]
        public void Summary_CountsBoth()
        {
            var issues = new[]
            {
                new ScriptIssue(1, ScriptIssueKind.CompileError, "e"),
                new ScriptIssue(2, ScriptIssueKind.LongLine, "w"),
                new ScriptIssue(3, ScriptIssueKind.LongChoice, "w"),
            };

            Assert.AreEqual("1 error, 2 warnings", NovelScriptEditorWindow.Summary(issues));
            Assert.AreEqual("No problems.", NovelScriptEditorWindow.Summary(new ScriptIssue[0]));
        }

        private static NovelScriptEditorWindow OpenWindow(string source, out string path)
        {
            path = Path.Combine(Path.GetTempPath(), "nf_marks_" + System.Guid.NewGuid() + ".nfscript");
            File.WriteAllText(path, source);
            return NovelScriptEditorWindow.Open(path);
        }

        [Test]
        public void Issues_WaitForTheTypingPause()
        {
            NovelScriptEditorWindow window = OpenWindow("> ok\nend good\n", out string path);
            try
            {
                window.UpdateIssues(100.0);
                Assert.IsEmpty(window.Issues, "a clean script");

                window.EditText("jump nowhere\n", 200.0);
                window.UpdateIssues(200.1);
                Assert.IsEmpty(window.Issues, "still typing");

                window.UpdateIssues(200.31);
                Assert.AreEqual(ScriptIssueKind.CompileError, window.Issues.Single().Kind);
            }
            finally
            {
                window.Close();
                File.Delete(path);
            }
        }

        [Test]
        public void Issues_APauseWithoutChange_DoesNotCheckAgain()
        {
            NovelScriptEditorWindow window = OpenWindow("> ok\nend good\n", out string path);
            try
            {
                Assert.IsTrue(window.UpdateIssues(100.0), "the first check");
                Assert.IsFalse(window.UpdateIssues(200.0));
            }
            finally
            {
                window.Close();
                File.Delete(path);
            }
        }

        [Test]
        public void BranchIssues_LastUntilTheNextEdit()
        {
            NovelScriptEditorWindow window = OpenWindow("> ok\nend good\n", out string path);
            try
            {
                window.UpdateIssues(100.0);
                window.ShowBranchIssues(new[] { new ScriptIssue(1, ScriptIssueKind.DeadEnd, "dead") });
                Assert.AreEqual(ScriptIssueKind.DeadEnd, window.Issues.Single().Kind);

                window.EditText("> ok\nend better\n", 200.0);
                window.UpdateIssues(200.31);

                Assert.IsEmpty(window.Issues);
            }
            finally
            {
                window.Close();
                File.Delete(path);
            }
        }
    }
}

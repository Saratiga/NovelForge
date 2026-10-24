using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;

namespace NovelForge.Editor.Tests
{
    public class ScriptCheckWindowTests
    {
        private static ScriptCheckReport Report() => new()
        {
            Issues = new[]
            {
                new ScriptIssue(3, ScriptIssueKind.LongLine, "200 characters"),
                new ScriptIssue(1, ScriptIssueKind.DeadEnd, "falls off"),
                new ScriptIssue(5, ScriptIssueKind.LongLine, "190 characters"),
                new ScriptIssue(2, ScriptIssueKind.CompileError, "bad"),
            },
            Endings = new Dictionary<string, int> { ["partner"] = 120, ["steamer"] = 0 },
            MinWords = 9000,
            AverageWords = 12300,
            MaxWords = 15000,
            ReadingMinutes = 82,
            CompletedRuns = 500,
        };

        [Test]
        public void Group_OrdersByKindAndOmitsEmpty()
        {
            var groups = ScriptCheckWindow.Group(Report());

            Assert.That(groups.Select(g => g.Kind),
                Is.EqualTo(new[] { ScriptIssueKind.CompileError, ScriptIssueKind.LongLine, ScriptIssueKind.DeadEnd }));
            Assert.That(groups[1].Issues.Select(i => i.Line), Is.EqualTo(new[] { 3, 5 }));
        }

        [Test]
        public void Summary_ListsEndingsWordsAndTime()
        {
            string summary = ScriptCheckWindow.Summary(Report());

            foreach (string part in new[] { "partner (120)", "steamer (0)", "min 9000", "avg 12300", "max 15000", "82 min" })
                StringAssert.Contains(part, summary);
        }

        [Test]
        public void Open_DoesNotThrow()
        {
            ScriptCheckWindow window = null;
            Assert.DoesNotThrow(() => window = EditorWindow.GetWindow<ScriptCheckWindow>());
            window.Close();
        }
    }
}

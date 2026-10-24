using System;
using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;

namespace NovelForge.Editor
{
    // Runs every script check a profile describes: compile, graph, line checks, the branch walk and random runs.
    public static class ScriptChecker
    {
        public static ScriptCheckReport Run(ScriptCheckProfile profile)
        {
            if (profile == null || profile.Script == null)
                return Only(new ScriptIssue(0, ScriptIssueKind.CompileError, "no script to check: the profile has none"));

            string source = profile.Script.Source ?? string.Empty;
            NovelScript script;
            try
            {
                script = new ScriptCompiler().Compile(source);
            }
            catch (ParseException e)
            {
                return Only(new ScriptIssue(e.LineNumber, ScriptIssueKind.CompileError, e.Reason));
            }

            var issues = new List<ScriptIssue>();
            issues.AddRange(GraphIssues(source));
            issues.AddRange(ScriptLineChecks.Find(source, profile.Characters, profile.Backgrounds, profile.Audio,
                profile.MaxLineLength, profile.MaxChoiceLength));

            WalkResult walk = StoryWalker.Explore(script);
            // One broken tail reached by many paths reports the same line many times; one row per place is enough.
            issues.AddRange(walk.Issues.GroupBy(i => (i.Line, i.Kind)).Select(g => g.First()));

            RunStats runs = StoryWalker.RandomRuns(script, profile.RandomRuns, profile.Seed);
            var endings = walk.Endings.ToDictionary(e => e, e => runs.EndingCounts.TryGetValue(e, out int n) ? n : 0);
            foreach (var pair in runs.EndingCounts)
                endings.TryAdd(pair.Key, pair.Value);

            return new ScriptCheckReport
            {
                Issues = issues.OrderBy(i => i.Line).ToList(),
                Endings = endings,
                MinWords = runs.MinWords,
                AverageWords = runs.AverageWords,
                MaxWords = runs.MaxWords,
                ReadingMinutes = profile.WordsPerMinute > 0
                    ? (int)Math.Round((double)runs.AverageWords / profile.WordsPerMinute, MidpointRounding.AwayFromZero)
                    : 0,
                CompletedRuns = runs.CompletedRuns,
            };
        }

        private static ScriptCheckReport Only(ScriptIssue issue) => new()
        {
            Issues = new[] { issue },
            Endings = new Dictionary<string, int>(),
        };

        private static IEnumerable<ScriptIssue> GraphIssues(string source)
        {
            GraphDocument graph = GraphDocumentParser.Parse(source);
            Dictionary<string, int> labelLines = LabelLines(source);
            int LineOf(string label) => label != null && labelLines.TryGetValue(label, out int line) ? line : 0;

            foreach (var (from, to) in graph.GetBrokenReferences())
                yield return new ScriptIssue(LineOf(from), ScriptIssueKind.BrokenReference, $"'{from ?? "start"}' goes to missing label '{to}'");
            foreach (string label in graph.GetUnreachableLabels())
                yield return new ScriptIssue(LineOf(label), ScriptIssueKind.UnreachableLabel, $"label '{label}' is never reached");
        }

        private static Dictionary<string, int> LabelLines(string source)
        {
            var lines = new Dictionary<string, int>();
            string[] text = source.Replace("\r", "").Split('\n');
            for (int i = 0; i < text.Length; i++)
            {
                if (DslGrammar.TryParseLabel(text[i].Trim(), out string name))
                    lines.TryAdd(name, i + 1);
            }
            return lines;
        }
    }
}

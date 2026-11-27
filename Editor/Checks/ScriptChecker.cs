using System;
using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using UnityEditor;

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
            IReadOnlyList<ScriptIssue> structural = ScriptLineChecks.Structural(source);
            NovelScript script;
            try
            {
                script = new NovelForge.Runtime.ScriptCompiler().Compile(source);
            }
            catch (ParseException e)
            {
                return new ScriptCheckReport
                {
                    Issues = WithCompileError(structural, e),
                    Endings = new Dictionary<string, int>(),
                };
            }

            var issues = new List<ScriptIssue>(StaticIssues(source, profile));

            WalkResult walk = StoryWalker.Explore(script);
            issues.AddRange(WalkIssues(walk));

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

        // Every check cheap enough to run while the author types: the compile, the graph and the line checks, in line
        // order. A script that does not compile has only that one issue. A null profile means the default limits and no
        // content id checks.
        public static IReadOnlyList<ScriptIssue> Quick(string source, ScriptCheckProfile profile)
        {
            source ??= string.Empty;
            IReadOnlyList<ScriptIssue> structural = ScriptLineChecks.Structural(source);
            try
            {
                new NovelForge.Runtime.ScriptCompiler().Compile(source);
            }
            catch (ParseException e)
            {
                return WithCompileError(structural, e);
            }
            return StaticIssues(source, profile).OrderBy(i => i.Line).ToList();
        }

        // The quick checks plus the walk over every branch (dead ends, loops), without the random runs: an endless loop
        // would cost each of them its whole step budget.
        public static IReadOnlyList<ScriptIssue> Branches(string source, ScriptCheckProfile profile)
        {
            source ??= string.Empty;
            IReadOnlyList<ScriptIssue> structural = ScriptLineChecks.Structural(source);
            NovelScript script;
            try
            {
                script = new NovelForge.Runtime.ScriptCompiler().Compile(source);
            }
            catch (ParseException e)
            {
                return WithCompileError(structural, e);
            }
            return StaticIssues(source, profile).Concat(WalkIssues(StoryWalker.Explore(script))).OrderBy(i => i.Line).ToList();
        }

        // A specific structural issue at the compile error's own line says more than the parser's
        // generic message (break outside a loop, return <value> outside a function); elsewhere the
        // compile error is still the reason the rest of the checks could not run.
        private static IReadOnlyList<ScriptIssue> WithCompileError(IReadOnlyList<ScriptIssue> structural, ParseException error)
        {
            var issues = new List<ScriptIssue>(structural);
            if (!issues.Any(i => i.Line == error.LineNumber))
                issues.Add(new ScriptIssue(error.LineNumber, ScriptIssueKind.CompileError, error.Reason));
            return issues.OrderBy(i => i.Line).ToList();
        }

        // One broken tail reached by many paths reports the same line many times; one row per place is enough.
        private static IEnumerable<ScriptIssue> WalkIssues(WalkResult walk) =>
            walk.Issues.GroupBy(i => (i.Line, i.Kind)).Select(g => g.First());

        // guid of a script asset -> its profile. Only successful lookups are cached, so a miss always
        // re-scans and a brand-new profile is found without any invalidation hook; a hit is verified
        // against the live object (a deleted profile turns into a null and the entry drops out, a
        // re-pointed profile mismatches its key) — so the cache heals itself on every project change.
        private static Dictionary<string, ScriptCheckProfile> _profileCache;

        internal static void InvalidateProfileCache() => _profileCache = null;

        // The first profile made for this script; null when there is none.
        public static ScriptCheckProfile FindProfile(NovelScriptAsset script)
        {
            if (script == null)
                return null;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script));
            if (guid.Length == 0)
                return null;
            _profileCache ??= new Dictionary<string, ScriptCheckProfile>();
            if (_profileCache.TryGetValue(guid, out var cached))
            {
                if (cached != null && cached.Script == script)
                    return cached;
                _profileCache.Remove(guid);
            }
            foreach (string profileGuid in AssetDatabase.FindAssets("t:ScriptCheckProfile"))
            {
                var profile = AssetDatabase.LoadAssetAtPath<ScriptCheckProfile>(AssetDatabase.GUIDToAssetPath(profileGuid));
                if (profile != null && profile.Script == script)
                {
                    _profileCache[guid] = profile;
                    return profile;
                }
            }
            return null;
        }

        private static IEnumerable<ScriptIssue> StaticIssues(string source, ScriptCheckProfile profile)
        {
            IEnumerable<ScriptIssue> lineIssues = profile == null
                ? ScriptLineChecks.Find(source, null, null, null)
                : ScriptLineChecks.Find(source, profile.Characters, profile.Backgrounds, profile.Audio, profile.MaxLineLength, profile.MaxChoiceLength);
            IEnumerable<ScriptIssue> issues = GraphIssues(source).Concat(lineIssues);
            return profile != null && profile.RequireLineIds ? issues.Concat(UnstampedIssues(source)) : issues;
        }

        private static IEnumerable<ScriptIssue> UnstampedIssues(string source) =>
            LineIdStamper.Unstamped(source).Select(e =>
                new ScriptIssue(e.Line, ScriptIssueKind.UnstampedLine, $"no @id; its automatic id '{e.Id}' moves when a line is added above it"));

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

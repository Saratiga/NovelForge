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

            NovelScriptAsset asset = profile.Script;
            string source = asset.Source ?? string.Empty;
            IReadOnlyList<ScriptIssue> structural = ScriptLineChecks.Structural(source);

            (ResolvedScript Resolved, NovelScript Script, List<LineIdEntry> Ids) compiled;
            try
            {
                compiled = ResolveAndCompile(asset, source);
            }
            catch (ParseException e)
            {
                return new ScriptCheckReport
                {
                    Issues = WithCompileError(structural, e),
                    Endings = new Dictionary<string, int>(),
                };
            }

            var issues = new List<ScriptIssue>(StaticIssues(compiled.Resolved, profile, compiled.Ids));

            WalkResult walk = StoryWalker.Explore(compiled.Script);
            issues.AddRange(WalkIssues(walk));

            RunStats runs = StoryWalker.RandomRuns(compiled.Script, profile.RandomRuns, profile.Seed);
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
            NovelScriptAsset asset = profile?.Script;
            IReadOnlyList<ScriptIssue> structural = ScriptLineChecks.Structural(source);
            (ResolvedScript Resolved, NovelScript Script, List<LineIdEntry> Ids) compiled;
            try
            {
                compiled = ResolveAndCompile(asset, source);
            }
            catch (ParseException e)
            {
                return WithCompileError(structural, e);
            }
            return StaticIssues(compiled.Resolved, profile, compiled.Ids).OrderBy(i => i.Line).ToList();
        }

        // The quick checks plus the walk over every branch (dead ends, loops), without the random runs: an endless loop
        // would cost each of them its whole step budget.
        public static IReadOnlyList<ScriptIssue> Branches(string source, ScriptCheckProfile profile)
        {
            source ??= string.Empty;
            NovelScriptAsset asset = profile?.Script;
            IReadOnlyList<ScriptIssue> structural = ScriptLineChecks.Structural(source);
            (ResolvedScript Resolved, NovelScript Script, List<LineIdEntry> Ids) compiled;
            try
            {
                compiled = ResolveAndCompile(asset, source);
            }
            catch (ParseException e)
            {
                return WithCompileError(structural, e);
            }
            return StaticIssues(compiled.Resolved, profile, compiled.Ids)
                .Concat(WalkIssues(StoryWalker.Explore(compiled.Script)))
                .OrderBy(i => i.Line).ToList();
        }

        // Resolves the entry against the asset's stored includes (or the bare compiler when there is no
        // asset) and lowers the merged script once, keeping the ids list the stamping checks read. Mirrors
        // NovelRunner.Reload's seam, so a just-typed include surfaces as a located ParseException, not a crash.
        private static (ResolvedScript Resolved, NovelScript Script, List<LineIdEntry> Ids) ResolveAndCompile(
            NovelScriptAsset asset, string source)
        {
            ResolvedScript resolved = asset != null
                ? asset.Resolve(source)
                : IncludeResolver.Resolve(source, null, null);
            var ids = new List<LineIdEntry>();
            NovelScript script = new NovelForge.Runtime.ScriptCompiler().Compile(resolved, ids);
            return (resolved, script, ids);
        }

        // A specific structural issue at the compile error's own line says more than the parser's
        // generic message (break outside a loop, return <value> outside a function); elsewhere the
        // compile error is still the reason the rest of the checks could not run.
        private static IReadOnlyList<ScriptIssue> WithCompileError(IReadOnlyList<ScriptIssue> structural, ParseException error)
        {
            var issues = new List<ScriptIssue>(structural);
            if (!issues.Any(i => i.Line == error.LineNumber))
                issues.Add(new ScriptIssue(error.LineNumber, ScriptIssueKind.CompileError, error.Reason, error.Source.File));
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

        private static IEnumerable<ScriptIssue> StaticIssues(ResolvedScript resolved, ScriptCheckProfile profile,
            IReadOnlyList<LineIdEntry> ids)
        {
            IEnumerable<ScriptIssue> lineIssues = profile == null
                ? ScriptLineChecks.Find(resolved, null, null, null)
                : ScriptLineChecks.Find(resolved, profile.Characters, profile.Backgrounds, profile.Audio, profile.MaxLineLength, profile.MaxChoiceLength);
            IEnumerable<ScriptIssue> issues = GraphIssues(resolved).Concat(lineIssues);
            return profile != null && profile.RequireLineIds ? issues.Concat(UnstampedIssues(resolved, ids)) : issues;
        }

        // Only the entry file's own lines are stamped; an included file's ids are written by stamping
        // that file, so the check reports the entry's unstamped lines only.
        private static IEnumerable<ScriptIssue> UnstampedIssues(ResolvedScript resolved, IReadOnlyList<LineIdEntry> ids)
        {
            string entryFile = resolved.Files.Count > 0 ? resolved.Files[0] : null;
            return ids
                .Where(e => !e.IsExplicit && (e.File == null
                    || string.Equals(e.File, entryFile, StringComparison.OrdinalIgnoreCase)))
                .Select(e => new ScriptIssue(e.Line, ScriptIssueKind.UnstampedLine,
                    $"no @id; its automatic id '{e.Id}' moves when a line is added above it", e.File));
        }

        private static ScriptCheckReport Only(ScriptIssue issue) => new()
        {
            Issues = new[] { issue },
            Endings = new Dictionary<string, int>(),
        };

        private static IEnumerable<ScriptIssue> GraphIssues(ResolvedScript resolved)
        {
            Dictionary<string, (string File, int Line)> labelLines = LabelLines(resolved);
            int LineOf(string label) => label != null && labelLines.TryGetValue(label, out var loc) ? loc.Line : 0;
            string FileOf(string label) => label != null && labelLines.TryGetValue(label, out var loc) ? loc.File : null;

            foreach (var (from, to) in GraphDocumentParser.BrokenReferences(resolved))
                yield return new ScriptIssue(LineOf(from), ScriptIssueKind.BrokenReference,
                    $"'{from ?? "start"}' goes to missing label '{to}'", FileOf(from));
            foreach (string label in GraphDocumentParser.UnreachableLabels(resolved))
                yield return new ScriptIssue(LineOf(label), ScriptIssueKind.UnreachableLabel,
                    $"label '{label}' is never reached", FileOf(label));
        }

        private static Dictionary<string, (string File, int Line)> LabelLines(ResolvedScript resolved)
        {
            var lines = new Dictionary<string, (string, int)>(StringComparer.Ordinal);
            foreach (Statement statement in resolved.Parsed.Statements)
            {
                if (statement is LabelStatement label)
                    lines.TryAdd(label.Name, (label.Source.File, label.Source.Line));
            }
            return lines;
        }
    }
}

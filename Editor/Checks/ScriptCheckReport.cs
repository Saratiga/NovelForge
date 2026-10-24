using System.Collections.Generic;

namespace NovelForge.Editor
{
    public sealed class ScriptCheckReport
    {
        public IReadOnlyList<ScriptIssue> Issues;
        // Every ending the walk found, with how many random runs reached it (possibly 0).
        public IReadOnlyDictionary<string, int> Endings;
        public int MinWords, AverageWords, MaxWords, ReadingMinutes, CompletedRuns;
    }
}

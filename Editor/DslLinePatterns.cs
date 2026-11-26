using System.Text.RegularExpressions;
using NovelForge.Runtime;

namespace NovelForge.Editor
{
    // Line classifiers that predate the unified DslParser. The runtime compiler no longer uses
    // them (it lowers ParsedScript); the remaining editor tools still do until Tasks 11-14 move
    // them onto DslParser, so the patterns live here unchanged.
    internal static class DslLinePatterns
    {
        private const string Identifier = DslGrammar.Identifier;

        public static readonly Regex DialogueLine = new($@"^({Identifier}):\s+(.+)$", RegexOptions.Compiled);

        // "> text [@id]" - a narrator line: no speaker name, no actor sprite.
        public static readonly Regex NarrationLine = new(@"^>(.*)$", RegexOptions.Compiled);
        public static readonly Regex SetLine = new($@"^set\s+({Identifier})\s*(=|\+=|-=)\s*(.+)$", RegexOptions.Compiled);
        public static readonly Regex IfLine = new($@"^if\s+({Identifier})\s*(==|!=|>=|<=|>|<)\s*(.+)$", RegexOptions.Compiled);

        // Groups: 1 option text (without quotes), 2 explicit id (without '@'), 3 target label.
        public static readonly Regex ChoiceOptionLine = new($@"^""([^""]*)""(?:\s*@({Identifier}))?\s*->\s*({Identifier})$", RegexOptions.Compiled);
    }
}

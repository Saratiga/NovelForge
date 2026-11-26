using System;
using System.Collections.Generic;
using NovelForge.Runtime;

namespace NovelForge.Editor
{
    // The variables a script names in 'set' and 'if' lines, for the tables of the Story Debugger.
    public static class ScriptVariables
    {
        // Remembers the last scan, for a window that asks on every Layout.
        internal sealed class Cached
        {
            private string _source;
            private IReadOnlyList<(string Name, Type Type)> _found;

            public IReadOnlyList<(string Name, Type Type)> Find(string source)
            {
                if (_found == null || source != _source)
                {
                    _source = source;
                    _found = ScriptVariables.Find(source);
                }
                return _found;
            }
        }

        // In first-seen order. A name given literals of different types keeps the first type; a literal that does
        // not parse says nothing about the type, so the name waits for the next one.
        public static IReadOnlyList<(string Name, Type Type)> Find(string source)
        {
            var found = new List<(string Name, Type Type)>();
            var seen = new HashSet<string>();
            foreach (string raw in (source ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                var match = DslLinePatterns.SetLine.Match(line);
                if (!match.Success)
                    match = DslLinePatterns.IfLine.Match(line);
                if (!match.Success)
                    continue;
                if (ScriptCompiler.TryParseLiteral(match.Groups[3].Value.Trim(), out object value) && seen.Add(match.Groups[1].Value))
                    found.Add((match.Groups[1].Value, value.GetType()));
            }
            return found;
        }
    }
}

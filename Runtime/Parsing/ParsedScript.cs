using System.Collections.Generic;

namespace NovelForge.Runtime
{
    // The parse result of one script file. Statements is the executable top-level flow;
    // Functions holds the bodies of 'function' declarations; Includes lists every include
    // in source order (the same IncludeStatement also appears in Statements).
    public sealed class ParsedScript
    {
        public IReadOnlyList<Statement> Statements { get; }
        public IReadOnlyDictionary<string, FunctionDefinition> Functions { get; }
        public IReadOnlyList<IncludeStatement> Includes { get; }

        public ParsedScript(
            IReadOnlyList<Statement> statements,
            IReadOnlyDictionary<string, FunctionDefinition> functions,
            IReadOnlyList<IncludeStatement> includes)
        {
            Statements = statements;
            Functions = functions;
            Includes = includes;
        }
    }
}

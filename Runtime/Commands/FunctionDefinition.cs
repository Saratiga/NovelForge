using System.Collections.Generic;

namespace NovelForge.Runtime
{
    // A user-defined function ('function name(params) ... endfunction'). It is not a Command:
    // the body is a list of pure statements executed synchronously by ScriptFunctionEvaluator.
    // The parser rejects impure statements (dialogue, choice, jump, commands, ...) so a function
    // can be evaluated without touching the runtime.
    public sealed class FunctionDefinition
    {
        public string Name;
        public IReadOnlyList<string> Params;
        public IReadOnlyList<Statement> Body;
        public SourceRef Source;
    }
}

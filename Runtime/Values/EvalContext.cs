using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    /// <summary>
    /// Read/write view over script variables used by expression evaluation (spec §3.5, §4.1).
    ///
    /// Reads look in the innermost local frame first, then in the global store; a missing name
    /// evaluates to <c>null</c> (spec §3.1). Writes go to the local frame only when the name was
    /// declared there (<c>local</c>/<c>params</c>); every other write goes to the globals.
    ///
    /// <see cref="Functions"/> is the script's function registry, so an expression can call a
    /// script-defined function; it is optional because expression-only callers have no script.
    /// </summary>
    public class EvalContext
    {
        public EvalContext(
            VariableStore globals,
            ScriptScopeStack scopes,
            IReadOnlyDictionary<string, FunctionDefinition> functions = null)
        {
            Globals = globals ?? throw new ArgumentNullException(nameof(globals));
            Scopes = scopes ?? new ScriptScopeStack();
            Functions = functions;
        }

        public VariableStore Globals { get; }
        public ScriptScopeStack Scopes { get; }
        public IReadOnlyDictionary<string, FunctionDefinition> Functions { get; }

        public object GetVariable(string name)
        {
            if (name == null)
                throw new ArgumentNullException(nameof(name));
            object value = Scopes.TryGet(name, out object local)
                ? local
                : Globals.TryGet(name, out object global) ? global : null;
            return NormalizeNumber(value);
        }

        // The language has one numeric type (double, spec §3.1); values from old saves and from
        // JSON deserialization may still be boxed int/long/float, so reads present them as double.
        private static object NormalizeNumber(object value) => value switch
        {
            int i => (double)i,
            long l => (double)l,
            float f => (double)f,
            _ => value,
        };

        public void SetVariable(string name, object value)
        {
            if (name == null)
                throw new ArgumentNullException(nameof(name));
            if (Scopes.IsDeclared(name))
                Scopes.Set(name, value);
            else
                Globals.Set(name, value);
        }
    }
}

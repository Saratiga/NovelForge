using System;

namespace NovelForge.Runtime
{
    /// <summary>
    /// Read/write view over script variables used by expression evaluation (spec §3.5, §4.1).
    ///
    /// Reads look in the innermost local frame first, then in the global store; a missing name
    /// evaluates to <c>null</c> (spec §3.1). Writes go to the local frame only when the name was
    /// declared there (<c>local</c>/<c>params</c>); every other write goes to the globals.
    /// </summary>
    public class EvalContext
    {
        public EvalContext(VariableStore globals, ScriptScopeStack scopes)
        {
            Globals = globals ?? throw new ArgumentNullException(nameof(globals));
            Scopes = scopes ?? new ScriptScopeStack();
        }

        public VariableStore Globals { get; }
        public ScriptScopeStack Scopes { get; }

        public object GetVariable(string name)
        {
            if (name == null)
                throw new ArgumentNullException(nameof(name));
            return Scopes.TryGet(name, out object value)
                ? value
                : Globals.TryGet(name, out object global) ? global : null;
        }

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

using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    /// <summary>
    /// Stack of local scope frames used while evaluating a script (spec §3.5, §4.4).
    ///
    /// Parameters and declared <c>local</c> names live in their frame; every other variable lives
    /// in the global <see cref="VariableStore"/>. This is the minimal form introduced with the
    /// expression evaluator: a later task connects it to gosub calls and save snapshots.
    /// </summary>
    public class ScriptScopeStack
    {
        private readonly List<Dictionary<string, object>> _frames = new List<Dictionary<string, object>>();

        /// <summary>Pushes a fresh, empty local frame.</summary>
        public void Push() => _frames.Add(new Dictionary<string, object>());

        /// <summary>Pops the top local frame.</summary>
        public void Pop()
        {
            if (_frames.Count == 0)
                throw new InvalidOperationException("Cannot pop an empty scope stack.");
            _frames.RemoveAt(_frames.Count - 1);
        }

        /// <summary>Declares <paramref name="name"/> in the top frame, initially null.</summary>
        public void Declare(string name)
        {
            if (name == null)
                throw new ArgumentNullException(nameof(name));
            TopFrame()[name] = null;
        }

        /// <summary>Reads <paramref name="name"/>, searching frames from the innermost outwards.</summary>
        public bool TryGet(string name, out object value)
        {
            for (int i = _frames.Count - 1; i >= 0; i--)
            {
                if (_frames[i].TryGetValue(name, out value))
                    return true;
            }
            value = null;
            return false;
        }

        /// <summary>Writes <paramref name="name"/> into the top frame.</summary>
        public void Set(string name, object value)
        {
            if (name == null)
                throw new ArgumentNullException(nameof(name));
            TopFrame()[name] = value;
        }

        // EvalContext writes to a local only when it was declared in the *top* frame (spec §3.5);
        // names declared in outer frames are not written by inner scopes.
        internal bool IsDeclared(string name) =>
            _frames.Count > 0 && _frames[_frames.Count - 1].ContainsKey(name);

        private Dictionary<string, object> TopFrame()
        {
            if (_frames.Count == 0)
                throw new InvalidOperationException("No active scope frame.");
            return _frames[_frames.Count - 1];
        }
    }
}

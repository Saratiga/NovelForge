using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    public class VariableStore
    {
        private readonly Dictionary<string, object> _values = new();

        public void Set(string name, object value) => _values[name] = value;

        public bool TryGet(string name, out object value) => _values.TryGetValue(name, out value);

        public int GetInt(string name) => _values.TryGetValue(name, out var v) ? Convert.ToInt32(v) : 0;

        public float GetFloat(string name) => _values.TryGetValue(name, out var v) ? Convert.ToSingle(v) : 0f;

        public bool GetBool(string name) => _values.TryGetValue(name, out var v) ? Convert.ToBoolean(v) : false;

        public string GetString(string name) => _values.TryGetValue(name, out var v) ? v.ToString() : string.Empty;

        /// <summary>
        /// Reads a numeric variable for the DSL. Unlike the compatibility helpers above this does
        /// not fall back to a default: a missing or non-numeric value raises EvaluationException.
        /// Boxed int/float are accepted because existing commands and saves may still store them.
        /// </summary>
        public double GetNumber(string name)
        {
            if (!_values.TryGetValue(name, out var value))
                throw new EvaluationException($"Variable '{name}' is not set.");

            switch (value)
            {
                case double d: return d;
                case int i: return i;
                case float f: return f;
                case long l: return l;
                default:
                    throw new EvaluationException($"Variable '{name}' is not a number.");
            }
        }

        public IReadOnlyDictionary<string, object> Export() => new Dictionary<string, object>(_values);

        public void Import(IReadOnlyDictionary<string, object> values)
        {
            _values.Clear();
            if (values == null)
                return;
            foreach (var pair in values)
                _values[pair.Key] = pair.Value;
        }
    }
}

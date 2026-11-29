using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;

namespace NovelForge.Runtime
{
    public sealed class EvaluationException : Exception
    {
        public SourceRef Source { get; internal set; }
        public EvaluationException(string message) : base(message) { }
    }

    public static class ValueOps
    {
        private static readonly JsonSerializerSettings ValueSettings = new JsonSerializerSettings
        {
            Converters = { new ScriptValueConverter() },
        };

        public static double AsNumber(object value)
        {
            if (value is double d) return d;
            throw new EvaluationException($"Expected a number, got {TypeName(value)}.");
        }

        public static object Add(object l, object r)
        {
            if (l is double ld && r is double rd) return ld + rd;
            if (l is string ls && r is string rs) return ls + rs;
            if (l is List<object> ll && r is List<object> rl)
            {
                var result = new List<object>(ll.Count + rl.Count);
                result.AddRange(ll);
                result.AddRange(rl);
                return result;
            }
            throw new EvaluationException($"Cannot add {TypeName(l)} and {TypeName(r)}.");
        }

        public static object Subtract(object l, object r) => AsNumber(l) - AsNumber(r);

        public static object Multiply(object l, object r) => AsNumber(l) * AsNumber(r);

        public static object Divide(object l, object r)
        {
            double divisor = AsNumber(r);
            if (divisor == 0d) throw new EvaluationException("Division by zero.");
            return AsNumber(l) / divisor;
        }

        public static object Modulo(object l, object r)
        {
            double divisor = AsNumber(r);
            if (divisor == 0d) throw new EvaluationException("Modulo by zero.");
            return AsNumber(l) % divisor;
        }

        public static object Negate(object v) => -AsNumber(v);

        public static object Not(object v) => !AsBool(v);

        public static object And(object l, object r) => AsBool(l) && AsBool(r);

        public static object Or(object l, object r) => AsBool(l) || AsBool(r);

        public static object Equal(object l, object r)
        {
            if (ReferenceEquals(l, r)) return true; // null == null, or the very same value
            if (l == null || r == null) return false; // null == x is false
            if (l.GetType() != r.GetType()) return false; // different types are never equal
            return l switch
            {
                double dl => dl == (double)r,
                string s => string.Equals(s, (string)r, StringComparison.Ordinal),
                bool b => b == (bool)r,
                _ => l.Equals(r),
            };
        }

        public static object NotEqual(object l, object r) => !(bool)Equal(l, r);

        public static object Less(object l, object r) => Compare(l, r) < 0;

        public static object LessOrEqual(object l, object r) => Compare(l, r) <= 0;

        public static object Greater(object l, object r) => Compare(l, r) > 0;

        public static object GreaterOrEqual(object l, object r) => Compare(l, r) >= 0;

        public static string ValueToString(object value)
        {
            switch (value)
            {
                case null: return string.Empty;
                case double d: return d.ToString(CultureInfo.InvariantCulture);
                case bool b: return b ? "true" : "false";
                case string s: return s;
                case List<object>:
                case Dictionary<string, object>:
                    return JsonConvert.SerializeObject(value, ValueSettings);
                default: return value.ToString();
            }
        }

        public static bool AsBool(object v)
        {
            if (v is bool b) return b;
            throw new EvaluationException("Expected a bool.");
        }

        private static int Compare(object l, object r)
        {
            if (l is double ld && r is double rd) return ld.CompareTo(rd);
            if (l is string ls && r is string rs) return string.CompareOrdinal(ls, rs);
            throw new EvaluationException($"Cannot order {TypeName(l)} and {TypeName(r)}.");
        }

        private static string TypeName(object v) => v == null ? "null" : v.GetType().Name;

        // A recursive copy of a script value: containers come out detached, scalars as they are.
        // Scripts can build reference cycles (set x = [1], then set x[0] = x), so the visited map
        // makes the copy isomorphic: a cycle stays a cycle and shared containers stay shared.
        public static object DeepCopy(object value) =>
            DeepCopy(value, new Dictionary<object, object>(ReferenceComparer.Instance));

        // Every value deep-copied — the variables of a rollback record.
        public static Dictionary<string, object> DeepCopy(IReadOnlyDictionary<string, object> values)
        {
            var visited = new Dictionary<object, object>(ReferenceComparer.Instance);
            var copy = new Dictionary<string, object>(values?.Count ?? 0);
            if (values == null)
                return copy;
            visited[values] = copy;
            foreach (var pair in values)
                copy[pair.Key] = DeepCopy(pair.Value, visited);
            return copy;
        }

        private static object DeepCopy(object value, Dictionary<object, object> visited)
        {
            switch (value)
            {
                case List<object> list:
                    if (visited.TryGetValue(list, out object copiedList))
                        return copiedList;
                    var listCopy = new List<object>(list.Count);
                    visited[list] = listCopy;
                    foreach (object item in list)
                        listCopy.Add(DeepCopy(item, visited));
                    return listCopy;
                case Dictionary<string, object> map:
                    if (visited.TryGetValue(map, out object copiedMap))
                        return copiedMap;
                    var mapCopy = new Dictionary<string, object>(map.Count);
                    visited[map] = mapCopy;
                    foreach (var pair in map)
                        mapCopy[pair.Key] = DeepCopy(pair.Value, visited);
                    return mapCopy;
                default:
                    return value;
            }
        }

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public bool Equals(object x, object y) => ReferenceEquals(x, y);

            public int GetHashCode(object obj) =>
                System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }
    }
}

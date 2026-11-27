using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    /// <summary>
    /// Static registry of the DSL's built-in functions (spec §3.3). A switch statement keeps the
    /// registry AOT/IL2CPP-safe: no reflection and no delegate bookkeeping.
    ///
    /// <see cref="TryInvoke"/> returns false when the name is not a built-in so the caller can
    /// fall back to a script-defined function; a known function with bad arguments raises
    /// <see cref="EvaluationException"/>.
    /// </summary>
    public static class BuiltinFunctions
    {
        private static readonly Random Rng = new Random();
        private static readonly object RngGate = new object();

        public static bool IsBuiltin(string name)
        {
            switch (name)
            {
                case "random":
                case "randomf":
                case "len":
                case "abs":
                case "min":
                case "max":
                case "floor":
                case "ceil":
                case "round":
                case "int":
                case "float":
                case "str":
                case "bool":
                case "has":
                case "get":
                    return true;
                default:
                    return false;
            }
        }

        public static bool TryInvoke(string name, object[] args, out object result)
        {
            if (args == null)
                args = Array.Empty<object>();

            switch (name)
            {
                case "random": result = RandomInt(args); return true;
                case "randomf": result = RandomFloat(args); return true;
                case "len": result = Length(args); return true;
                case "abs": result = Math.Abs(OneNumber(args, "abs")); return true;
                case "min":
                {
                    (double a, double b) = TwoNumbers(args, "min");
                    result = Math.Min(a, b);
                    return true;
                }
                case "max":
                {
                    (double a, double b) = TwoNumbers(args, "max");
                    result = Math.Max(a, b);
                    return true;
                }
                case "floor": result = Math.Floor(OneNumber(args, "floor")); return true;
                case "ceil": result = Math.Ceiling(OneNumber(args, "ceil")); return true;
                case "round": result = Math.Round(OneNumber(args, "round"), MidpointRounding.AwayFromZero); return true;
                case "int": result = ToInt(args); return true;
                case "float": result = OneNumber(args, "float"); return true;
                case "str": result = ToStr(args); return true;
                case "bool": result = ToBool(args); return true;
                case "has": result = Has(args); return true;
                case "get": result = Get(args); return true;
                default:
                    result = null;
                    return false;
            }
        }

        private static object RandomInt(object[] args)
        {
            if (args.Length != 2)
                throw new EvaluationException($"random() expects 2 arguments, got {args.Length}.");

            double min = ValueOps.AsNumber(args[0]);
            double max = ValueOps.AsNumber(args[1]);
            double low = Math.Ceiling(min);
            double high = Math.Floor(max);
            if (low > high)
                throw new EvaluationException($"random() needs a non-empty range, got [{min}, {max}].");

            // [low, high] inclusive; NextDouble() < 1, so floor gives high at most.
            return low + Math.Floor(NextDouble() * (high - low + 1d));
        }

        private static object RandomFloat(object[] args)
        {
            if (args.Length != 2)
                throw new EvaluationException($"randomf() expects 2 arguments, got {args.Length}.");

            double min = ValueOps.AsNumber(args[0]);
            double max = ValueOps.AsNumber(args[1]);
            if (min > max)
                throw new EvaluationException($"randomf() needs min <= max, got [{min}, {max}].");
            if (min == max)
                return min;

            // [min, max): NextDouble() < 1, so the result never reaches max.
            return min + NextDouble() * (max - min);
        }

        private static object Length(object[] args)
        {
            if (args.Length != 1)
                throw new EvaluationException($"len() expects 1 argument, got {args.Length}.");

            switch (args[0])
            {
                case string text: return (double)text.Length;
                case List<object> list: return (double)list.Count;
                case Dictionary<string, object> map: return (double)map.Count;
                case null: throw new EvaluationException("len() expects a string, list or map, got null.");
                default:
                    throw new EvaluationException($"len() expects a string, list or map, got {args[0].GetType().Name}.");
            }
        }

        private static object ToInt(object[] args)
        {
            if (args.Length != 1)
                throw new EvaluationException($"int() expects 1 argument, got {args.Length}.");
            return Math.Truncate(ValueOps.AsNumber(args[0]));
        }

        private static object ToStr(object[] args)
        {
            if (args.Length != 1)
                throw new EvaluationException($"str() expects 1 argument, got {args.Length}.");
            return ValueOps.ValueToString(args[0]);
        }

        // Explicit conversion used by authors as bool(x); operators still reject non-bools.
        private static object ToBool(object[] args)
        {
            if (args.Length != 1)
                throw new EvaluationException($"bool() expects 1 argument, got {args.Length}.");

            switch (args[0])
            {
                case null: return false;
                case bool value: return value;
                case double number: return number != 0d;
                case string text: return text.Length > 0;
                case List<object> list: return list.Count > 0;
                case Dictionary<string, object> map: return map.Count > 0;
                default:
                    throw new EvaluationException($"bool() cannot convert {args[0].GetType().Name}.");
            }
        }

        private static object Has(object[] args)
        {
            if (args.Length != 2)
                throw new EvaluationException($"has() expects 2 arguments, got {args.Length}.");

            if (args[0] is List<object> list)
            {
                foreach (object candidate in list)
                {
                    if ((bool)ValueOps.Equal(candidate, args[1]))
                        return true;
                }
                return false;
            }

            if (args[0] is Dictionary<string, object> map)
                return args[1] is string key && map.ContainsKey(key);

            throw new EvaluationException($"has() expects a list or map, got {Describe(args[0])}.");
        }

        private static object Get(object[] args)
        {
            if (args.Length != 2)
                throw new EvaluationException($"get() expects 2 arguments, got {args.Length}.");
            if (!(args[0] is Dictionary<string, object> map))
                throw new EvaluationException($"get() expects a map, got {Describe(args[0])}.");
            if (!(args[1] is string key))
                throw new EvaluationException($"get() expects a string key, got {Describe(args[1])}.");

            return map.TryGetValue(key, out object value) ? value : null;
        }

        private static double OneNumber(object[] args, string name)
        {
            if (args.Length != 1)
                throw new EvaluationException($"{name}() expects 1 argument, got {args.Length}.");
            return ValueOps.AsNumber(args[0]);
        }

        private static (double, double) TwoNumbers(object[] args, string name)
        {
            if (args.Length != 2)
                throw new EvaluationException($"{name}() expects 2 arguments, got {args.Length}.");
            return (ValueOps.AsNumber(args[0]), ValueOps.AsNumber(args[1]));
        }

        private static double NextDouble()
        {
            lock (RngGate)
                return Rng.NextDouble();
        }

        private static string Describe(object value) => value == null ? "null" : value.GetType().Name;
    }
}

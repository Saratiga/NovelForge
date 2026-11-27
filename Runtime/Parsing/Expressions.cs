using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    public enum UnaryOp
    {
        Negate,
        Not
    }

    public enum BinaryOp
    {
        Add,
        Subtract,
        Multiply,
        Divide,
        Modulo,
        Equal,
        NotEqual,
        Less,
        LessOrEqual,
        Greater,
        GreaterOrEqual,
        And,
        Or
    }

    // A parsed expression. Evaluation lives in the nodes, backed by ValueOps.
    public interface IExpression
    {
        object Evaluate(EvalContext ctx);
    }

    public sealed class LiteralExpression : IExpression
    {
        public object Value { get; }

        public LiteralExpression(object value) => Value = value;

        public object Evaluate(EvalContext ctx) => Value;
    }

    public sealed class VariableExpression : IExpression
    {
        public string Name { get; }

        public VariableExpression(string name) => Name = name;

        public object Evaluate(EvalContext ctx) => ctx.GetVariable(Name);
    }

    public sealed class UnaryExpression : IExpression
    {
        public UnaryOp Op { get; }
        public IExpression Operand { get; }

        public UnaryExpression(UnaryOp op, IExpression operand)
        {
            Op = op;
            Operand = operand;
        }

        public object Evaluate(EvalContext ctx)
        {
            object operand = Operand.Evaluate(ctx);
            switch (Op)
            {
                case UnaryOp.Negate: return ValueOps.Negate(operand);
                case UnaryOp.Not: return ValueOps.Not(operand);
                default: throw new EvaluationException($"Unhandled unary operator '{Op}'.");
            }
        }
    }

    public sealed class BinaryExpression : IExpression
    {
        public BinaryOp Op { get; }
        public IExpression Left { get; }
        public IExpression Right { get; }

        public BinaryExpression(BinaryOp op, IExpression left, IExpression right)
        {
            Op = op;
            Left = left;
            Right = right;
        }

        public object Evaluate(EvalContext ctx)
        {
            // and/or short-circuit: the right operand is not evaluated when the left decides.
            switch (Op)
            {
                case BinaryOp.And: return EvaluateAnd(ctx);
                case BinaryOp.Or: return EvaluateOr(ctx);
            }

            object left = Left.Evaluate(ctx);
            object right = Right.Evaluate(ctx);

            switch (Op)
            {
                case BinaryOp.Add: return ValueOps.Add(left, right);
                case BinaryOp.Subtract: return ValueOps.Subtract(left, right);
                case BinaryOp.Multiply: return ValueOps.Multiply(left, right);
                case BinaryOp.Divide: return ValueOps.Divide(left, right);
                case BinaryOp.Modulo: return ValueOps.Modulo(left, right);
                case BinaryOp.Equal: return ValueOps.Equal(left, right);
                case BinaryOp.NotEqual: return ValueOps.NotEqual(left, right);
                case BinaryOp.Less: return ValueOps.Less(left, right);
                case BinaryOp.LessOrEqual: return ValueOps.LessOrEqual(left, right);
                case BinaryOp.Greater: return ValueOps.Greater(left, right);
                case BinaryOp.GreaterOrEqual: return ValueOps.GreaterOrEqual(left, right);
                default: throw new EvaluationException($"Unhandled binary operator '{Op}'.");
            }
        }

        private object EvaluateAnd(EvalContext ctx)
        {
            if (!ValueOps.AsBool(Left.Evaluate(ctx)))
                return false;
            return ValueOps.AsBool(Right.Evaluate(ctx));
        }

        private object EvaluateOr(EvalContext ctx)
        {
            if (ValueOps.AsBool(Left.Evaluate(ctx)))
                return true;
            return ValueOps.AsBool(Right.Evaluate(ctx));
        }
    }

    public sealed class IndexExpression : IExpression
    {
        public IExpression Target { get; }
        public IExpression Index { get; }

        public IndexExpression(IExpression target, IExpression index)
        {
            Target = target;
            Index = index;
        }

        public object Evaluate(EvalContext ctx)
        {
            object target = Target.Evaluate(ctx);
            object index = Index.Evaluate(ctx);

            switch (target)
            {
                case List<object> list:
                    return IndexList(list, index);
                case Dictionary<string, object> map:
                    return IndexMap(map, index);
                case null:
                    throw new EvaluationException("Cannot index null.");
                default:
                    throw new EvaluationException($"Cannot index a value of type {target.GetType().Name}.");
            }
        }

        private static object IndexList(List<object> list, object index)
        {
            double position = ValueOps.AsNumber(index);
            if (position != Math.Truncate(position))
                throw new EvaluationException($"List index must be a whole number, got {ValueOps.ValueToString(index)}.");
            if (position < 0 || position >= list.Count)
                throw new EvaluationException(
                    $"List index {ValueOps.ValueToString(index)} is out of range (0..{list.Count - 1}).");
            return list[(int)position];
        }

        private static object IndexMap(Dictionary<string, object> map, object index)
        {
            if (!(index is string key))
                throw new EvaluationException($"Map key must be a string, got {Describe(index)}.");
            return map.TryGetValue(key, out object value) ? value : null;
        }

        private static string Describe(object value) => value == null ? "null" : value.GetType().Name;
    }

    public sealed class MemberExpression : IExpression
    {
        public IExpression Target { get; }
        public string Member { get; }

        public MemberExpression(IExpression target, string member)
        {
            Target = target;
            Member = member;
        }

        public object Evaluate(EvalContext ctx)
        {
            object target = Target.Evaluate(ctx);

            // "map.key" is sugar for "map[\"key\"]"; a missing key reads as null.
            if (target is Dictionary<string, object> map)
                return map.TryGetValue(Member, out object value) ? value : null;

            if (target == null)
                throw new EvaluationException($"Cannot read member '{Member}' of null.");
            throw new EvaluationException($"Cannot read member '{Member}' of a value of type {target.GetType().Name}.");
        }
    }

    // A call. Target is the receiver for "receiver.name(args)" and null for a plain function call;
    // Name is the called function's name.
    public sealed class CallExpression : IExpression
    {
        public string Name { get; }
        public IReadOnlyList<IExpression> Args { get; }
        public object Target { get; }

        public CallExpression(string name, IReadOnlyList<IExpression> args, object target = null)
        {
            Name = name;
            Args = args;
            Target = target;
        }

        public object Evaluate(EvalContext ctx)
        {
            var args = new object[Args.Count];
            for (int i = 0; i < args.Length; i++)
                args[i] = Args[i].Evaluate(ctx);

            // Built-ins first; then script-defined functions from the surrounding script.
            if (BuiltinFunctions.TryInvoke(Name, args, out object result))
                return result;

            if (ctx.Functions != null && ctx.Functions.TryGetValue(Name, out FunctionDefinition function))
                return ScriptFunctionEvaluator.Evaluate(function, args, ctx);

            throw new EvaluationException($"Unknown function '{Name}'.");
        }
    }

    public sealed class ListLiteralExpression : IExpression
    {
        public IReadOnlyList<IExpression> Items { get; }

        public ListLiteralExpression(IReadOnlyList<IExpression> items) => Items = items;

        public object Evaluate(EvalContext ctx)
        {
            var result = new List<object>(Items.Count);
            foreach (IExpression item in Items)
                result.Add(item.Evaluate(ctx));
            return result;
        }
    }

    public sealed class MapLiteralExpression : IExpression
    {
        public IReadOnlyList<(string key, IExpression value)> Entries { get; }

        public MapLiteralExpression(IReadOnlyList<(string key, IExpression value)> entries) => Entries = entries;

        public object Evaluate(EvalContext ctx)
        {
            var result = new Dictionary<string, object>(Entries.Count, StringComparer.Ordinal);
            foreach (var entry in Entries)
                result[entry.key] = entry.value.Evaluate(ctx);
            return result;
        }
    }
}

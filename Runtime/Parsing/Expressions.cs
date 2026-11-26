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

    // A parsed expression. Evaluation lives in the interpreter (a later task), not in the nodes.
    public interface IExpression
    {
        object Evaluate(EvalContext ctx);
    }

    public sealed class LiteralExpression : IExpression
    {
        public object Value { get; }

        public LiteralExpression(object value) => Value = value;

        public object Evaluate(EvalContext ctx) => throw new NotImplementedException();
    }

    public sealed class VariableExpression : IExpression
    {
        public string Name { get; }

        public VariableExpression(string name) => Name = name;

        public object Evaluate(EvalContext ctx) => throw new NotImplementedException();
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

        public object Evaluate(EvalContext ctx) => throw new NotImplementedException();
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

        public object Evaluate(EvalContext ctx) => throw new NotImplementedException();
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

        public object Evaluate(EvalContext ctx) => throw new NotImplementedException();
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

        public object Evaluate(EvalContext ctx) => throw new NotImplementedException();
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

        public object Evaluate(EvalContext ctx) => throw new NotImplementedException();
    }

    public sealed class ListLiteralExpression : IExpression
    {
        public IReadOnlyList<IExpression> Items { get; }

        public ListLiteralExpression(IReadOnlyList<IExpression> items) => Items = items;

        public object Evaluate(EvalContext ctx) => throw new NotImplementedException();
    }

    public sealed class MapLiteralExpression : IExpression
    {
        public IReadOnlyList<(string key, IExpression value)> Entries { get; }

        public MapLiteralExpression(IReadOnlyList<(string key, IExpression value)> entries) => Entries = entries;

        public object Evaluate(EvalContext ctx) => throw new NotImplementedException();
    }
}

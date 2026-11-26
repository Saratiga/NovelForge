using System;
using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    // "set <lvalue> <op> <expr>": evaluates the right-hand side and writes it through the
    // target's member/index path (spec §3.4, §4.5).
    public class SetVariableCommand : Command
    {
        private readonly LValue _target;
        private readonly AssignOp _op;
        private readonly IExpression _value;

        public SetVariableCommand(LValue target, AssignOp op, IExpression value)
        {
            _target = target ?? throw new ArgumentNullException(nameof(target));
            _op = op;
            _value = value ?? throw new ArgumentNullException(nameof(value));
        }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            EvalContext ctx = ContextOf(context);
            try
            {
                object value = Numeric(_value.Evaluate(ctx));
                if (_op != AssignOp.Assign)
                    value = Apply(_op, Numeric(Read(ctx)), value);
                Write(ctx, value);
            }
            catch (EvaluationException e)
            {
                ReportRuntimeError(pointer, e);
            }
            yield break;
        }

        private static object Apply(AssignOp op, object left, object right) => op switch
        {
            AssignOp.Add => ValueOps.Add(left, right),
            AssignOp.Subtract => ValueOps.Subtract(left, right),
            AssignOp.Multiply => ValueOps.Multiply(left, right),
            AssignOp.Divide => ValueOps.Divide(left, right),
            AssignOp.Modulo => ValueOps.Modulo(left, right),
            _ => throw new EvaluationException($"Unhandled assignment operator '{op}'."),
        };

        // Expressions produce doubles, but variables restored from old saves may still hold int/float/long.
        private static object Numeric(object value) => value switch
        {
            int i => (double)i,
            float f => (double)f,
            long l => (double)l,
            _ => value,
        };

        private object Read(EvalContext ctx)
        {
            object current = ctx.GetVariable(_target.Name);
            foreach (object key in _target.Path)
                current = Child(current, key);
            return current;
        }

        private void Write(EvalContext ctx, object value)
        {
            if (_target.Path.Count == 0)
            {
                ctx.SetVariable(_target.Name, value);
                return;
            }

            object container = ctx.GetVariable(_target.Name);
            for (int i = 0; i < _target.Path.Count - 1; i++)
                container = Child(container, _target.Path[i]);
            AssignChild(container, _target.Path[_target.Path.Count - 1], value);
        }

        private static object Child(object container, object key)
        {
            switch (container)
            {
                case List<object> list when key is int index:
                    if (index < 0 || index >= list.Count)
                        throw new EvaluationException($"List index {index} is out of range (0..{list.Count - 1}).");
                    return list[index];
                case Dictionary<string, object> map when key is string name:
                    return map.TryGetValue(name, out object value) ? value : null;
                case null:
                    throw new EvaluationException($"Cannot assign through '{key}' of a null value.");
                default:
                    throw new EvaluationException(
                        $"Cannot assign through '{key}' of a value of type {container.GetType().Name}.");
            }
        }

        private static void AssignChild(object container, object key, object value)
        {
            switch (container)
            {
                case List<object> list when key is int index:
                    if (index < 0 || index >= list.Count)
                        throw new EvaluationException($"List index {index} is out of range (0..{list.Count - 1}).");
                    list[index] = value;
                    return;
                case Dictionary<string, object> map when key is string name:
                    map[name] = value;
                    return;
                case null:
                    throw new EvaluationException($"Cannot assign through '{key}' of a null value.");
                default:
                    throw new EvaluationException(
                        $"Cannot assign through '{key}' of a value of type {container.GetType().Name}.");
            }
        }
    }
}

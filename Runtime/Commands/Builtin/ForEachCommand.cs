using System;
using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    // "for <name> in <expr>": takes the next item of the iterable on each pass and binds it to
    // the loop variable; when the iterable is exhausted it jumps to ExitIndex. The compiler emits
    // a JumpCommand back here after the body. Iteration state lives in the command (spec §4.5).
    public class ForEachCommand : Command
    {
        private readonly string _variableName;
        private readonly IExpression _iterable;

        public int ExitIndex { get; internal set; }

        private IReadOnlyList<object> _items;
        private int _index;

        public ForEachCommand(string variableName, IExpression iterable, int exitIndex)
        {
            _variableName = variableName ?? throw new ArgumentNullException(nameof(variableName));
            _iterable = iterable ?? throw new ArgumentNullException(nameof(iterable));
            ExitIndex = exitIndex;
        }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            EvalContext ctx = ContextOf(context);
            try
            {
                if (_items == null)
                    _items = Iterable(_iterable.Evaluate(ctx));

                if (_index >= _items.Count)
                {
                    _items = null;
                    _index = 0;
                    pointer.Current = ExitIndex;
                    yield break;
                }

                ctx.SetVariable(_variableName, _items[_index]);
                _index++;
            }
            catch (EvaluationException e)
            {
                ReportRuntimeError(pointer, e);
            }
            yield break;
        }

        private static IReadOnlyList<object> Iterable(object value)
        {
            if (value is List<object> list)
                return list;
            throw new EvaluationException(
                value == null ? "Cannot iterate null." : $"Cannot iterate a value of type {value.GetType().Name}.");
        }
    }
}

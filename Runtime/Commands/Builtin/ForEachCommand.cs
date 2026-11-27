using System;
using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    // "for <name> in <expr>": takes the next item of the iterable on each pass and binds it to
    // the loop variable; when the iterable is exhausted it jumps to ExitIndex. The compiler emits
    // a JumpCommand back here after the body. Iteration state lives in the command (spec §4.5).
    //
    // The loop variable is loop-local (Ruling 15): the first pass pushes a scope frame and
    // declares the variable in it, so a write through EvalContext targets that frame instead of
    // the globals. The compiler's PopScopeCommand pops the frame on natural exit and on 'break'.
    public class ForEachCommand : Command
    {
        private readonly string _variableName;
        private readonly IExpression _iterable;

        public int ExitIndex { get; internal set; }

        private IReadOnlyList<object> _items;
        private int _index;

        // The walker snapshots a choice inside a loop, so the iteration state must travel with
        // every branch it expands. These are editor-only (InternalsVisibleTo) helpers; saves do
        // not carry loop state.
        internal readonly struct IterationState
        {
            public readonly IReadOnlyList<object> Items;
            public readonly int Index;

            public IterationState(IReadOnlyList<object> items, int index)
            {
                Items = items;
                Index = index;
            }
        }

        internal IterationState CaptureState() => new IterationState(_items, _index);

        internal void RestoreState(IterationState state)
        {
            _items = state.Items;
            _index = state.Index;
        }

        // Re-entry must start from scratch: the compiler's PopScopeCommand calls this on every exit
        // (natural exhaustion and 'break' alike), so a later pass pushes a fresh frame and reads the
        // iterable again instead of continuing mid-list and writing the loop variable to the globals.
        internal void ResetIteration()
        {
            _items = null;
            _index = 0;
        }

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
                {
                    // Read the iterable before declaring the variable, so "for x in x" still sees
                    // the x that is in scope on entry.
                    _items = Iterable(_iterable.Evaluate(ctx));
                    _index = 0;
                    context.Scopes.Push();
                    context.Scopes.Declare(_variableName);
                }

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

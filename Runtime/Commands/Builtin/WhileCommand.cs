using System;
using System.Collections;

namespace NovelForge.Runtime
{
    // "while <expr>": the loop head. A true condition lets the body run (the pointer advances
    // into it); a false condition exits the loop. The compiler emits a JumpCommand back here
    // after the body, and points break/continue at the loop's head/exit indexes.
    public class WhileCommand : Command
    {
        private readonly IExpression _condition;

        public int ExitIndex { get; internal set; }

        public WhileCommand(IExpression condition, int exitIndex)
        {
            _condition = condition ?? throw new ArgumentNullException(nameof(condition));
            ExitIndex = exitIndex;
        }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            bool condition;
            try
            {
                condition = ValueOps.AsBool(_condition.Evaluate(ContextOf(context)));
            }
            catch (EvaluationException e)
            {
                ReportRuntimeError(pointer, e);
                yield break;
            }

            if (!condition)
                pointer.Current = ExitIndex;
            yield break;
        }
    }
}

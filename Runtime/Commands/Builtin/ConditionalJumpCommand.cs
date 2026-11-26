using System;
using System.Collections;

namespace NovelForge.Runtime
{
    // "if <expr>": a bool condition decides whether the body runs; a false condition jumps to
    // the next branch (or past the block). The condition is evaluated in the current scope.
    public class ConditionalJumpCommand : Command
    {
        private readonly IExpression _condition;

        public int FalseTargetIndex { get; internal set; }

        public ConditionalJumpCommand(IExpression condition, int falseTargetIndex)
        {
            _condition = condition ?? throw new ArgumentNullException(nameof(condition));
            FalseTargetIndex = falseTargetIndex;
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
                pointer.Current = FalseTargetIndex;
            yield break;
        }
    }
}

using System;
using System.Collections;

namespace NovelForge.Runtime
{
    // A call used as a statement: the expression is evaluated for its effect and the value is
    // discarded (spec §4.5). It goes through CallExpression.Evaluate — no evaluator bypass.
    public class CallFunctionCommand : Command
    {
        private readonly IExpression _call;

        public CallFunctionCommand(IExpression call)
        {
            _call = call ?? throw new ArgumentNullException(nameof(call));
        }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            try
            {
                _call.Evaluate(ContextOf(context));
            }
            catch (EvaluationException e)
            {
                ReportRuntimeError(pointer, e);
            }
            yield break;
        }
    }
}

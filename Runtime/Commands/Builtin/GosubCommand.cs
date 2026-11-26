using System;
using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    public class GosubCommand : Command
    {
        private readonly IReadOnlyList<string> _paramNames;
        private readonly IReadOnlyList<IExpression> _args;

        public int TargetIndex { get; internal set; }

        public GosubCommand(int targetIndex, IReadOnlyList<string> paramNames = null, IReadOnlyList<IExpression> args = null)
        {
            TargetIndex = targetIndex;
            _paramNames = paramNames ?? Array.Empty<string>();
            _args = args ?? Array.Empty<IExpression>();
        }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (_args.Count > 0)
            {
                // TODO(Task 8): evaluate the arguments in the caller's scope, push a local frame and
                // bind _paramNames to those values before jumping. Binding is not wired yet.
                throw new NotImplementedException("gosub arguments need the scope-frame runtime.");
            }

            pointer.Push(pointer.Current + 1);
            pointer.Current = TargetIndex;
            yield break;
        }
    }
}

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
            var values = new object[_args.Count];
            try
            {
                // Arguments are evaluated in the caller's scope, before the new frame is pushed.
                var caller = new EvalContext(context.Variables, context.Scopes);
                for (int i = 0; i < _args.Count; i++)
                    values[i] = _args[i].Evaluate(caller);
            }
            catch (EvaluationException e)
            {
                ReportRuntimeError(pointer, e);
                yield break;
            }

            // Ruling 17: the compile-time argument check is a later linter task, so the runtime
            // refuses a call with more arguments than the target label declares. The compiler
            // stores the label's 'params' and 'local' names together; the names past the arguments
            // are its 'local' declarations and stay null.
            if (_args.Count > _paramNames.Count)
            {
                ReportRuntimeError(pointer,
                    $"gosub argument count mismatch: {_args.Count} supplied, " +
                    $"{_paramNames.Count} declared by the target label.");
                yield break;
            }

            // Record the caller's scope depth for the matching 'return', for calls with and
            // without parameters: a zero-parameter call pushes no frame, and return must then
            // leave the caller's frames (a 'for' loop's, for example) untouched.
            context.GosubFrameDepths.Push(context.Scopes.Frames.Count);

            // A label without params or locals keeps the pre-parameter behaviour: no frame.
            if (_paramNames.Count == 0)
            {
                context.GosubFrames.Push(null);
                pointer.Push(pointer.Current + 1);
                pointer.Current = TargetIndex;
                yield break;
            }

            context.Scopes.Push();
            context.GosubFrames.Push(context.Scopes.Frames[context.Scopes.Frames.Count - 1]);
            for (int i = 0; i < _paramNames.Count; i++)
            {
                context.Scopes.Declare(_paramNames[i]);
                if (i < values.Length)
                    context.Scopes.Set(_paramNames[i], values[i]);
            }

            pointer.Push(pointer.Current + 1);
            pointer.Current = TargetIndex;
        }
    }
}

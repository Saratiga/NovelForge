using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    public abstract class Command
    {
        public string SourceComment { get; set; }

        // Where the command was compiled from. The compiler fills this in; runtime errors report its line.
        public SourceRef Source { get; set; }

        public abstract IEnumerator Execute(StoryContext context, IStoryPointer pointer);

        // The expression view the commands evaluate through: globals plus the active local frames.
        protected static EvalContext ContextOf(StoryContext context) =>
            new EvalContext(context.Variables, context.Scopes);

        // A runtime evaluation error never escapes playback: it is logged with the command's source line
        // and finishes the run, as spec §4.1/§7 require.
        protected void ReportRuntimeError(IStoryPointer pointer, EvaluationException error)
        {
            Debug.LogError($"NovelForge: runtime error at line {Source.Line}: {error.Message}");
            pointer.Current = NovelScript.FinishedOffset;
        }
    }
}

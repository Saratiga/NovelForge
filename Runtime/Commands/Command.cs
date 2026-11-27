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

        // The expression view the commands evaluate through: globals plus the active local frames,
        // and the script's functions so an expression can call one (Ruling 20).
        protected static EvalContext ContextOf(StoryContext context) =>
            new EvalContext(context.Variables, context.Scopes, context.Functions);

        // A runtime evaluation error never escapes playback: it is logged with the command's source line
        // and finishes the run, as spec §4.1/§7 require.
        protected void ReportRuntimeError(IStoryPointer pointer, EvaluationException error) =>
            ReportRuntimeError(pointer, error.Message);

        // Same policy for a runtime error that is not an EvaluationException (for example a
        // translation whose '{...}' placeholder does not parse).
        protected void ReportRuntimeError(IStoryPointer pointer, string message)
        {
            // A merged (include) script's commands carry their own file; a single-file script's do not.
            string location = string.IsNullOrEmpty(Source.File)
                ? $"line {Source.Line}"
                : $"{Source.File}({Source.Line},{Source.Column})";
            Debug.LogError($"NovelForge: runtime error at {location}: {message}");
            pointer.Current = NovelScript.FinishedOffset;
        }
    }
}

using System.Collections;

namespace NovelForge.Runtime
{
    // "end <ending>": names the ending and finishes the story, from a subroutine too.
    public class EndCommand : Command
    {
        public EndCommand(string endingName) => EndingName = endingName;

        public string EndingName { get; }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            context.Ending = EndingName;
            context.Progress?.MarkEnding(EndingName);
            // Any index past the last command finishes playback, whatever the call stack holds.
            pointer.Current = int.MaxValue;
            yield break;
        }
    }
}

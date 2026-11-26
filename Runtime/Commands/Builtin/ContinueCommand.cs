using System.Collections;

namespace NovelForge.Runtime
{
    // "continue": jumps to the innermost loop's next iteration (the loop head for while,
    // the ForEachCommand for for). The compiler knows that target when it emits the command.
    public class ContinueCommand : Command
    {
        public int TargetIndex { get; internal set; }

        public ContinueCommand(int targetIndex) => TargetIndex = targetIndex;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            pointer.Current = TargetIndex;
            yield break;
        }
    }
}

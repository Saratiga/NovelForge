using System.Collections;

namespace NovelForge.Runtime
{
    // "break": leaves the innermost loop. The compiler resolves its target when the loop closes.
    public class BreakCommand : Command
    {
        public int TargetIndex { get; internal set; }

        public BreakCommand(int targetIndex) => TargetIndex = targetIndex;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            pointer.Current = TargetIndex;
            yield break;
        }
    }
}

using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class ReturnCommand : Command
    {
        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            // A 'gosub' binds its parameters and 'local' names in a frame; restore the caller's
            // scope depth so that frame (and any loop frame opened inside the gosub) is dropped,
            // while a frame the caller itself owns -- a 'for' loop's -- survives (spec §3.6).
            int callerDepth = context.Scopes.Frames.Count;
            if (context.GosubFrameDepths.Count > 0)
                callerDepth = context.GosubFrameDepths.Pop();
            // The two gosub stacks are pushed together by GosubCommand; each guard keeps a
            // hand-built or older restore from throwing here.
            if (context.GosubFrames.Count > 0)
                context.GosubFrames.Pop();
            while (context.Scopes.Frames.Count > callerDepth)
                context.Scopes.Pop();

            if (pointer.TryPop(out int returnIndex))
            {
                pointer.Current = returnIndex;
            }
            else
            {
                Debug.LogError("NovelForge: 'return' with an empty call stack — ending playback.");
                // Any index >= Commands.Count marks playback finished; MaxValue is a
                // safe sentinel here since ReturnCommand has no reference to the script length.
                pointer.Current = int.MaxValue;
            }
            yield break;
        }
    }
}

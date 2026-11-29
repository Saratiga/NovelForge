using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime.Tests
{
    public static class CoroutineTestUtil
    {
        public static void RunToCompletion(IEnumerator routine)
        {
            while (routine.MoveNext())
            {
                if (routine.Current is IEnumerator nested)
                    RunToCompletion(nested);
            }
        }

        // Follows the yielded chain down to the first real frame wait, resuming a parent whose nested
        // routine finishes — what Unity's coroutine engine does within one frame. EditMode's coroutine
        // engine stops at the first nested yield, so tests drive a run with this by hand.
        public static void StepToTheFirstSuspension(IEnumerator chain)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(chain);
            while (stack.Count > 0)
            {
                IEnumerator current = stack.Peek();
                if (!current.MoveNext())
                {
                    stack.Pop();
                    continue;
                }
                if (current.Current is IEnumerator nested)
                {
                    stack.Push(nested);
                    continue;
                }
                // A real wait (the line on screen): the frame ends with the chain suspended here.
                return;
            }
        }
    }
}

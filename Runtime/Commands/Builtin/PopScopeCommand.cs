using System.Collections;

namespace NovelForge.Runtime
{
    // Pops the loop-local scope frame a 'for' loop pushed for its variable. The compiler emits it
    // right after the loop's back-jump; both a natural exit and 'break' land here, so the loop
    // variable never leaks into the globals (spec §3.5, Ruling 15). It also resets the loop's
    // iteration state, so re-entering the loop (an enclosing while's back-jump, a re-called gosub)
    // re-initializes instead of continuing mid-list and popping a frame that was never pushed.
    public class PopScopeCommand : Command
    {
        private readonly ForEachCommand _loop;

        public PopScopeCommand()
        {
        }

        public PopScopeCommand(ForEachCommand loop)
        {
            _loop = loop;
        }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            context.Scopes.Pop();
            _loop?.ResetIteration();
            yield break;
        }
    }
}

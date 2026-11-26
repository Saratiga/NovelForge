using System.Collections;

namespace NovelForge.Runtime
{
    // Pops the loop-local scope frame a 'for' loop pushed for its variable. The compiler emits it
    // right after the loop's back-jump; both a natural exit and 'break' land here, so the loop
    // variable never leaks into the globals (spec §3.5, Ruling 15).
    public class PopScopeCommand : Command
    {
        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            context.Scopes.Pop();
            yield break;
        }
    }
}

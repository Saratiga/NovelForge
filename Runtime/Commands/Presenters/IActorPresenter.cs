using System.Collections;

namespace NovelForge.Runtime
{
    public interface IActorPresenter
    {
        // Puts the actor on screen in the state's transform at once: a line's tags, 'show', a replay.
        IEnumerator ShowActor(ActorState state);
        // Animates the actor to the target over seconds; z applies at the start of the move.
        IEnumerator MoveActor(string characterId, ActorState target, float seconds);
        // The same move without making the caller wait ('nowait'); the presenter drives it.
        void BeginMove(string characterId, ActorState target, float seconds);
        IEnumerator HideActor(string characterId);
        IEnumerator HideAllActors();
        void ResetView();
    }
}

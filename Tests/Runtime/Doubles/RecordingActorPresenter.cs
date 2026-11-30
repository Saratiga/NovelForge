using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime.Tests
{
    public class RecordingActorPresenter : IActorPresenter
    {
        public readonly List<ActorState> ShowCalls = new();
        public readonly List<(string characterId, ActorState target, float seconds)> MoveCalls = new();
        public readonly List<(string characterId, ActorState target, float seconds)> BeginMoveCalls = new();
        public readonly List<string> HideCalls = new();
        public int HideAllCount;

        public IEnumerator ShowActor(ActorState state)
        {
            ShowCalls.Add(state.Clone());
            yield break;
        }

        public IEnumerator MoveActor(string characterId, ActorState target, float seconds)
        {
            MoveCalls.Add((characterId, target.Clone(), seconds));
            yield break;
        }

        public void BeginMove(string characterId, ActorState target, float seconds) =>
            BeginMoveCalls.Add((characterId, target.Clone(), seconds));

        public IEnumerator HideActor(string characterId)
        {
            HideCalls.Add(characterId);
            yield break;
        }

        public IEnumerator HideAllActors()
        {
            HideAllCount++;
            yield break;
        }

        public void ResetView() { }
    }
}

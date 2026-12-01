using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime.Tests
{
    // One shared log across presenter kinds, for asserting cross-presenter call order.
    public class OrderRecordingPresenter : IBackgroundPresenter, IAudioPresenter, IDialoguePresenter, IActorPresenter
    {
        public readonly List<string> Log = new();

        public IEnumerator ShowBackground(string backgroundId)
        {
            Log.Add($"bg:{backgroundId}");
            yield break;
        }

        public IEnumerator ShowCg(string cgId)
        {
            Log.Add($"cg:{cgId}");
            yield break;
        }

        public IEnumerator HideCg()
        {
            Log.Add("cg:hide");
            yield break;
        }

        public IEnumerator PlayMusic(string trackId)
        {
            Log.Add($"music:{trackId}");
            yield break;
        }

        public IEnumerator StopMusic()
        {
            Log.Add("music:stop");
            yield break;
        }

        public IEnumerator PlaySfx(string clipId)
        {
            Log.Add($"sfx:{clipId}");
            yield break;
        }

        public float PlayLineVoice(string clipId) => 0f;

        public void PlayVoice(string clipId) { }

        public void StopLineVoice() { }

        public IEnumerator ShowLine(string characterId, ResolvedText text, bool alreadyRead, float voiceSeconds)
        {
            Log.Add($"line:{characterId}:{text.Text}");
            yield break;
        }

        public IEnumerator ShowActor(ActorState state)
        {
            Log.Add($"actor:{state.CharacterId}:{state.Emotion}");
            yield break;
        }

        public IEnumerator MoveActor(string characterId, ActorState target, float seconds)
        {
            yield break;
        }

        public void BeginMove(string characterId, ActorState target, float seconds) { }

        public IEnumerator HideActor(string characterId)
        {
            Log.Add($"hide:{characterId}");
            yield break;
        }

        public IEnumerator HideAllActors()
        {
            Log.Add("hide:all");
            yield break;
        }

        public void ResetView() { }
    }
}

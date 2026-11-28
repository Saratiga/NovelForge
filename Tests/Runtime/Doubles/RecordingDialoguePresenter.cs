using System;
using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime.Tests
{
    public class RecordingDialoguePresenter : IDialoguePresenter
    {
        public readonly List<(string characterId, string text, string emotion, string position, bool alreadyRead)> Calls = new();
        public Action OnShowLine;
        public readonly List<(string characterId, string emotion, string position)> ActorCalls = new();

        public readonly List<float> VoiceSeconds = new();

        public IEnumerator ShowLine(string characterId, string text, string emotion, string position, bool alreadyRead, float voiceSeconds)
        {
            Calls.Add((characterId, text, emotion, position, alreadyRead));
            VoiceSeconds.Add(voiceSeconds);
            OnShowLine?.Invoke();
            yield break;
        }

        public IEnumerator ShowActor(string characterId, string emotion, string position)
        {
            ActorCalls.Add((characterId, emotion, position));
            yield break;
        }

        public readonly List<string> HideCalls = new();
        public int HideAllCount;

        public IEnumerator HideActor(string position)
        {
            HideCalls.Add(position);
            yield break;
        }

        public IEnumerator HideAllActors()
        {
            HideAllCount++;
            yield break;
        }
    }
}

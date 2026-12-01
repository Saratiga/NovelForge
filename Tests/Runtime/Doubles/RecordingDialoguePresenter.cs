using System;
using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime.Tests
{
    public class RecordingDialoguePresenter : IDialoguePresenter
    {
        public readonly List<(string characterId, string text, bool alreadyRead)> Calls = new();
        public Action OnShowLine;

        public readonly List<float> VoiceSeconds = new();

        public IEnumerator ShowLine(string characterId, ResolvedText text, bool alreadyRead, float voiceSeconds)
        {
            Calls.Add((characterId, text.Text, alreadyRead));
            VoiceSeconds.Add(voiceSeconds);
            OnShowLine?.Invoke();
            yield break;
        }
    }
}

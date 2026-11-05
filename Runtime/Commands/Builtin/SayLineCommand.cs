using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class SayLineCommand : Command
    {
        private readonly string _characterId;
        private readonly string _text;
        private readonly string _emotion;
        private readonly string _position;
        private readonly string _lineId;

        public SayLineCommand(string characterId, string text, string emotion, string position, string lineId)
        {
            _characterId = characterId;
            _text = text;
            _emotion = emotion;
            _position = position;
            _lineId = lineId;
        }

        public string CharacterId => _characterId;
        public string Emotion => _emotion;
        internal string LineId => _lineId;
        internal string SourceText => _text;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (!string.IsNullOrEmpty(_emotion))
                context.Scene.Actors[_position ?? ""] = new ActorState { CharacterId = _characterId, Emotion = _emotion };
            if (context.Dialogue == null)
            {
                Debug.LogError("NovelForge: no IDialoguePresenter wired — skipping dialogue line.");
                yield break;
            }
            string text = ResolveText(context);
            bool alreadyRead = context.Reading?.IsLineRead(_lineId) ?? false;
            yield return context.Dialogue.ShowLine(_characterId, text, _emotion, _position, alreadyRead);
            // Recorded once the player moves on: a save points at the line on screen, which plays again after a
            // load, so recording at the start would list it twice.
            if (context.Reading != null)
            {
                context.Reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, CharacterId = _characterId, Text = text, LineId = _lineId });
                context.Reading.MarkLineRead(_lineId);
            }
        }

        private string ResolveText(StoryContext context)
        {
            if (context.Localization == null)
                return _text;
            if (context.Localization.TryGetText(_lineId, out string translated))
                return translated;
            context.Localization.WarnMissingOnce(_lineId);
            return _text;
        }
    }
}

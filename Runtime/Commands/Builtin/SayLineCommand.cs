using System;
using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    // A dialogue or narration line. The text is a template (literal parts plus '{expr}'
    // interpolations) resolved at presentation time; LineId stays the localization key.
    public class SayLineCommand : Command
    {
        private readonly string _characterId;
        private readonly TextTemplate _template;
        private readonly string _emotion;
        private readonly string _position;
        private readonly string _lineId;

        public SayLineCommand(string characterId, TextTemplate template, string emotion, string position, string lineId)
        {
            _characterId = characterId;
            _template = template ?? throw new ArgumentNullException(nameof(template));
            _emotion = emotion;
            _position = position;
            _lineId = lineId;
        }

        public string CharacterId => _characterId;
        public string Emotion => _emotion;
        internal string LineId => _lineId;
        internal string SourceText => _template.SourceText;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (!string.IsNullOrEmpty(_emotion))
                context.Scene.Actors[_position ?? ""] = new ActorState { CharacterId = _characterId, Emotion = _emotion };
            if (context.Dialogue == null)
            {
                Debug.LogError("NovelForge: no IDialoguePresenter wired — skipping dialogue line.");
                yield break;
            }

            string text;
            try
            {
                text = ResolveText(context);
            }
            catch (EvaluationException e)
            {
                ReportRuntimeError(pointer, e);
                yield break;
            }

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
            if (context.Localization != null)
            {
                if (context.Localization.TryGetText(_lineId, out string translated))
                    return translated;
                context.Localization.WarnMissingOnce(_lineId);
            }
            return _template.Resolve(ContextOf(context));
        }
    }
}

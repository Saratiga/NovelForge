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
        private readonly ActorPlacement _placement;
        private readonly string _lineId;

        // The localized text is itself a template (spec §3.7): a translation may move or add
        // '{expr}' placeholders, so it is parsed on first use and cached while it stays the same.
        private TextTemplate _translatedTemplate;
        private string _translatedText;

        public SayLineCommand(string characterId, TextTemplate template, string emotion, ActorPlacement placement, string lineId)
        {
            _characterId = characterId;
            _template = template ?? throw new ArgumentNullException(nameof(template));
            _emotion = emotion;
            _placement = placement;
            _lineId = lineId;
        }

        public string CharacterId => _characterId;
        public string Emotion => _emotion;
        internal string LineId => _lineId;
        internal string SourceText => _template.SourceText;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            // Actor tags upsert the actor: the emotion picks the sprite, the placement the transform.
            // A placement without an emotion only moves an actor already on screen — a new one has no
            // sprite to show, so the tags are ignored (a lone position word used to be a no-op too).
            if (_characterId != null && (_emotion != null || (_placement != null && context.Scene.Actors.ContainsKey(_characterId))))
            {
                ActorState state = context.Scene.UpsertActor(_characterId, _emotion, _placement);
                if (context.Actors == null)
                    Debug.LogError("NovelForge: no IActorPresenter wired — skipping actor.");
                else
                    yield return context.Actors.ShowActor(state);
            }
            if (context.Dialogue == null)
            {
                Debug.LogError("NovelForge: no IDialoguePresenter wired — skipping dialogue line.");
                yield break;
            }

            ResolvedText text;
            try
            {
                text = ResolveText(context);
            }
            catch (Exception e) when (e is EvaluationException || e is ParseException)
            {
                ReportRuntimeError(pointer, e.Message);
                yield break;
            }

            bool alreadyRead = context.Reading?.IsLineRead(_lineId) ?? false;
            float voiceSeconds = 0f;
            if (context.Audio != null)
            {
                // The previous line's voice ends with the advance; a 'voice' command's clip plays on.
                context.Audio.StopLineVoice();
                if (!string.IsNullOrEmpty(_lineId) && context.Reading?.Mode != ReadingMode.Skip)
                    voiceSeconds = context.Audio.PlayLineVoice(_lineId);
            }
            context.OnRestPoint?.Invoke();
            yield return context.Dialogue.ShowLine(_characterId, text, alreadyRead, voiceSeconds);
            // Recorded once the player moves on: a save points at the line on screen, which plays again after a
            // load, so recording at the start would list it twice.
            if (context.Reading != null)
            {
                context.Reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, CharacterId = _characterId, Text = text.Text, LineId = _lineId });
                context.Reading.MarkLineRead(_lineId);
            }
        }

        private ResolvedText ResolveText(StoryContext context)
        {
            if (context.Localization != null)
            {
                if (context.Localization.TryGetText(_lineId, out string translated))
                    return TranslationTemplate(translated).ResolveText(ContextOf(context));
                context.Localization.WarnMissingOnce(_lineId);
            }
            return _template.ResolveText(ContextOf(context));
        }

        private TextTemplate TranslationTemplate(string translated)
        {
            if (_translatedTemplate == null ||
                !string.Equals(_translatedText, translated, StringComparison.Ordinal))
            {
                _translatedTemplate = TextTemplate.Parse(translated);
                _translatedText = translated;
            }
            return _translatedTemplate;
        }
    }
}

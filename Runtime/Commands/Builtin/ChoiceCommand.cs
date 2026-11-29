using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NovelForge.Runtime
{
    // One "choice": each option carries optional IExpression condition; options whose condition
    // is false are hidden at presentation time (spec §4.5). If every option is hidden the choice
    // is skipped with a warning and playback continues with the next command.
    public class ChoiceCommand : Command
    {
        private readonly IReadOnlyList<TextTemplate> _texts;
        private readonly IReadOnlyList<string> _optionIds;
        private readonly IReadOnlyList<IExpression> _conditions;
        private readonly IReadOnlyList<string> _optionTexts;
        private readonly int[] _targetIndices;

        // Localized option texts are templates too (spec §3.7), parsed on first use and cached.
        private readonly TextTemplate[] _translatedTemplates;
        private readonly string[] _translatedTexts;

        public ChoiceCommand(IReadOnlyList<TextTemplate> texts, IReadOnlyList<string> optionIds,
            IReadOnlyList<IExpression> conditions, int optionCount)
        {
            _texts = texts ?? throw new ArgumentNullException(nameof(texts));
            _optionIds = optionIds ?? throw new ArgumentNullException(nameof(optionIds));
            _conditions = conditions ?? new IExpression[optionCount];

            var sourceTexts = new string[_texts.Count];
            for (int i = 0; i < sourceTexts.Length; i++)
                sourceTexts[i] = _texts[i].SourceText;
            _optionTexts = sourceTexts;

            _targetIndices = new int[optionCount];
            _translatedTemplates = new TextTemplate[_texts.Count];
            _translatedTexts = new string[_texts.Count];
        }

        internal IReadOnlyList<string> OptionIds => _optionIds;
        internal IReadOnlyList<string> OptionTexts => _optionTexts;

        internal void ResolveTarget(int optionIndex, int targetIndex) => _targetIndices[optionIndex] = targetIndex;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            EvalContext ctx = ContextOf(context);
            var visible = new List<int>(_texts.Count);
            try
            {
                for (int i = 0; i < _texts.Count; i++)
                {
                    if (_conditions[i] == null || ValueOps.AsBool(_conditions[i].Evaluate(ctx)))
                        visible.Add(i);
                }
            }
            catch (EvaluationException e)
            {
                ReportRuntimeError(pointer, e);
                yield break;
            }

            if (visible.Count == 0)
            {
                Debug.LogWarning("NovelForge: every choice option is hidden by its condition — skipping the choice.");
                yield break;
            }

            if (context.Choices == null)
            {
                Debug.LogError("NovelForge: no IChoicePresenter wired — defaulting to option 0.");
                pointer.Current = _targetIndices[visible[0]];
                yield break;
            }

            // Skip never passes a choice: it stops before the options show, so the toggle and fades are already
            // back to normal while the player decides. Auto waits for the pick and goes on after it.
            if (context.Reading?.Mode == ReadingMode.Skip)
                context.Reading.Mode = ReadingMode.Normal;

            context.OnBeforeChoice?.Invoke();

            IReadOnlyList<string> texts;
            try
            {
                texts = ResolveTexts(context, ctx, visible);
            }
            catch (Exception e) when (e is EvaluationException || e is ParseException)
            {
                ReportRuntimeError(pointer, e.Message);
                yield break;
            }

            int selected = -1;
            context.OnRestPoint?.Invoke();
            yield return context.Choices.PresentChoices(texts, i => selected = i);

            if (selected < 0 || selected >= visible.Count)
            {
                Debug.LogError($"NovelForge: choice presenter returned invalid selection {selected} — defaulting to option 0.");
                selected = 0;
            }

            int optionIndex = visible[selected];
            pointer.Current = _targetIndices[optionIndex];

            if (context.Reading != null)
            {
                context.Reading.AddHistory(new HistoryEntry
                {
                    Kind = HistoryEntryKind.Choice,
                    Text = texts[selected],
                    LineId = _optionIds[optionIndex],
                });
                context.Reading.ReadLog?.Flush();
            }
        }

        private IReadOnlyList<string> ResolveTexts(StoryContext context, EvalContext ctx, List<int> visible)
        {
            var resolved = new string[visible.Count];
            for (int i = 0; i < visible.Count; i++)
            {
                int optionIndex = visible[i];
                if (context.Localization != null)
                {
                    if (context.Localization.TryGetText(_optionIds[optionIndex], out string translated))
                    {
                        resolved[i] = TranslationTemplate(optionIndex, translated).Resolve(ctx);
                        continue;
                    }
                    context.Localization.WarnMissingOnce(_optionIds[optionIndex]);
                }
                resolved[i] = _texts[optionIndex].Resolve(ctx);
            }
            return resolved;
        }

        private TextTemplate TranslationTemplate(int optionIndex, string translated)
        {
            if (_translatedTemplates[optionIndex] == null ||
                !string.Equals(_translatedTexts[optionIndex], translated, StringComparison.Ordinal))
            {
                _translatedTemplates[optionIndex] = TextTemplate.Parse(translated);
                _translatedTexts[optionIndex] = translated;
            }
            return _translatedTemplates[optionIndex];
        }
    }
}

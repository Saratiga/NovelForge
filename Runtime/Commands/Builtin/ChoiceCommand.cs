using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class ChoiceCommand : Command
    {
        private readonly IReadOnlyList<string> _optionTexts;
        private readonly IReadOnlyList<string> _optionIds;
        private readonly int[] _targetIndices;

        public ChoiceCommand(IReadOnlyList<string> optionTexts, IReadOnlyList<string> optionIds, int optionCount)
        {
            _optionTexts = optionTexts;
            _optionIds = optionIds;
            _targetIndices = new int[optionCount];
        }

        internal IReadOnlyList<string> OptionIds => _optionIds;
        internal IReadOnlyList<string> OptionTexts => _optionTexts;

        internal void ResolveTarget(int optionIndex, int targetIndex) => _targetIndices[optionIndex] = targetIndex;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (context.Choices == null)
            {
                Debug.LogError("NovelForge: no IChoicePresenter wired — defaulting to option 0.");
                pointer.Current = _targetIndices[0];
                yield break;
            }

            // Skip never passes a choice: it stops before the options show, so the toggle and fades are already
            // back to normal while the player decides. Auto waits for the pick and goes on after it.
            if (context.Reading?.Mode == ReadingMode.Skip)
                context.Reading.Mode = ReadingMode.Normal;

            context.OnBeforeChoice?.Invoke();

            int selected = -1;
            IReadOnlyList<string> texts = ResolveTexts(context);
            yield return context.Choices.PresentChoices(texts, i => selected = i);

            if (selected < 0 || selected >= _targetIndices.Length)
            {
                Debug.LogError($"NovelForge: choice presenter returned invalid selection {selected} — defaulting to option 0.");
                selected = 0;
            }

            pointer.Current = _targetIndices[selected];

            if (context.Reading != null)
            {
                context.Reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Choice, Text = texts[selected], LineId = _optionIds[selected] });
                context.Reading.ReadLog?.Flush();
            }
        }

        private IReadOnlyList<string> ResolveTexts(StoryContext context)
        {
            if (context.Localization == null)
                return _optionTexts;

            var resolved = new string[_optionTexts.Count];
            for (int i = 0; i < _optionTexts.Count; i++)
            {
                if (context.Localization.TryGetText(_optionIds[i], out string translated))
                {
                    resolved[i] = translated;
                }
                else
                {
                    context.Localization.WarnMissingOnce(_optionIds[i]);
                    resolved[i] = _optionTexts[i];
                }
            }
            return resolved;
        }
    }
}

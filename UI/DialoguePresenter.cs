using System.Collections;
using NovelForge.Runtime;
using UnityEngine;

namespace NovelForge.UI
{
    public class DialoguePresenter : MonoBehaviour, IDialoguePresenter
    {
        [SerializeField] internal CharacterLibrary library;
        [SerializeField] internal DialogueBoxView dialogueBox;

        // Set by the runner in Prepare, like Reading.
        internal NovelLanguages Languages;

        // The run's reading state, handed on to the dialogue box, which decides how each line advances.
        internal ReadingState Reading
        {
            get => dialogueBox != null ? dialogueBox.Reading : null;
            set
            {
                if (dialogueBox != null)
                    dialogueBox.Reading = value;
            }
        }

        public IEnumerator ShowLine(string characterId, ResolvedText text, bool alreadyRead, float voiceSeconds)
        {
            if (dialogueBox == null)
            {
                Debug.LogError("NovelForge: DialoguePresenter is missing dialogueBox — skipping line.");
                yield break;
            }

            string displayName = characterId;
            Color nameColor = Color.white;

            if (characterId == null)
            {
                // Narration: no speaker name.
                displayName = string.Empty;
            }
            else if (library == null)
            {
                Debug.LogError("NovelForge: DialoguePresenter is missing library — showing text without actor.");
            }
            else if (!library.TryGetCharacter(characterId, out var character))
            {
                Debug.LogError($"NovelForge: no character registered for id '{characterId}' — showing text without actor.");
            }
            else
            {
                displayName = Languages != null ? Languages.Text("name." + characterId, character.DisplayName) : character.DisplayName;
                nameColor = character.NameColor;
            }

            yield return dialogueBox.ShowText(displayName, nameColor, text, alreadyRead, voiceSeconds);
        }

        public void ResetView()
        {
            if (dialogueBox != null)
                dialogueBox.ResetView();
        }
    }
}

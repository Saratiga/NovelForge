using System;
using System.Collections;
using System.Collections.Generic;
using NovelForge.Runtime;
using UnityEngine;

namespace NovelForge.UI
{
    public class DialoguePresenter : MonoBehaviour, IDialoguePresenter
    {
        [Serializable]
        public struct PositionSlot
        {
            public string position;
            public ActorView view;
        }

        private const string CenterPosition = "center";

        [SerializeField] internal CharacterLibrary library;
        [SerializeField] internal DialogueBoxView dialogueBox;
        [SerializeField] internal PositionSlot[] positionSlots = Array.Empty<PositionSlot>();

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

        public IEnumerator ShowLine(string characterId, string text, string emotion, string position, bool alreadyRead, float voiceSeconds)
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
                // Narration: no speaker name and no actor.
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

                if (!string.IsNullOrEmpty(emotion))
                    yield return ShowActorSprite(character, characterId, emotion, position);
            }

            yield return dialogueBox.ShowText(displayName, nameColor, text, alreadyRead, voiceSeconds);
        }

        public IEnumerator ShowActor(string characterId, string emotion, string position)
        {
            if (string.IsNullOrEmpty(emotion))
                yield break;

            if (library == null)
            {
                Debug.LogError("NovelForge: DialoguePresenter is missing library — skipping actor.");
                yield break;
            }

            if (!library.TryGetCharacter(characterId, out var character))
            {
                Debug.LogError($"NovelForge: no character registered for id '{characterId}' — skipping actor.");
                yield break;
            }

            yield return ShowActorSprite(character, characterId, emotion, position);
        }

        private IEnumerator ShowActorSprite(CharacterDefinition character, string characterId, string emotion, string position)
        {
            if (!character.TryGetSprite(emotion, out var sprite))
            {
                Debug.LogError($"NovelForge: character '{characterId}' has no sprite for emotion '{emotion}' — leaving actor unchanged.");
            }
            else if (!TryFindSlot(position, out var slotView))
            {
                Debug.LogError($"NovelForge: no position slot registered for '{position}' — skipping actor display.");
            }
            else if (slotView == null)
            {
                Debug.LogError($"NovelForge: position slot '{position}' has no ActorView assigned — skipping actor display.");
            }
            else
            {
                yield return slotView.ShowSprite(sprite);
            }
        }

        public IEnumerator HideActor(string position)
        {
            if (!TryFindSlot(position, out var slotView))
            {
                Debug.LogError($"NovelForge: no position slot registered for '{position}' — skipping hide.");
                yield break;
            }
            if (slotView == null)
            {
                Debug.LogError($"NovelForge: position slot '{position}' has no ActorView assigned — skipping hide.");
                yield break;
            }
            yield return slotView.HideSprite();
        }

        // Steps every slot's fade-out in the same frame, so all actors leave together.
        public IEnumerator HideAllActors()
        {
            var fades = new List<IEnumerator>();
            foreach (var slot in positionSlots)
            {
                if (slot.view != null)
                    fades.Add(slot.view.HideSprite());
            }

            while (fades.Count > 0)
            {
                fades.RemoveAll(fade => !fade.MoveNext());
                if (fades.Count > 0)
                    yield return null;
            }
        }

        public void ResetView()
        {
            foreach (var slot in positionSlots)
            {
                if (slot.view != null)
                    slot.view.ResetView();
            }
            if (dialogueBox != null)
                dialogueBox.ResetView();
        }

        private bool TryFindSlot(string position, out ActorView view)
        {
            foreach (var slot in positionSlots)
            {
                if ((slot.position ?? string.Empty) == (position ?? string.Empty))
                {
                    view = slot.view;
                    return true;
                }
            }

            // The position is optional in the script: such a line stands in the centre.
            if (string.IsNullOrEmpty(position))
                return TryFindSlot(CenterPosition, out view);

            view = null;
            return false;
        }
    }
}

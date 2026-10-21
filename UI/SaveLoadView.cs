using System;
using NovelForge.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    public class SaveLoadView : MonoBehaviour
    {
        [Serializable]
        public struct SlotUI
        {
            public string slotId;
            public Button button;
            public TMP_Text label;
        }

        // Every string the view shows, so a game can present them in its own language.
        [Serializable]
        public struct Texts
        {
            public string empty;
            public string occupied;
            public string notFound;
            public string incompatible;
            public string scriptMismatch;

            public static Texts English => new()
            {
                empty = "Empty",
                occupied = "Occupied",
                notFound = "This slot is empty.",
                incompatible = "This save is from an incompatible version.",
                scriptMismatch = "This save belongs to a different story.",
            };
        }

        [SerializeField] internal SlotUI[] slots = Array.Empty<SlotUI>();
        [SerializeField] internal TMP_Text statusText;
        [SerializeField] internal Texts texts = Texts.English;

        public event Action OnSaveCompleted;
        public event Action OnLoadSucceeded;

        private SaveLoadController _controller;
        private bool _saveMode;

        public void Initialize(SaveLoadController controller)
        {
            _controller = controller;
        }

        public void ShowSaveMode()
        {
            _saveMode = true;
            Refresh();
        }

        public void ShowLoadMode()
        {
            _saveMode = false;
            Refresh();
        }

        private void Refresh()
        {
            if (_controller == null)
            {
                Debug.LogError("NovelForge: SaveLoadView has no controller — call Initialize first.");
                return;
            }

            if (statusText != null)
                statusText.text = string.Empty;

            foreach (SlotUI slot in slots)
            {
                if (slot.button == null || slot.label == null)
                {
                    Debug.LogError($"NovelForge: SaveLoadView slot '{slot.slotId}' is missing button/label — skipping.");
                    continue;
                }

                bool occupied = _controller.SlotExists(slot.slotId);
                slot.label.text = occupied ? texts.occupied : texts.empty;
                slot.button.interactable = _saveMode || occupied;

                string slotId = slot.slotId;
                slot.button.onClick.RemoveAllListeners();
                slot.button.onClick.AddListener(() => OnSlotClicked(slotId));
            }
        }

        private void OnSlotClicked(string slotId)
        {
            if (_controller == null)
                return;

            if (_saveMode)
            {
                _controller.SaveTo(slotId);
                Refresh();
                OnSaveCompleted?.Invoke();
            }
            else
            {
                SaveLoadResult result = _controller.LoadInto(slotId);
                switch (result.Status)
                {
                    case SaveLoadStatus.Success:
                        OnLoadSucceeded?.Invoke();
                        break;
                    case SaveLoadStatus.NotFound:
                        SetStatus(texts.notFound);
                        break;
                    case SaveLoadStatus.Incompatible:
                        SetStatus(texts.incompatible);
                        break;
                    case SaveLoadStatus.ScriptMismatch:
                        SetStatus(texts.scriptMismatch);
                        break;
                }
            }
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
                statusText.text = message;
        }
    }
}

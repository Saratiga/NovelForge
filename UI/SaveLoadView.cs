using System;
using System.Collections.Generic;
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
            // Optional: when the slot was saved, and a picture of the stage.
            public TMP_Text date;
            public RawImage thumbnail;
            // For the autosave and quicksave slots: shown for loading, never saved into by hand.
            public bool loadOnly;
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
            public string scriptChanged;
            public string saveFailed;
            public string autoSlot;
            public string quickSlot;
            // A .NET date format for the slot date, shown in local time.
            public string dateFormat;

            public static Texts English => new()
            {
                empty = "Empty",
                occupied = "Occupied",
                notFound = "This slot is empty.",
                incompatible = "This save is from an incompatible version.",
                scriptMismatch = "This save belongs to a different story.",
                scriptChanged = "The story changed after this save; you may land in a different place. Click again to load.",
                saveFailed = "Could not save the game.",
                autoSlot = "Autosave",
                quickSlot = "Quicksave",
                dateFormat = "yyyy-MM-dd HH:mm",
            };
        }

        public const string QuickSlotId = "quick";

        [SerializeField] internal SlotUI[] slots = Array.Empty<SlotUI>();
        [SerializeField] internal TMP_Text statusText;
        [SerializeField] internal Texts texts = Texts.English;

        public event Action OnSaveCompleted;
        public event Action OnLoadSucceeded;

        // Set by NovelFlow. Null shows the texts as they are.
        internal NovelLanguages Languages;

        private NovelSaves _saves;
        private bool _saveMode;
        // A slot whose script changed after it was saved: the next click on it loads anyway.
        private string _pendingChangedSlot;
        private readonly List<Texture2D> _thumbnails = new();
        private bool _badDateFormatLogged;

        public void Initialize(NovelSaves saves)
        {
            _saves = saves;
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

        private void OnDestroy() => DestroyThumbnails();

        private void Refresh()
        {
            if (_saves == null)
            {
                Debug.LogError("NovelForge: SaveLoadView has no saves — call Initialize first.");
                return;
            }

            _pendingChangedSlot = null;
            SetStatus(string.Empty);
            DestroyThumbnails();

            foreach (SlotUI slot in slots)
            {
                if (slot.button == null || slot.label == null)
                {
                    Debug.LogError($"NovelForge: SaveLoadView slot '{slot.slotId}' is missing button/label — skipping.");
                    continue;
                }

                SaveLoadResult peeked = _saves.SlotExists(slot.slotId)
                    ? _saves.Peek(slot.slotId)
                    : new SaveLoadResult { Status = SaveLoadStatus.NotFound };
                bool occupied = peeked.Status != SaveLoadStatus.NotFound;
                slot.label.text = occupied ? OccupiedLabel(slot) : Text(nameof(Texts.empty), texts.empty, Texts.English.empty);
                slot.button.interactable = _saveMode ? !slot.loadOnly : occupied;
                ShowDate(slot, peeked.Data);
                ShowThumbnail(slot, peeked.Data);

                string slotId = slot.slotId;
                bool loadOnly = slot.loadOnly;
                slot.button.onClick.RemoveAllListeners();
                slot.button.onClick.AddListener(() => OnSlotClicked(slotId, loadOnly));
            }
        }

        private string OccupiedLabel(SlotUI slot)
        {
            if (!slot.loadOnly)
                return Text(nameof(Texts.occupied), texts.occupied, Texts.English.occupied);
            return slot.slotId == QuickSlotId
                ? Text(nameof(Texts.quickSlot), texts.quickSlot, Texts.English.quickSlot)
                : Text(nameof(Texts.autoSlot), texts.autoSlot, Texts.English.autoSlot);
        }

        private void ShowDate(SlotUI slot, SaveData data)
        {
            if (slot.date == null)
                return;
            DateTime? savedAt = data?.SavedAtUtc;
            slot.date.text = savedAt == null ? string.Empty : FormatDate(savedAt.Value.ToLocalTime());
        }

        // A malformed format from the game must not break the panel: it falls back to the English one.
        private string FormatDate(DateTime local)
        {
            string format = Text(nameof(Texts.dateFormat), texts.dateFormat, Texts.English.dateFormat);
            try
            {
                return local.ToString(format);
            }
            catch (FormatException)
            {
                if (!_badDateFormatLogged)
                {
                    _badDateFormatLogged = true;
                    Debug.LogWarning($"NovelForge: SaveLoadView date format '{format}' is not valid — using '{Texts.English.dateFormat}'.");
                }
                return local.ToString(Texts.English.dateFormat);
            }
        }

        // The middle of the picture that fills the frame: a picture of a tall screen in a wide frame is cropped, not squashed.
        private static Rect FillingUv(Texture picture, Vector2 frame)
        {
            if (frame.x <= 0f || frame.y <= 0f)
                return new Rect(0f, 0f, 1f, 1f);
            float ratio = (float)picture.width / picture.height / (frame.x / frame.y);
            float width = Mathf.Min(1f, 1f / ratio);
            float height = Mathf.Min(1f, ratio);
            return new Rect((1f - width) / 2f, (1f - height) / 2f, width, height);
        }

        private void ShowThumbnail(SlotUI slot, SaveData data)
        {
            if (slot.thumbnail == null)
                return;
            Texture2D picture = null;
            if (data?.Thumbnail != null && data.Thumbnail.Length > 0)
            {
                // Drawn at about its own size, so mip levels would only take memory.
                picture = new Texture2D(2, 2, TextureFormat.RGB24, mipChain: false);
                if (picture.LoadImage(data.Thumbnail))
                {
                    _thumbnails.Add(picture);
                }
                else
                {
                    Destroy(picture);
                    picture = null;
                }
            }
            slot.thumbnail.texture = picture;
            slot.thumbnail.uvRect = picture != null ? FillingUv(picture, slot.thumbnail.rectTransform.rect.size) : new Rect(0f, 0f, 1f, 1f);
            // Only the picture goes: a game may keep a frame or a placeholder on or under this object.
            slot.thumbnail.gameObject.SetActive(true);
            slot.thumbnail.enabled = picture != null;
        }

        private void DestroyThumbnails()
        {
            foreach (Texture2D picture in _thumbnails)
            {
                if (picture == null)
                    continue;
                if (Application.isPlaying)
                    Destroy(picture);
                else
                    DestroyImmediate(picture);
            }
            _thumbnails.Clear();
        }

        private void OnSlotClicked(string slotId, bool loadOnly)
        {
            if (_saves == null)
                return;

            if (_saveMode)
            {
                if (loadOnly)
                    return;
                if (!_saves.Save(slotId))
                {
                    SetStatus(Text(nameof(Texts.saveFailed), texts.saveFailed, Texts.English.saveFailed));
                    return;
                }
                Refresh();
                OnSaveCompleted?.Invoke();
                return;
            }

            bool loadAnyway = _pendingChangedSlot == slotId;
            _pendingChangedSlot = null;
            SaveLoadResult result = _saves.Load(slotId, ignoreScriptChanges: loadAnyway);
            switch (result.Status)
            {
                case SaveLoadStatus.Success:
                    SetStatus(string.Empty);
                    OnLoadSucceeded?.Invoke();
                    break;
                case SaveLoadStatus.NotFound:
                    SetStatus(Text(nameof(Texts.notFound), texts.notFound, Texts.English.notFound));
                    break;
                case SaveLoadStatus.Incompatible:
                    SetStatus(Text(nameof(Texts.incompatible), texts.incompatible, Texts.English.incompatible));
                    break;
                case SaveLoadStatus.ScriptMismatch:
                    SetStatus(Text(nameof(Texts.scriptMismatch), texts.scriptMismatch, Texts.English.scriptMismatch));
                    break;
                case SaveLoadStatus.ScriptChanged:
                    _pendingChangedSlot = slotId;
                    SetStatus(Text(nameof(Texts.scriptChanged), texts.scriptChanged, Texts.English.scriptChanged));
                    break;
            }
        }

        // Texts serialized before a field existed come back empty; those fall back to English.
        private string Text(string field, string value, string fallback)
        {
            string source = string.IsNullOrEmpty(value) ? fallback : value;
            return Languages != null ? Languages.Text("ui.saveLoad." + field, source) : source;
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
                statusText.text = message;
        }
    }
}

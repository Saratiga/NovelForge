using NovelForge.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    // Full-screen list of the run's past lines and choices. The panel blocks raycasts, so the advance button under
    // it cannot be clicked while it is open; opening it stops auto and skip.
    public class HistoryView : MonoBehaviour
    {
        [SerializeField] internal GameObject panel;
        [SerializeField] internal ScrollRect scroll;
        [SerializeField] internal RectTransform content;
        [SerializeField] internal HistoryEntryView entryTemplate;
        [SerializeField] internal CharacterLibrary library;
        [SerializeField] internal Button closeButton;

        // Set by the runner in Prepare. Null shows what the entry holds.
        internal NovelLanguages Languages;
        internal System.Func<HistoryEntry, string> TextOf;

        private ReadingState _reading;
        private bool _wired;

        public bool IsOpen => panel != null && panel.activeSelf;

        // True when the list is scrolled to its end (or too short to scroll), so scrolling further down closes it.
        public bool AtBottom => scroll == null || scroll.verticalNormalizedPosition <= 0.01f;

        public void Bind(ReadingState state)
        {
            _reading = state;
            if (_wired)
                return;
            _wired = true;
            if (closeButton != null)
                closeButton.onClick.AddListener(Close);
        }

        public void Open()
        {
            // Under an inactive screen it would open unseen and then cover whatever shows that screen next.
            if (!gameObject.activeInHierarchy)
                return;
            if (entryTemplate == null || panel == null || content == null)
            {
                Debug.LogError("NovelForge: HistoryView is missing its panel, content or entry template — not opening.");
                return;
            }

            if (_reading != null)
                _reading.Mode = ReadingMode.Normal;
            Rebuild();
            panel.SetActive(true);
            if (scroll != null)
            {
                // The new rows have no size until layout runs; without forcing it the list would open at the top.
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                scroll.velocity = Vector2.zero;
                scroll.verticalNormalizedPosition = 0f;
            }
        }

        public void Close()
        {
            if (panel != null)
                panel.SetActive(false);
        }

        private void Rebuild()
        {
            for (int i = content.childCount - 1; i >= 0; i--)
            {
                Transform child = content.GetChild(i);
                if (child == entryTemplate.transform)
                    continue;
                // Detached first: Destroy in Play Mode waits for the end of the frame.
                child.SetParent(null, false);
                if (Application.isPlaying)
                    Destroy(child.gameObject);
                else
                    DestroyImmediate(child.gameObject);
            }

            entryTemplate.gameObject.SetActive(false);
            if (_reading == null)
                return;
            foreach (HistoryEntry entry in _reading.History)
            {
                HistoryEntryView row = Instantiate(entryTemplate, content);
                Fill(row, entry);
                row.gameObject.SetActive(true);
            }
        }

        private void Fill(HistoryEntryView row, HistoryEntry entry)
        {
            bool named = entry.Kind == HistoryEntryKind.Line && entry.CharacterId != null;
            if (row.nameText != null)
            {
                row.nameText.gameObject.SetActive(named);
                if (named)
                {
                    // A speaker missing from the library (renamed since an old save) shows by raw id.
                    CharacterDefinition character = null;
                    bool known = library != null && library.TryGetCharacter(entry.CharacterId, out character);
                    string name = known ? character.DisplayName : entry.CharacterId;
                    row.nameText.text = known && Languages != null ? Languages.Text("name." + entry.CharacterId, name) : name;
                    row.nameText.color = known ? character.NameColor : Color.white;
                }
            }

            if (row.bodyText == null)
                return;
            // Rows are fresh clones of the template, so only a choice row changes colour.
            bool choice = entry.Kind == HistoryEntryKind.Choice;
            string text = TextOf != null ? TextOf(entry) : entry.Text;
            row.bodyText.text = choice ? "→ " + text : text;
            if (choice)
                row.bodyText.color = row.choiceColor;
        }
    }
}

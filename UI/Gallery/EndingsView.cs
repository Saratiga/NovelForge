using System;
using System.Collections.Generic;
using NovelForge.Runtime;
using TMPro;
using UnityEngine;

namespace NovelForge.UI
{
    // The endings screen: one row per ending of the story, its title once reached in any playthrough, hidden before.
    public class EndingsView : MonoBehaviour
    {
        [Serializable]
        public struct Ending
        {
            // A name from the script's 'end'.
            public string id;
            public string title;
        }

        [SerializeField] internal Ending[] endings = new Ending[0];
        // Rows are copies of this text, placed right after it among its siblings.
        [SerializeField] internal TMP_Text rowTemplate;
        [SerializeField] internal string hiddenText = "???";

        // Set by NovelFlow. Null shows the source titles.
        internal NovelLanguages Languages;

        private readonly List<TMP_Text> _rows = new();

        private string Translated(string key, string source) => Languages != null ? Languages.Text(key, source) : source;

        public void Show(PlayerProgress progress)
        {
            if (rowTemplate == null)
            {
                Debug.LogError("NovelForge: EndingsView has no row template — not showing endings.");
                return;
            }
            rowTemplate.gameObject.SetActive(false);
            while (_rows.Count < endings.Length)
            {
                TMP_Text row = Instantiate(rowTemplate, rowTemplate.transform.parent);
                row.name = "Ending" + _rows.Count;
                row.transform.SetSiblingIndex(rowTemplate.transform.GetSiblingIndex() + 1 + _rows.Count);
                row.gameObject.SetActive(true);
                _rows.Add(row);
            }
            for (int i = 0; i < endings.Length; i++)
            {
                bool reached = progress != null && progress.HasEnding(endings[i].id);
                _rows[i].text = reached ? Translated("ending." + endings[i].id, endings[i].title) : Translated("ui.endingHidden", hiddenText);
            }
        }
    }
}

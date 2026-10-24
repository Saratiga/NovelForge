using TMPro;
using UnityEngine;

namespace NovelForge.UI
{
    // One row of the history panel; HistoryView clones the template row for every entry.
    public class HistoryEntryView : MonoBehaviour
    {
        [SerializeField] internal TMP_Text nameText;
        [SerializeField] internal TMP_Text bodyText;
        [SerializeField] internal Color choiceColor = new(0.75f, 0.75f, 0.75f);
    }
}

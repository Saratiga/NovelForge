using System;
using System.Collections;
using System.Collections.Generic;
using NovelForge.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    public class ChoiceView : MonoBehaviour, IChoicePresenter
    {
        [SerializeField] internal Button[] optionButtons;
        // Optional: raised while the options show, so a click between them never reaches the full-screen advance area
        // under them, where it would queue an advance that swallows the line after the choice.
        [SerializeField] internal GameObject blocker;

        private void SetBlocker(bool up)
        {
            if (blocker != null)
                blocker.SetActive(up);
        }

        public void ResetView()
        {
            SetBlocker(false);
            if (optionButtons == null)
                return;
            foreach (Button button in optionButtons)
            {
                if (button == null)
                    continue;
                button.onClick.RemoveAllListeners();
                button.gameObject.SetActive(false);
            }
        }

        // A choice may have more options than the scene has buttons: a dropped option would be a branch nobody can take.
        private void AddButtonsUpTo(int count)
        {
            int had = optionButtons.Length;
            if (count <= had)
                return;
            Array.Resize(ref optionButtons, count);
            for (int i = had; i < count; i++)
            {
                optionButtons[i] = Instantiate(optionButtons[0], optionButtons[0].transform.parent);
                optionButtons[i].name = "Option" + i;
            }
        }

        public IEnumerator PresentChoices(IReadOnlyList<string> optionTexts, Action<int> onSelected)
        {
            if (optionButtons == null || optionButtons.Length == 0)
            {
                Debug.LogError("NovelForge: ChoiceView has no optionButtons wired — skipping choice.");
                yield break;
            }

            int count = optionTexts.Count;
            AddButtonsUpTo(count);

            int selected = -1;
            for (int i = 0; i < optionButtons.Length; i++)
            {
                if (i < count)
                {
                    int optionIndex = i;
                    optionButtons[i].gameObject.SetActive(true);
                    var label = optionButtons[i].GetComponentInChildren<TMPro.TMP_Text>();
                    if (label != null)
                    {
                        label.text = optionTexts[i];
                    }
                    else
                    {
                        Debug.LogError($"NovelForge: ChoiceView button {i} has no TMP_Text label child — showing blank button.");
                    }
                    optionButtons[i].onClick.AddListener(() => selected = optionIndex);
                }
                else
                {
                    optionButtons[i].gameObject.SetActive(false);
                }
            }

            SetBlocker(true);

            while (selected < 0)
                yield return null;

            SetBlocker(false);
            for (int i = 0; i < optionButtons.Length; i++)
            {
                optionButtons[i].onClick.RemoveAllListeners();
                optionButtons[i].gameObject.SetActive(false);
            }

            onSelected(selected);
        }
    }
}

using NovelForge.Runtime;
using TMPro;
using UnityEngine;

namespace NovelForge.UI
{
    // A fixed caption: the text for its key in the current language. It listens only while enabled and looks again when
    // enabled, so hidden panels and clones of templates need no list. With no LanguageRoot above it, it shows its source.
    [RequireComponent(typeof(TMP_Text))]
    public class LocalizedLabel : MonoBehaviour
    {
        [SerializeField] internal string key;
        [SerializeField] internal string sourceText;

        private NovelLanguages _languages;

        private void OnEnable()
        {
            LanguageRoot root = GetComponentInParent<LanguageRoot>(true);
            _languages = root != null ? root.Languages : null;
            if (_languages != null)
                _languages.Changed += Show;
            Show();
        }

        private void OnDisable()
        {
            if (_languages != null)
                _languages.Changed -= Show;
            _languages = null;
        }

        // A handler earlier in the same change may have destroyed this object; the event still calls it.
        private void Show()
        {
            if (this != null)
                GetComponent<TMP_Text>().text = _languages != null ? _languages.Text(key, sourceText) : sourceText;
        }
    }
}

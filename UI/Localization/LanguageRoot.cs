using NovelForge.Runtime;
using UnityEngine;

namespace NovelForge.UI
{
    // On the canvas: where LocalizedLabels under it find the novel's languages.
    public class LanguageRoot : MonoBehaviour
    {
        [SerializeField] internal NovelRunner runner;

        public NovelLanguages Languages => runner != null ? runner.Languages : null;
    }
}

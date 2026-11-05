using UnityEngine;

namespace NovelForge.Editor
{
    public enum NovelLanguage { Russian, English }

    [System.Serializable]
    public class NewNovelOptions
    {
        // The folder under Assets and the source of the script id: Latin letters, digits, '_' and '-'.
        public string name;
        public string title;
        public NovelLanguage language = NovelLanguage.Russian;
        public Font regular;
        // Optional: the regular font is used for bold text without it.
        public Font bold;
        public NovelForge.UI.NovelOrientation orientation;
    }
}

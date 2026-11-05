using NovelForge.Runtime;
using NovelForge.UI;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // What a generated scene is made from. The folder holding this asset is the novel's content root.
    [CreateAssetMenu(menuName = "NovelForge/Novel Setup", fileName = "Novel Setup")]
    public class NovelSetup : ScriptableObject
    {
        public string title;
        public string subtitle;
        // Saves belong to one story: a slot written under another id does not load.
        public string scriptId;
        public NovelScriptAsset story;
        public CharacterLibrary characters;
        public BackgroundLibrary backgrounds;
        public AudioLibrary audio;
        [Tooltip("The language of the script, library names, this setup and the theme's captions. Needed only with translations.")]
        public string sourceLanguageCode;
        [Tooltip("In that language: \"English\". The settings panel shows it.")]
        public string sourceLanguageName;
        public LanguageEntry[] languages = new LanguageEntry[0];
        public NovelTheme theme;

        [Tooltip("Portrait lays every screen out for tall phones. Rebuild the scene after changing it.")]
        public NovelOrientation orientation;

        [Tooltip("Relative to this asset's folder.")]
        public string scenePath = "Scenes/Main.unity";

        [Min(1)] public int manualSlots = 6;

        [Tooltip("World units; 10.8 is a 1080 pixel picture at 100 pixels per unit.")]
        public float stageHeightUnits = 10.8f;
        public float backgroundWidthUnits = 19.2f;

        [Tooltip("In the order the endings screen lists them. An empty list means no endings screen.")]
        public EndingsView.Ending[] endings = new EndingsView.Ending[0];

        // The folder of this asset; null for one not saved yet.
        public string ContentRoot
        {
            get
            {
                string path = AssetDatabase.GetAssetPath(this);
                return string.IsNullOrEmpty(path) ? null : FolderOf(path);
            }
        }

        internal static string FolderOf(string assetPath) => assetPath.Substring(0, assetPath.LastIndexOf('/'));
    }
}

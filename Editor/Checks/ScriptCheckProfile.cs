using NovelForge.Runtime;
using UnityEngine;

namespace NovelForge.Editor
{
    // What the script checks look at and the limits they hold it to. The Check Script window and a game's tests
    // load the same asset, so both see the same report. A missing library skips its id checks.
    [CreateAssetMenu(menuName = "NovelForge/Script Check Profile", fileName = "Script Check Profile")]
    public class ScriptCheckProfile : ScriptableObject
    {
        [SerializeField] internal NovelScriptAsset script;
        [SerializeField] internal CharacterLibrary characters;
        [SerializeField] internal BackgroundLibrary backgrounds;
        [SerializeField] internal AudioLibrary audio;
        [SerializeField] internal int maxLineLength = 180;
        [SerializeField] internal int maxChoiceLength = 60;
        [SerializeField] internal int wordsPerMinute = 150;
        [SerializeField] internal int randomRuns = 500;
        [SerializeField] internal int seed = 1;
        [Tooltip("Report every line of text without an @id. Stamp Line Ids fixes them all.")]
        [SerializeField] internal bool requireLineIds;

        public NovelScriptAsset Script => script;
        public CharacterLibrary Characters => characters;
        public BackgroundLibrary Backgrounds => backgrounds;
        public AudioLibrary Audio => audio;
        public int MaxLineLength => maxLineLength;
        public int MaxChoiceLength => maxChoiceLength;
        public int WordsPerMinute => wordsPerMinute;
        public int RandomRuns => randomRuns;
        public int Seed => seed;
        public bool RequireLineIds => requireLineIds;
    }
}

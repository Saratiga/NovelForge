using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NovelForge.Runtime;
using NovelForge.UI;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // A playable novel from nothing: folders, starter story, libraries, theme, setup and scene.
    public class NewNovelWizard : EditorWindow
    {
        private static readonly Regex GoodName = new("^[A-Za-z]([A-Za-z0-9_-]*[A-Za-z0-9])?$", RegexOptions.Compiled);
        private static readonly Regex WordStart = new("(?<=[a-z0-9])(?=[A-Z])", RegexOptions.Compiled);

        // Names Unity gives a meaning of its own, under Assets or anywhere.
        private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "StreamingAssets", "Resources", "Editor", "Plugins", "Gizmos",
        };

        // Serialized, so a recompile keeps what was typed.
        [SerializeField] private NewNovelOptions _options = new() { name = "MyNovel", title = "My Novel" };

        internal static Func<NewNovelOptions, BuiltScene> Maker = MakeEverything;

        [MenuItem("NovelForge/New Novel")]
        private static void Open() => GetWindow<NewNovelWizard>("New Novel");

        private void OnGUI()
        {
            _options.name = EditorGUILayout.TextField("Folder name", _options.name);
            _options.title = EditorGUILayout.TextField("Title", _options.title);
            _options.language = (NovelLanguage)EditorGUILayout.EnumPopup("Captions", _options.language);
            _options.regular = (Font)EditorGUILayout.ObjectField("Regular font", _options.regular, typeof(Font), false);
            _options.bold = (Font)EditorGUILayout.ObjectField("Bold font", _options.bold, typeof(Font), false);
            _options.orientation = (NovelOrientation)EditorGUILayout.EnumPopup("Orientation", _options.orientation);

            string problem = Validate(_options);
            if (problem != null)
                EditorGUILayout.HelpBox(problem, MessageType.Error);
            string warning = Warning(_options);
            if (warning != null)
                EditorGUILayout.HelpBox(warning, MessageType.Warning);

            using (new EditorGUI.DisabledScope(problem != null))
            {
                if (GUILayout.Button("Create"))
                {
                    NovelSetup setup = Create(_options);
                    if (setup != null)
                        Selection.activeObject = setup;
                    GUIUtility.ExitGUI();
                }
            }
        }

        // Null when the novel can be created, otherwise why not.
        public static string Validate(NewNovelOptions options)
        {
            if (options == null)
                return "there are no options.";
            if (string.IsNullOrEmpty(options.name) || !GoodName.IsMatch(options.name))
                return "the name must start with a Latin letter, end with a letter or digit and hold only Latin letters, digits, '_' and '-'. The title can be anything.";
            if (ReservedNames.Contains(options.name))
                return $"Unity gives the folder name '{options.name}' a meaning of its own. Choose another.";
            if (string.IsNullOrWhiteSpace(options.title))
                return "the title cannot be empty.";
            string root = "Assets/" + options.name;
            if (Directory.Exists(root))
                return $"{root} already exists; nothing there is overwritten.";
            return null;
        }

        // Something worth knowing that does not stop creation.
        public static string Warning(NewNovelOptions options)
        {
            if (options != null && options.language == NovelLanguage.Russian && options.regular == null)
                return "The default TMP font has no Cyrillic, so the text will show as squares. Choose a font with Cyrillic.";
            return null;
        }

        // Makes everything and opens the scene, after asking about unsaved changes in the open one. Null when the user
        // cancels. Null, with one error logged and no folder left behind, for bad options or a failure on the way; a failure
        // while the scene was being built leaves that unsaved scene open.
        public static NovelSetup Create(NewNovelOptions options)
        {
            string problem = Validate(options);
            if (problem != null)
            {
                Debug.LogError("NovelForge: the novel was not created — " + problem);
                return null;
            }
            if (!NovelSceneBuilder.AskToSaveScenes())
                return null;
            string root = "Assets/" + options.name;
            try
            {
                // The setup Build returns: making its scene unloads and reloads assets, so the first object may be gone.
                BuiltScene built = Maker(options);
                if (built != null)
                    return built.Setup;
            }
            catch (Exception e)
            {
                Debug.LogError($"NovelForge: the novel was not created — {e.Message}\n{e.StackTrace}");
            }
            Remove(root);
            return null;
        }

        internal static BuiltScene MakeEverything(NewNovelOptions options)
        {
            TmpEssentials.EnsureImported();
            return NovelSceneBuilder.BuildAsked(CreateAssets(options));
        }

        // A half-made folder would make the wizard refuse the same name next time.
        private static void Remove(string root)
        {
            AssetDatabase.DeleteAsset(root);
            if (Directory.Exists(root))
                Directory.Delete(root, true);
            if (File.Exists(root + ".meta"))
                File.Delete(root + ".meta");
            AssetDatabase.Refresh();
        }

        internal static bool NeedsBoldAsset(Font regular, Font bold) => bold != null && bold != regular;

        internal static NovelSetup CreateAssets(NewNovelOptions options)
        {
            string root = "Assets/" + options.name;
            foreach (string folder in new[] { "Art/Characters", "Art/Backgrounds", "Art/CG", "Audio/Music", "Audio/Sfx", "Story", "Content/Characters", "Fonts" })
                NovelContentBuilder.EnsureFolder(root + "/" + folder);
            File.WriteAllText(root + "/" + NovelContentImportRules.MarkerFileName, string.Empty);

            string storyPath = $"{root}/Story/{options.name}.nfscript";
            File.WriteAllText(storyPath, StarterScript(options.language), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(storyPath);

            NovelTheme theme = CreateAsset<NovelTheme>(root + "/Novel Theme.asset");
            theme.captions = options.language == NovelLanguage.Russian ? NovelCaptions.Russian() : NovelCaptions.English();
            theme.bodyFont = NovelFontAssets.GetOrCreate(options.regular, $"{root}/Fonts/{options.name}-Regular SDF.asset");
            theme.boldFont = NeedsBoldAsset(options.regular, options.bold)
                ? NovelFontAssets.GetOrCreate(options.bold, $"{root}/Fonts/{options.name}-Bold SDF.asset")
                : theme.bodyFont;
            EditorUtility.SetDirty(theme);

            bool russian = options.language == NovelLanguage.Russian;
            var guide = CreateAsset<CharacterDefinition>(root + "/Content/Characters/guide.asset");
            guide.id = "guide";
            guide.displayName = russian ? "Проводник" : "Guide";
            EditorUtility.SetDirty(guide);
            var characters = CreateAsset<CharacterLibrary>(root + "/Content/CharacterLibrary.asset");
            characters.characters = new[] { guide };
            EditorUtility.SetDirty(characters);

            NovelSetup setup = CreateAsset<NovelSetup>(root + "/Novel Setup.asset");
            setup.title = options.title;
            setup.orientation = options.orientation;
            if (options.orientation == NovelOrientation.Portrait)
            {
                // For art made tall: 1080 by 1920 pixels at 100 pixels per unit.
                setup.stageHeightUnits = 19.2f;
                setup.backgroundWidthUnits = 10.8f;
            }
            setup.subtitle = string.Empty;
            setup.scriptId = ScriptIdFor(options.name);
            setup.story = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(storyPath);
            setup.theme = theme;
            setup.characters = characters;
            setup.endings = new[]
            {
                new EndingsView.Ending { id = "first", title = russian ? "Первый финал" : "First ending" },
                new EndingsView.Ending { id = "second", title = russian ? "Второй финал" : "Second ending" },
            };
            NovelContentBuilder.Rebuild(setup);

            var profile = CreateAsset<ScriptCheckProfile>(root + "/Story/Check Profile.asset");
            profile.script = setup.story;
            profile.characters = setup.characters;
            profile.backgrounds = setup.backgrounds;
            profile.audio = setup.audio;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return setup;
        }

        internal static string ScriptIdFor(string name) =>
            WordStart.Replace(name, "-").Replace('_', '-').ToLowerInvariant();

        internal static string StarterScript(NovelLanguage language) => language == NovelLanguage.Russian
            ? "// Стартовая история. Замените её своей: синтаксис описан в USAGE.md пакета.\n" +
              "label start\n" +
              "> Здесь начинается ваша история.\n" +
              "guide: Скрипт лежит в папке Story, арт и звук кладутся в Art и Audio.\n" +
              "choice\n" +
              "\"Первый путь\" -> first_way\n" +
              "\"Второй путь\" -> second_way\n" +
              "label first_way\n" +
              "> Вы выбрали первый путь.\n" +
              "end first\n" +
              "label second_way\n" +
              "> Вы выбрали второй путь.\n" +
              "end second\n"
            : "// The starter story. Replace it with your own: USAGE.md in the package describes the syntax.\n" +
              "label start\n" +
              "> Your story starts here.\n" +
              "guide: The script is in the Story folder; art and sound go into Art and Audio.\n" +
              "choice\n" +
              "\"The first way\" -> first_way\n" +
              "\"The second way\" -> second_way\n" +
              "label first_way\n" +
              "> You took the first way.\n" +
              "end first\n" +
              "label second_way\n" +
              "> You took the second way.\n" +
              "end second\n";

        private static T CreateAsset<T>(string path) where T : ScriptableObject
        {
            var asset = CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NovelForge.Runtime;
using NovelForge.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NovelForge.Editor
{
    // Generates a novel's scene from a NovelSetup and a NovelTheme. The scene is never edited by hand: rebuilding is
    // always safe, and a hand edit is lost on the next rebuild. A game's own additions go in an INovelSceneExtension.
    public static class NovelSceneBuilder
    {
        // A build replaces the open scene. A batch run has nobody to ask.
        internal static bool AskUser() => Application.isBatchMode || EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();

        internal static Func<bool> AskToSaveScenes = AskUser;

        [MenuItem("NovelForge/Rebuild Scene")]
        private static void RebuildFromMenu()
        {
            NovelSetup[] all = AssetDatabase.FindAssets("t:NovelSetup")
                .Select(guid => AssetDatabase.LoadAssetAtPath<NovelSetup>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(setup => setup != null)
                .ToArray();
            NovelSetup setup = FindSetup(all, Selection.activeObject as NovelSetup, out string error);
            if (setup == null)
            {
                Debug.LogError("NovelForge: " + error);
                return;
            }
            Build(setup);
        }

        // Builds and saves the scene, and adds it to Build Settings if it is not there. Asks about unsaved changes in
        // the open scene first. Null when the user cancels, or, with one error logged, for a setup that cannot be built.
        public static BuiltScene Build(NovelSetup setup) =>
            CanBuild(setup) && AskToSaveScenes() ? Make(setup) : null;

        // For a caller that has already asked.
        internal static BuiltScene BuildAsked(NovelSetup setup) => CanBuild(setup) ? Make(setup) : null;

        private static bool CanBuild(NovelSetup setup)
        {
            string problem = Validate(setup);
            if (problem != null)
            {
                Debug.LogError("NovelForge: the scene was not built — " + problem);
                return false;
            }
            if (setup.ContentRoot == null)
            {
                Debug.LogError($"NovelForge: the scene was not built — setup '{setup.name}' is not saved as an asset, so its scene has no place.");
                return false;
            }
            return true;
        }

        private static BuiltScene Make(NovelSetup setup)
        {
            string setupPath = AssetDatabase.GetAssetPath(setup);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // A new scene unloads assets nothing in it uses, the setup and its story among them: load them again.
            setup = AssetDatabase.LoadAssetAtPath<NovelSetup>(setupPath);
            BuiltScene built = BuildIntoActiveScene(setup);
            string path = ScenePathFor(setupPath, setup.scenePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (!EditorSceneManager.SaveScene(scene, path))
            {
                Debug.LogError($"NovelForge: the scene could not be saved to '{path}'.");
                return null;
            }
            EditorBuildSettings.scenes = WithScene(EditorBuildSettings.scenes, path);
            AssetDatabase.SaveAssets();
            return built;
        }

        // Saves nothing. Tests build on an unsaved scene: a new scene would unload objects that are not assets.
        internal static BuiltScene BuildIntoActiveScene(NovelSetup setup)
        {
            IReadOnlyList<string> emptyCaptions = setup.theme.captions.EmptyFields(setup.languages != null && setup.languages.Length > 0);
            if (emptyCaptions.Count > 0)
                Debug.LogWarning($"NovelForge: the theme's captions have no {string.Join(", ", emptyCaptions)}: those labels stay empty.");
            foreach (string name in MissingEndings(setup))
                Debug.LogWarning($"NovelForge: the script ends with 'end {name}', but the setup's endings list has no '{name}': the endings screen will not show it.");

            BuiltScene built = Compose(setup, SceneManager.GetActiveScene());
            RunExtensions(built);
            built.FinishAddedPanels();
            ConfigureLayout(built);
            return built;
        }

        // Null when the setup can be built, otherwise what is missing.
        public static string Validate(NovelSetup setup)
        {
            if (setup == null)
                return "there is no setup.";
            if (setup.story == null)
                return $"setup '{setup.name}' has no story.";
            if (setup.theme == null)
                return $"setup '{setup.name}' has no theme.";
            if (setup.theme.captions == null)
                return $"theme '{setup.theme.name}' has no captions.";
            if (string.IsNullOrWhiteSpace(setup.scriptId))
                return $"setup '{setup.name}' has no scriptId, and a save needs one to tell its story.";
            string language = LanguageProblem(setup);
            if (language != null)
                return language;
            if (setup.stageHeightUnits <= 0f)
                return $"setup '{setup.name}' needs a stageHeightUnits above 0.";
            if (setup.backgroundWidthUnits <= 0f)
                return $"setup '{setup.name}' needs a backgroundWidthUnits above 0.";
            if (setup.endings == null)
                return $"setup '{setup.name}' has no endings list; an empty one means no endings screen.";
            if (setup.manualSlots < 1)
                return $"setup '{setup.name}' needs manualSlots of at least 1.";
            string path = setup.scenePath ?? string.Empty;
            if (!path.EndsWith(".unity", StringComparison.Ordinal) || Path.IsPathRooted(path) || path.Contains(".."))
                return $"setup '{setup.name}' needs a scenePath ending in .unity inside its folder, not '{path}'.";
            return null;
        }

        private static string LanguageProblem(NovelSetup setup)
        {
            if (setup.languages == null || setup.languages.Length == 0)
                return null;
            if (string.IsNullOrWhiteSpace(setup.sourceLanguageCode) || string.IsNullOrWhiteSpace(setup.sourceLanguageName))
                return $"setup '{setup.name}' has translations, so it needs sourceLanguageCode and sourceLanguageName.";
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { setup.sourceLanguageCode };
            foreach (LanguageEntry entry in setup.languages)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.code) || string.IsNullOrWhiteSpace(entry.name))
                    return $"setup '{setup.name}' has a language with no code or no name.";
                if (entry.file == null)
                    return $"setup '{setup.name}' has the language '{entry.code}' with no file.";
                if (!seen.Add(entry.code))
                    return $"setup '{setup.name}' lists the language code '{entry.code}' twice, or as its source language.";
            }
            return null;
        }

        // The 'end' names of the script that the setup's endings list does not have.
        internal static IReadOnlyList<string> MissingEndings(NovelSetup setup)
        {
            var listed = new HashSet<string>(setup.endings.Select(e => e.id));
            var missing = new List<string>();
            foreach (string line in (setup.story.Source ?? string.Empty).Split('\n'))
            {
                if (DslGrammar.TryParseEnd(line.Trim(), out string name) && name != null && listed.Add(name))
                    missing.Add(name);
            }
            return missing;
        }

        // The selected setup, or the only one in the project.
        internal static NovelSetup FindSetup(IReadOnlyList<NovelSetup> all, NovelSetup selected, out string error)
        {
            error = null;
            if (selected != null)
                return selected;
            if (all.Count == 1)
                return all[0];
            error = all.Count == 0
                ? "there is no Novel Setup in the project. Run NovelForge → New Novel, or create one."
                : "there are several Novel Setups: select the one to build.";
            return null;
        }

        internal static string ScenePathFor(string setupAssetPath, string scenePath) =>
            NovelSetup.FolderOf(setupAssetPath) + "/" + scenePath;

        internal static EditorBuildSettingsScene[] WithScene(EditorBuildSettingsScene[] scenes, string path)
        {
            if (scenes.Any(s => s.path == path))
                return scenes;
            return scenes.Append(new EditorBuildSettingsScene(path, true)).ToArray();
        }

        private static BuiltScene Compose(NovelSetup setup, Scene scene)
        {
            var kit = new NovelUiKit(setup.theme, setup.orientation);
            NovelCaptions captions = setup.theme.captions;
            StageBuilder.Result stage = StageBuilder.Build(setup);

            BuildEventSystem();
            Canvas canvas = BuildCanvas(kit.Metrics);

            RectTransform safeArea = kit.Node("SafeArea", canvas.transform);
            NovelUiKit.Stretch(safeArea);
            safeArea.gameObject.AddComponent<SafeAreaFitter>();
            RectTransform gameplay = kit.Node("Gameplay", safeArea);
            NovelUiKit.Stretch(gameplay);
            DialogueBuilder.Result dialogue = DialogueBuilder.Build(kit, gameplay, setup, stage);

            bool withEndings = setup.endings.Length > 0;
            TitleBuilder.Result title = TitleBuilder.Build(kit, canvas.transform, setup, withEndings);

            RectTransform panelsRoot = kit.Node("Panels", canvas.transform);
            NovelUiKit.Stretch(panelsRoot);
            PanelBuilders.Menu menu = PanelBuilders.BuildMenu(kit, panelsRoot);
            var (saveLoad, saveLoadView, manualSlots) = PanelBuilders.BuildSaveLoad(kit, panelsRoot, setup);
            var (settings, settingsView, settingsRows) = PanelBuilders.BuildSettings(kit, panelsRoot, setup);
            var (galleryPanel, viewer, galleryView) = PanelBuilders.BuildGallery(kit, panelsRoot, setup);
            var panels = new List<NovelPanel> { menu.Panel, saveLoad, settings, galleryPanel, viewer };
            var openers = new List<NovelFlow.PanelOpener>
            {
                new() { button = title.Settings, panel = settings },
                new() { button = menu.Settings, panel = settings },
                new() { button = title.Gallery, panel = galleryPanel },
            };

            var game = new GameObject("Game");
            var runner = game.AddComponent<NovelRunner>();
            runner.script = setup.story;
            runner.dialogue = dialogue.Dialogue;
            runner.choices = dialogue.Choices;
            runner.audio = stage.Audio;
            runner.backgrounds = stage.Backgrounds;
            runner.actors = stage.Actors;
            runner.effects = stage.Effects;
            runner.sourceLanguageCode = setup.sourceLanguageCode;
            runner.sourceLanguageName = setup.sourceLanguageName;
            runner.languages = setup.languages ?? new LanguageEntry[0];
            canvas.gameObject.AddComponent<LanguageRoot>().runner = runner;
            runner.readingControls = dialogue.ReadingControls;
            runner.history = dialogue.History;
            var keyboard = game.AddComponent<ReadingKeyboardInput>();
            keyboard.history = dialogue.History;
            keyboard.runner = runner;
            keyboard.escapeClosesHistory = false;
            runner.readingKeyboard = keyboard;
            var autoSave = game.AddComponent<AutoSave>();
            autoSave.runner = runner;

            var flow = game.AddComponent<NovelFlow>();
            flow.runner = runner;
            flow.story = setup.story;
            flow.scriptId = setup.scriptId;
            flow.slotIds = manualSlots;
            flow.orientation = setup.orientation;
            flow.titleScreen = title.Root.gameObject;
            flow.gameplayUi = gameplay.gameObject;
            flow.storyLayer = dialogue.StoryLayer;
            flow.chrome = dialogue.Chrome;
            flow.hideUiButton = dialogue.HideUiButton;
            flow.revealArea = dialogue.Reveal;
            flow.history = dialogue.History;
            flow.readingKeyboard = keyboard;
            flow.autoSave = autoSave;
            flow.quickSave = dialogue.QuickSave;
            flow.menuPanel = menu.Panel;
            flow.saveLoadPanel = saveLoad;
            flow.saveLoadView = saveLoadView;
            flow.settingsPanel = settings;
            flow.settingsView = settingsView;
            flow.galleryPanel = galleryPanel;
            flow.galleryView = galleryView;
            flow.galleryButton = title.Gallery;
            flow.newGameButton = title.NewGame;
            flow.continueButton = title.Continue;
            flow.loadGameButton = title.Load;
            flow.exitButton = title.Exit;
            flow.menuButton = dialogue.MenuButton;
            flow.menuSaveButton = menu.Save;
            flow.menuLoadButton = menu.Load;
            flow.menuTitleButton = menu.Title;

            if (withEndings)
            {
                var (endingsPanel, endingsView) = PanelBuilders.BuildEndings(kit, panelsRoot, setup);
                flow.endingsPanel = endingsPanel;
                flow.endingsView = endingsView;
                panels.Add(endingsPanel);
                openers.Add(new NovelFlow.PanelOpener { button = title.Endings, panel = endingsPanel });
            }
            flow.panels = panels.ToArray();
            flow.openers = openers.ToArray();

            var shotTour = game.AddComponent<NovelShotTour>();
            shotTour.flow = flow;
            shotTour.advance = dialogue.Advance;
            shotTour.nameText = dialogue.NameText;

            return new BuiltScene
            {
                Setup = setup,
                Kit = kit,
                Scene = scene,
                Canvas = canvas,
                PanelsRoot = panelsRoot,
                TitleRoot = title.Root,
                TitleColumn = title.Column,
                MenuColumn = menu.Column,
                Flow = flow,
                Runner = runner,
                Game = game,
                ShotTour = shotTour,
                Dialogue = dialogue,
                AreaHeights = new[] { settingsRows },
            };
        }

        private static void BuildEventSystem()
        {
            var eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>();
#if ENABLE_LEGACY_INPUT_MANAGER || !NOVELFORGE_INPUT_SYSTEM
            eventSystem.AddComponent<StandaloneInputModule>();
#else
            eventSystem.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>().AssignDefaultActions();
#endif
        }

        private static Canvas BuildCanvas(NovelLayoutMetrics metrics)
        {
            var canvasObject = new GameObject("UI", typeof(RectTransform));
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = metrics.CanvasReference;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = metrics.CanvasMatch;
            canvasObject.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        // By name, so panels from several extensions come in the same order on every build.
        internal static IReadOnlyList<Type> ExtensionTypes() =>
            TypeCache.GetTypesDerivedFrom<INovelSceneExtension>()
                .Where(type => !type.IsAbstract && !type.ContainsGenericParameters)
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
                .ToList();

        private static void RunExtensions(BuiltScene built)
        {
            foreach (Type type in ExtensionTypes())
            {
                try
                {
                    ((INovelSceneExtension)Activator.CreateInstance(type, true)).Extend(built);
                }
                catch (Exception e)
                {
                    Debug.LogError($"NovelForge: scene extension '{type.FullName}' failed — {e.Message}");
                }
            }
        }

        // Last, so it covers the buttons extensions added.
        private static void ConfigureLayout(BuiltScene built)
        {
            DialogueBuilder.Result dialogue = built.Dialogue;
            var tapTargets = new List<LayoutElement>();
            foreach (Button button in built.Canvas.GetComponentsInChildren<Button>(true))
            {
                if (button == dialogue.Advance || button == dialogue.Reveal)
                    continue;
                var element = button.GetComponent<LayoutElement>();
                if (element != null)
                    tapTargets.Add(element);
            }
            tapTargets.Add(dialogue.ReadingRow);
            tapTargets.AddRange(built.Kit.SettingsRows);
            var readingTexts = new List<TMPro.TMP_Text>(dialogue.HistoryTexts);
            readingTexts.AddRange(built.Kit.ReadingCaptions);
            var layout = built.Canvas.gameObject.AddComponent<LayoutProfile>();
            layout.bodyText = dialogue.BodyText;
            layout.nameText = dialogue.NameText;
            layout.buttons = tapTargets.ToArray();
            layout.readingTexts = readingTexts.ToArray();
            bool portrait = built.Kit.Orientation == NovelOrientation.Portrait;
            layout.normal = portrait ? built.Theme.portrait : built.Theme.normal;
            layout.compact = portrait ? built.Theme.portrait : built.Theme.compact;
            layout.heights = built.AreaHeights;
        }
    }
}

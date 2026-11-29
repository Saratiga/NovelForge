using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace NovelForge.Editor.Tests
{
    // Builds on an unsaved scene: saving one from a batch run in TestProject~ would write broken uGUI references.
    public class NovelSceneBuilderTests
    {
        private const string Story = "label start\n> One\nchoice\n\"A\" -> a\n\"B\" -> b\nlabel a\nend first\nlabel b\nend second\n";

        private readonly List<Object> _created = new();
        private NovelSetup _setup;
        private NovelTheme _theme;

        private class ExtraPanelExtension : INovelSceneExtension
        {
            public static bool Enabled;
            public static PanelOpenerPlace Place = PanelOpenerPlace.Title;

            public void Extend(BuiltScene scene)
            {
                if (!Enabled)
                    return;
                NovelPanel panel = scene.AddPanel("Extra", "Extra heading", Place, out RectTransform column);
                scene.Kit.BodyText("ExtraBody", column, "text", 30f);
                panel.name = "Extra";
            }
        }

        [SetUp]
        public void SetUp()
        {
            // First: a new scene unloads objects that are not assets, like the ones made below.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _theme = Make<NovelTheme>();
            _theme.captions = NovelCaptions.English();
            _setup = Make<NovelSetup>();
            _setup.title = "My Title";
            _setup.subtitle = "My Subtitle";
            _setup.scriptId = "my-story";
            _setup.story = Make<NovelScriptAsset>();
            _setup.story.Source = Story;
            _setup.characters = Make<CharacterLibrary>();
            _setup.backgrounds = Make<BackgroundLibrary>();
            _setup.audio = Make<AudioLibrary>();
            _setup.theme = _theme;
            _setup.endings = new[]
            {
                new EndingsView.Ending { id = "first", title = "First" },
                new EndingsView.Ending { id = "second", title = "Second" },
            };
        }

        [TearDown]
        public void TearDown()
        {
            ExtraPanelExtension.Enabled = false;
            ExtraPanelExtension.Place = PanelOpenerPlace.Title;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (Object obj in _created)
                Object.DestroyImmediate(obj);
            _created.Clear();
        }

        private T Make<T>() where T : ScriptableObject
        {
            return Keep(ScriptableObject.CreateInstance<T>());
        }

        private T Keep<T>(T obj) where T : Object
        {
            _created.Add(obj);
            return obj;
        }

        private BuiltScene Build() => NovelSceneBuilder.BuildIntoActiveScene(_setup);

        private static Transform Find(BuiltScene built, string name) =>
            built.Scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == name);

        private static string TextOf(Transform t) => t.GetComponentInChildren<TMP_Text>(true).text;

        // A top-level extension need not have a public constructor.
        internal class InternalConstructorExtension : INovelSceneExtension
        {
            public static int Runs;

            internal InternalConstructorExtension()
            {
            }

            public void Extend(BuiltScene scene) => Runs++;
        }

        internal abstract class AbstractExtension : INovelSceneExtension
        {
            public abstract void Extend(BuiltScene scene);
        }

        internal class GenericExtension<T> : INovelSceneExtension
        {
            public void Extend(BuiltScene scene)
            {
            }
        }

        [Test]
        public void ExtensionTypes_AreConcreteAndInAStableOrder()
        {
            var types = NovelSceneBuilder.ExtensionTypes();

            Assert.That(types, Has.Member(typeof(InternalConstructorExtension)));
            Assert.That(types, Has.No.Member(typeof(AbstractExtension)));
            Assert.That(types, Has.No.Member(typeof(GenericExtension<>)));
            Assert.That(types.Select(t => t.FullName).ToList(), Is.EqualTo(types.Select(t => t.FullName).OrderBy(n => n, System.StringComparer.Ordinal).ToList()));
        }

        [Test]
        public void Extension_WithoutAPublicConstructor_Runs()
        {
            InternalConstructorExtension.Runs = 0;

            Build();

            Assert.That(InternalConstructorExtension.Runs, Is.EqualTo(1));
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void Validate_RefusesNoManualSlots(int slots)
        {
            _setup.manualSlots = slots;

            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("manualSlots"));
        }

        [TestCase("")]
        [TestCase("C:/Elsewhere/Main.unity")]
        [TestCase("/Main.unity")]
        [TestCase("../Main.unity")]
        [TestCase("Scenes/Main")]
        public void Validate_RefusesABadScenePath(string path)
        {
            _setup.scenePath = path;

            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("scenePath"));
        }

        [Test]
        public void Validate_RefusesNoEndingsList()
        {
            _setup.endings = null;

            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("endings"));
        }

        [Test]
        public void Build_UnsavedSetup_LeavesTheOpenSceneAlone()
        {
            Scene before = SceneManager.GetActiveScene();
            var marker = new GameObject("StillHere");
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("not saved as an asset"));

            Assert.That(NovelSceneBuilder.Build(_setup), Is.Null);

            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(before));
            Assert.That(marker != null, Is.True);
        }

        [Test]
        public void Wiring_ConnectsTheRightButtons()
        {
            NovelFlow flow = Build().Flow;

            Assert.That(flow.newGameButton.name, Is.EqualTo("NewGameButton"));
            Assert.That(flow.continueButton.name, Is.EqualTo("ContinueButton"));
            Assert.That(flow.loadGameButton.name, Is.EqualTo("LoadGameButton"));
            Assert.That(flow.exitButton.name, Is.EqualTo("ExitButton"));
            Assert.That(flow.menuButton.name, Is.EqualTo("MenuButton"));
            Assert.That(flow.hideUiButton.name, Is.EqualTo("HideUiButton"));
            Assert.That(flow.revealArea.name, Is.EqualTo("RevealArea"));
            Assert.That(flow.menuSaveButton.name, Is.EqualTo("SaveButton"));
            Assert.That(flow.menuLoadButton.name, Is.EqualTo("LoadButton"));
            Assert.That(flow.menuTitleButton.name, Is.EqualTo("TitleButton"));
            Assert.That(flow.menuSaveButton.transform.IsChildOf(flow.menuPanel.transform), Is.True);
            Assert.That(flow.menuPanel.closeButton.transform.IsChildOf(flow.menuPanel.transform), Is.True);
            Assert.That(flow.settingsPanel.GetComponent<SettingsView>(), Is.EqualTo(flow.settingsView));
            Assert.That(flow.saveLoadPanel.GetComponent<SaveLoadView>(), Is.EqualTo(flow.saveLoadView));
            Assert.That(flow.openers.Count(o => o.panel == flow.settingsPanel), Is.EqualTo(2), "from the title and from the menu");
        }

        // Later siblings draw and take clicks first.
        [Test]
        public void SiblingOrder_KeepsWhatCoversWhat()
        {
            BuiltScene built = Build();
            int Index(string name) => Find(built, name).GetSiblingIndex();

            Assert.That(Index("ReadingControls"), Is.GreaterThan(Index("Choices")), "the blocker must not cover the reading controls");
            Assert.That(Index("History"), Is.EqualTo(Find(built, "History").parent.childCount - 1), "history covers the rest of the chrome");
            Assert.That(Index("RevealArea"), Is.GreaterThan(Index("Chrome")));
            Assert.That(Index("Chrome"), Is.GreaterThan(Index("AdvanceArea")));
            Assert.That(Index("Panels"), Is.GreaterThan(Index("Title")));
            Assert.That(Index("Title"), Is.GreaterThan(Index("SafeArea")));
            Assert.That(Index("Options"), Is.GreaterThan(Index("ChoiceBlocker")));
        }

        [Test]
        public void KeyboardSubmit_BelongsToTheStory()
        {
            BuiltScene built = Build();

            foreach (string name in new[] { "RollbackButton", "AutoToggle", "SkipToggle", "HistoryButton", "QuickSaveButton", "QuickLoadButton", "TextSpeedSlider" })
                Assert.That(Find(built, name).GetComponent<Selectable>().navigation.mode, Is.EqualTo(Navigation.Mode.None), name);
        }

        [Test]
        public void Build_WiresEveryFlowField()
        {
            NovelFlow flow = Build().Flow;

            foreach (FieldInfo field in typeof(NovelFlow).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                if (field.GetCustomAttribute<SerializeField>() == null)
                    continue;
                object value = field.GetValue(flow);
                if (value is Object unityObject)
                    Assert.That(unityObject != null, Is.True, field.Name);
                else
                    Assert.That(value, Is.Not.Null, field.Name);
                if (value is System.Array array)
                    Assert.That(array.Length, Is.GreaterThan(0), field.Name);
            }
            foreach (NovelFlow.PanelOpener opener in flow.openers)
            {
                Assert.That(opener.button != null, Is.True);
                Assert.That(opener.panel != null, Is.True);
            }
            Assert.That(flow.scriptId, Is.EqualTo("my-story"));
            Assert.That(flow.story, Is.EqualTo(_setup.story));
        }

        [Test]
        public void Build_WiresRunnerAndPresenters()
        {
            NovelRunner runner = Build().Runner;

            Assert.That(runner.script, Is.EqualTo(_setup.story));
            Assert.That(runner.dialogue != null, Is.True);
            Assert.That(runner.dialogue.library, Is.EqualTo(_setup.characters));
            Assert.That(runner.dialogue.dialogueBox.advanceButton != null, Is.True);
            Assert.That(runner.dialogue.positionSlots.Select(s => s.position), Is.EqualTo(new[] { "left", "center", "right" }));
            Assert.That(runner.choices.optionButtons.Length, Is.EqualTo(4));
            Assert.That(runner.choices.blocker != null, Is.True);
            Assert.That(runner.choices.blocker.activeSelf, Is.False);
            Assert.That(runner.audio.library, Is.EqualTo(_setup.audio));
            Assert.That(runner.backgrounds.library, Is.EqualTo(_setup.backgrounds));
            Assert.That(runner.effects != null, Is.True);
            Assert.That(runner.effects.stageCamera != null, Is.True);
            Assert.That(runner.effects.fitter != null, Is.True);
            Assert.That(runner.readingControls.history, Is.EqualTo(runner.history));
            Assert.That(runner.readingKeyboard.history, Is.EqualTo(runner.history));
            Assert.That(runner.readingKeyboard.runner, Is.EqualTo(runner));
            Assert.That(runner.history.library, Is.EqualTo(_setup.characters));
        }

        [Test]
        public void StageFitter_ListsFadeAndFlashAsCovers()
        {
            _setup.backgroundWidthUnits = 25.6f;
            _setup.stageHeightUnits = 12f;

            ScreenEffectsPresenter effects = Build().Runner.effects;

            Assert.That(effects.fadeRenderer.sortingOrder, Is.EqualTo(30));
            Assert.That(effects.flashRenderer.sortingOrder, Is.EqualTo(31));
            Assert.That(effects.fadeRenderer.color.a, Is.EqualTo(0f));
            Assert.That(effects.fitter.coverRenderers, Has.Member(effects.fadeRenderer).And.Member(effects.flashRenderer));
            Assert.That(effects.fitter.backgroundWidthUnits, Is.EqualTo(25.6f));
            Assert.That(effects.fitter.referenceHeightUnits, Is.EqualTo(12f));
            Assert.That(effects.stageCamera.CompareTag("MainCamera"), Is.True);
            Assert.That(effects.stageCamera.orthographicSize, Is.EqualTo(6f));
        }

        [TestCase("AdvanceArea")]
        [TestCase("RevealArea")]
        [TestCase("NameText")]
        [TestCase("BodyText")]
        [TestCase("NamePlate")]
        [TestCase("Option0")]
        [TestCase("Option3")]
        [TestCase("ChoiceBlocker")]
        [TestCase("MenuButton")]
        [TestCase("HideUiButton")]
        [TestCase("HistoryButton")]
        [TestCase("AutoToggle")]
        [TestCase("SkipToggle")]
        [TestCase("QuickSaveButton")]
        [TestCase("QuickLoadButton")]
        [TestCase("Slot0")]
        [TestCase("AutoSlot")]
        [TestCase("QuickSlot")]
        [TestCase("NewGameButton")]
        [TestCase("ContinueButton")]
        [TestCase("LoadGameButton")]
        [TestCase("ExitButton")]
        [TestCase("EndingsButton")]
        [TestCase("GalleryButton")]
        [TestCase("SettingsButton")]
        [TestCase("TextSpeedSlider")]
        [TestCase("MusicSlider")]
        [TestCase("FullScreenToggle")]
        public void Names_StayAsToolsExpect(string name)
        {
            Assert.That(Find(Build(), name) != null, Is.True, name);
        }

        [Test]
        public void Slots_FollowManualSlots()
        {
            _setup.manualSlots = 4;

            BuiltScene built = Build();

            SaveLoadView.SlotUI[] slots = built.Flow.saveLoadView.slots;
            Assert.That(slots.Select(s => s.slotId), Is.EqualTo(new[] { "auto", "quick", "slot-0", "slot-1", "slot-2", "slot-3" }));
            Assert.That(slots.Select(s => s.loadOnly), Is.EqualTo(new[] { true, true, false, false, false, false }));
            Assert.That(built.Flow.slotIds, Is.EqualTo(new[] { "slot-0", "slot-1", "slot-2", "slot-3" }));
            Assert.That(slots.All(s => s.button != null && s.label != null && s.date != null && s.thumbnail != null), Is.True);
            float rows = Find(built, "Slots").GetComponent<LayoutElement>().preferredHeight;
            Assert.That(rows, Is.EqualTo(2 * 140f + 24f));
        }

        [Test]
        public void Panels_HaveAFullScreenRootAndASafeAreaContent()
        {
            BuiltScene built = Build();

            Assert.That(built.Flow.panels.Length, Is.GreaterThanOrEqualTo(6));
            foreach (NovelPanel panel in built.Flow.panels)
            {
                var rect = (RectTransform)panel.transform;
                Assert.That(rect.parent, Is.EqualTo(built.PanelsRoot), panel.name);
                Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero), panel.name);
                Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one), panel.name);
                Assert.That(panel.gameObject.activeSelf, Is.False, panel.name);
                Assert.That(panel.closeButton != null, Is.True, panel.name);
                if (panel != built.Flow.galleryView.viewerPanel)
                    Assert.That(panel.transform.Find("Content").GetComponent<SafeAreaFitter>() != null, Is.True, panel.name);
            }
        }

        [Test]
        public void Gameplay_DoesNotHoldThePanels()
        {
            BuiltScene built = Build();

            Assert.That(built.Flow.menuPanel.transform.IsChildOf(built.Flow.gameplayUi.transform), Is.False);
            Assert.That(built.Flow.saveLoadPanel.transform.IsChildOf(built.Flow.gameplayUi.transform), Is.False);
        }

        [Test]
        public void Captions_ComeFromTheTheme()
        {
            _theme.captions.newGame = "Begin!";
            _theme.captions.saveLoad.empty = "Nothing here";

            BuiltScene built = Build();

            Assert.That(TextOf(Find(built, "NewGameButton")), Is.EqualTo("Begin!"));
            Assert.That(built.Flow.saveLoadView.texts.empty, Is.EqualTo("Nothing here"));
            Assert.That(TextOf(Find(built, "TitleText")), Is.EqualTo("My Title"));
            Assert.That(TextOf(Find(built, "Subtitle")), Is.EqualTo("My Subtitle"));
        }

        [Test]
        public void Colours_ComeFromTheTheme()
        {
            _theme.ink = new Color(0.1f, 0.2f, 0.3f);
            _theme.button = new Color(0.4f, 0.5f, 0.6f);
            _theme.accent = new Color(0.7f, 0.1f, 0.2f);

            BuiltScene built = Build();

            Assert.That(built.Runner.effects.stageCamera.backgroundColor, Is.EqualTo(_theme.ink));
            Assert.That(Find(built, "MenuButton").GetComponent<Image>().color, Is.EqualTo(_theme.button));
            Assert.That(built.Runner.history.entryTemplate.choiceColor, Is.EqualTo(_theme.accent));
        }

        [Test]
        public void Sizes_ComeFromTheTheme()
        {
            _theme.normal = new LayoutProfile.Sizes { body = 21f, name = 22f, button = 70f };
            _theme.compact = new LayoutProfile.Sizes { body = 41f, name = 42f, button = 110f };

            BuiltScene built = Build();

            LayoutProfile layout = built.Canvas.GetComponent<LayoutProfile>();
            Assert.That(layout.normal.body, Is.EqualTo(21f));
            Assert.That(layout.compact.button, Is.EqualTo(110f));
            Assert.That(layout.buttons, Has.Member(Find(built, "MenuButton").GetComponent<LayoutElement>()));
            Assert.That(layout.buttons, Has.Member(Find(built, "ReadingControls").GetComponent<LayoutElement>()));
            Assert.That(layout.buttons.All(b => b != null), Is.True);
            Assert.That(layout.readingTexts.Length, Is.GreaterThan(3));
        }

        [Test]
        public void OptionalSprites_ApplyWhenSet()
        {
            Texture2D texture = Keep(new Texture2D(4, 4));
            Sprite sprite = Keep(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero));
            _theme.titleBackground = sprite;
            _theme.buttonSprite = sprite;
            _theme.panelSprite = sprite;

            BuiltScene built = Build();

            Assert.That(built.TitleRoot.GetComponent<Image>().sprite, Is.EqualTo(sprite));
            Assert.That(Find(built, "MenuButton").GetComponent<Image>().sprite, Is.EqualTo(sprite));
            Assert.That(built.Flow.menuPanel.GetComponent<Image>().sprite, Is.EqualTo(sprite));
        }

        [Test]
        public void NoEndings_NoEndingsPanelOrButton()
        {
            _setup.endings = new EndingsView.Ending[0];
            _setup.story.Source = "> One\n";

            BuiltScene built = Build();

            Assert.That(built.Flow.endingsPanel == null, Is.True);
            Assert.That(built.Flow.endingsView == null, Is.True);
            Assert.That(Find(built, "EndingsButton") == null, Is.True);
        }

        [Test]
        public void Endings_ReachTheView()
        {
            EndingsView view = Build().Flow.endingsView;

            Assert.That(view.endings.Select(e => e.title), Is.EqualTo(new[] { "First", "Second" }));
            Assert.That(view.hiddenText, Is.EqualTo("???"));
            Assert.That(view.rowTemplate != null, Is.True);
        }

        [Test]
        public void EndName_MissingFromList_Warns()
        {
            _setup.endings = new[] { new EndingsView.Ending { id = "first", title = "First" } };
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("'second'"));

            Build();

            Assert.That(NovelSceneBuilder.MissingEndings(_setup), Is.EqualTo(new[] { "second" }));
        }

        [Test]
        public void EveryEndNameListed_NothingMissing()
        {
            Assert.That(NovelSceneBuilder.MissingEndings(_setup), Is.Empty);
        }

        [Test]
        public void Gallery_IsWired()
        {
            BuiltScene built = Build();

            GalleryView gallery = built.Flow.galleryView;
            Assert.That(gallery.library, Is.EqualTo(_setup.backgrounds));
            Assert.That(gallery.content != null, Is.True);
            Assert.That(gallery.cellTemplate.button != null, Is.True);
            Assert.That(gallery.cellTemplate.image != null, Is.True);
            Assert.That(gallery.cellTemplate.placeholder != null, Is.True);
            Assert.That(gallery.viewerPanel != null, Is.True);
            Assert.That(gallery.viewerImage != null, Is.True);
            Assert.That(built.Flow.panels, Has.Member(gallery.viewerPanel));
            Assert.That(built.Flow.openers.Any(o => o.panel == built.Flow.galleryPanel && o.button == built.Flow.galleryButton), Is.True);
            Assert.That(gallery.viewerPanel.GetComponent<GalleryViewerControls>().gallery, Is.EqualTo(gallery));
            Assert.That(gallery.previousButton.transform.IsChildOf(gallery.viewerPanel.transform), Is.True);
            Assert.That(gallery.nextButton.transform.IsChildOf(gallery.viewerPanel.transform), Is.True);
            Assert.That(gallery.previousButton != gallery.viewerPanel.closeButton, Is.True);
            Assert.That(gallery.nextButton.navigation.mode, Is.EqualTo(Navigation.Mode.None));
            Assert.That(gallery.nextButton.GetComponentInParent<SafeAreaFitter>(true) != null, Is.True, "a notch must not cover an arrow");
        }

        [Test]
        public void Extension_RunsAndItsPanelOpens()
        {
            ExtraPanelExtension.Enabled = true;

            BuiltScene built = Build();

            NovelPanel extra = built.Flow.panels.Single(p => p.name == "Extra");
            Assert.That(extra.gameObject.activeSelf, Is.False);
            Assert.That(built.Flow.openers.Any(o => o.panel == extra && o.button != null), Is.True);
            Transform column = Find(built, "ExtraBody").parent;
            Assert.That(column.GetChild(column.childCount - 1), Is.EqualTo(extra.closeButton.transform));
            LayoutProfile layout = built.Canvas.GetComponent<LayoutProfile>();
            Assert.That(layout.buttons, Has.Member(extra.closeButton.GetComponent<LayoutElement>()));
        }

        [Test]
        public void ExtensionButton_InTheMenu_StandsAboveResume()
        {
            ExtraPanelExtension.Enabled = true;
            ExtraPanelExtension.Place = PanelOpenerPlace.Menu;

            BuiltScene built = Build();

            Transform opener = built.MenuColumn.Find("ExtraButton");
            Assert.That(opener.GetSiblingIndex(), Is.LessThan(built.Flow.menuPanel.closeButton.transform.GetSiblingIndex()));
        }

        [Test]
        public void ExtensionButton_OnTheTitle_StandsAboveExit()
        {
            ExtraPanelExtension.Enabled = true;

            BuiltScene built = Build();

            Transform opener = built.TitleColumn.Find("ExtraButton");
            Assert.That(opener.GetSiblingIndex(), Is.LessThan(built.Flow.exitButton.transform.GetSiblingIndex()));
        }

        [Test]
        public void ExtensionText_InAColumn_IsWideEnoughToRead()
        {
            ExtraPanelExtension.Enabled = true;

            var text = (RectTransform)Find(Build(), "ExtraBody");

            Assert.That(text.sizeDelta.x, Is.EqualTo(1000f));
        }

        [Test]
        public void EmptyCaptions_BuildWithEmptyLabels_AndWarn()
        {
            _theme.captions = new NovelCaptions();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("captions.*newGame"));

            BuiltScene built = Build();

            Assert.That(TextOf(Find(built, "NewGameButton")), Is.Empty);
            Assert.That(Find(built, "AutoSlot") != null, Is.True);
        }

        [Test]
        public void HideUiButton_HasNoLabel()
        {
            Assert.That(Find(Build(), "HideUiButton").GetComponentInChildren<TMP_Text>(true) == null, Is.True);
        }

        [TestCase(1)]
        [TestCase(30)]
        public void Slots_FitOrScroll(int manualSlots)
        {
            _setup.manualSlots = manualSlots;

            BuiltScene built = Build();

            Transform scroll = Find(built, "SlotsScroll");
            Assert.That(scroll.GetComponent<ScrollRect>().content, Is.EqualTo(Find(built, "Slots")));
            Assert.That(Find(built, "Slots").IsChildOf(scroll), Is.True);
            float height = scroll.GetComponent<LayoutElement>().preferredHeight;
            Assert.That(height, Is.LessThanOrEqualTo(640f));
            if (manualSlots == 1)
                Assert.That(height, Is.EqualTo(140f), "one row needs no more than one row");
        }

        private LanguageEntry Russian() => new() { code = "ru", name = "Русский", file = Keep(new TextAsset("{}")) };

        private void WithRussian()
        {
            _setup.sourceLanguageCode = "en";
            _setup.sourceLanguageName = "English";
            _setup.languages = new[] { Russian() };
        }

        private static LocalizedLabel[] Labels(BuiltScene built) => built.Canvas.GetComponentsInChildren<LocalizedLabel>(true);

        [Test]
        public void EveryCaption_HasALabelWithItsKey()
        {
            WithRussian();
            BuiltScene built = Build();
            var missing = new List<string>();
            foreach (var field in typeof(NovelCaptions).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (field.FieldType != typeof(string) || field.Name == nameof(NovelCaptions.option) || field.Name == nameof(NovelCaptions.endingHidden))
                    continue;
                string source = (string)field.GetValue(_theme.captions);
                if (!Labels(built).Any(l => l.key == "ui." + field.Name && l.sourceText == source))
                    missing.Add(field.Name);
            }
            Assert.That(missing, Is.Empty);
        }

        [Test]
        public void Title_AndSubtitle_HaveLabels()
        {
            BuiltScene built = Build();

            Assert.That(Find(built, "TitleText").GetComponent<LocalizedLabel>().key, Is.EqualTo("title"));
            Assert.That(Find(built, "TitleText").GetComponent<LocalizedLabel>().sourceText, Is.EqualTo("My Title"));
            Assert.That(Find(built, "Subtitle").GetComponent<LocalizedLabel>().key, Is.EqualTo("subtitle"));
        }

        [Test]
        public void TextsWrittenAtRunTime_HaveNoLabels()
        {
            BuiltScene built = Build();

            Assert.That(Find(built, "Option0").GetComponentInChildren<LocalizedLabel>(true) == null, Is.True);
            Assert.That(Find(built, "Slot0").GetComponentInChildren<LocalizedLabel>(true) == null, Is.True);
            Assert.That(Find(built, "EndingRow").GetComponent<LocalizedLabel>() == null, Is.True);
        }

        [Test]
        public void Canvas_HasALanguageRoot_OnTheRunner()
        {
            BuiltScene built = Build();

            Assert.That(built.Canvas.GetComponent<LanguageRoot>().runner, Is.EqualTo(built.Runner));
        }

        [Test]
        public void Runner_GetsTheSetupsLanguages()
        {
            WithRussian();

            NovelRunner runner = Build().Runner;

            Assert.That(runner.sourceLanguageCode, Is.EqualTo("en"));
            Assert.That(runner.sourceLanguageName, Is.EqualTo("English"));
            Assert.That(runner.languages.Select(e => e.code), Is.EqualTo(new[] { "ru" }));
        }

        [Test]
        public void LanguageRow_AbsentWithNoEntries()
        {
            BuiltScene built = Build();

            Assert.That(Find(built, "LanguageRow") == null, Is.True);
            Assert.That(built.Flow.settingsView.languageButton == null, Is.True);
        }

        [Test]
        public void LanguageRow_PresentWithEntries()
        {
            WithRussian();

            BuiltScene built = Build();

            SettingsView view = built.Flow.settingsView;
            Assert.That(view.languageRow, Is.EqualTo(Find(built, "LanguageRow").gameObject));
            Assert.That(view.languageButton != null && view.languageName != null, Is.True);
            Assert.That(view.languageButton.transform.IsChildOf(view.languageRow.transform), Is.True);
            Assert.That(view.languageName.GetComponent<LocalizedLabel>() == null, Is.True, "the view writes the name");
        }

        private class LocalizingExtension : INovelSceneExtension
        {
            public static bool Enabled;

            public void Extend(BuiltScene scene)
            {
                if (!Enabled)
                    return;
                scene.AddPanel("Credits", "Credits", PanelOpenerPlace.None, out RectTransform column);
                scene.Kit.Localize(scene.Kit.BodyText("Tagged", column, "Text", 30f), "ui.tagged");
                scene.Kit.BodyText("Plain", column, "Text", 30f);
            }
        }

        [Test]
        public void ExtensionText_ThroughLocalize_HasALabel_AndAPlainStringNone()
        {
            LocalizingExtension.Enabled = true;
            try
            {
                BuiltScene built = Build();

                LocalizedLabel label = Find(built, "Tagged").GetComponent<LocalizedLabel>();
                Assert.That(label.key, Is.EqualTo("ui.tagged"));
                Assert.That(label.sourceText, Is.EqualTo("Text"));
                Assert.That(Find(built, "Plain").GetComponent<LocalizedLabel>() == null, Is.True);
            }
            finally
            {
                LocalizingExtension.Enabled = false;
            }
        }

        [Test]
        public void SettingsRows_AreInAScroll_WithHeightsForBothProfiles()
        {
            WithRussian();

            BuiltScene built = Build();

            Transform scroll = Find(built, "SettingsScroll");
            Assert.That(Find(built, "TextSpeedRow").IsChildOf(scroll), Is.True);
            Assert.That(Find(built, "LanguageRow").IsChildOf(scroll), Is.True);
            LayoutProfile.AreaHeight area = built.Canvas.GetComponent<LayoutProfile>().heights.Single(h => h.element.transform == scroll);
            Assert.That(area.normal, Is.EqualTo(720f), "eight rows overflow the scroll's height");
            Assert.That(area.compact, Is.EqualTo(720f));
        }

        [TestCase("TextSpeedRow")]
        [TestCase("MusicRow")]
        [TestCase("FullScreenToggle")]
        [TestCase("SkipUnreadToggle")]
        [TestCase("LanguageRow")]
        public void SettingsRows_GrowWithTheProfile(string name)
        {
            WithRussian();

            BuiltScene built = Build();

            LayoutProfile layout = built.Canvas.GetComponent<LayoutProfile>();
            Assert.That(layout.buttons, Has.Member(Find(built, name).GetComponent<LayoutElement>()));
        }

        [Test]
        public void Validate_RefusesARepeatedCode()
        {
            WithRussian();
            _setup.languages = new[] { Russian(), new LanguageEntry { code = "RU", name = "Ещё", file = Keep(new TextAsset("{}")) } };

            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("RU"));
        }

        [Test]
        public void Validate_RefusesACodeEqualToTheSource()
        {
            WithRussian();
            _setup.sourceLanguageCode = "RU";

            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("ru"));
        }

        [TestCase("", "Русский", true)]
        [TestCase(" ", "Русский", true)]
        [TestCase("ru", "", true)]
        [TestCase("ru", "Русский", false)]
        public void Validate_RefusesAnIncompleteEntry(string code, string name, bool withFile)
        {
            WithRussian();
            _setup.languages = new[] { new LanguageEntry { code = code, name = name, file = withFile ? Keep(new TextAsset("{}")) : null } };

            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("language"));
        }

        [TestCase("", "English")]
        [TestCase("en", "")]
        public void Validate_RefusesEntriesWithoutASource(string code, string name)
        {
            WithRussian();
            _setup.sourceLanguageCode = code;
            _setup.sourceLanguageName = name;

            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("sourceLanguage"));
        }

        [Test]
        public void Validate_PassesWithNoEntriesAndNoSource()
        {
            _setup.sourceLanguageCode = "";
            _setup.sourceLanguageName = "";
            _setup.languages = new LanguageEntry[0];

            Assert.That(NovelSceneBuilder.Validate(_setup), Is.Null);
        }

        [Test]
        public void EmptyLanguageCaption_MattersOnlyWithLanguages()
        {
            _theme.captions.language = "";
            using var log = new NovelForge.Runtime.Tests.LogCounter("language");

            Build();

            Assert.That(log.Warnings, Is.EqualTo(0));
        }

        // The emulator's notch stood over the corner buttons of the title.
        [TestCase("EndingsButton")]
        [TestCase("GalleryButton")]
        [TestCase("SettingsButton")]
        [TestCase("NewGameButton")]
        [TestCase("TitleText")]
        public void Title_KeepsItsContentInsideTheSafeArea(string name)
        {
            Assert.That(Find(Build(), name).GetComponentInParent<SafeAreaFitter>(true) != null, Is.True);
        }

        [Test]
        public void Title_BackgroundFillsTheScreen()
        {
            BuiltScene built = Build();

            Assert.That(built.TitleRoot.GetComponentInParent<SafeAreaFitter>(true) == null, Is.True);
            Assert.That(built.TitleRoot.GetComponent<Image>() != null, Is.True);
        }

        // Both sit under the safe area, and a notch's strip must not stay undimmed beside them.
        [TestCase("ChoiceBlocker")]
        [TestCase("Backdrop")]
        public void DimLayers_ReachTheScreensEdge(string name)
        {
            Transform layer = Find(Build(), name);

            Assert.That(layer.GetComponent<ScreenFill>() != null, Is.True);
            Assert.That(layer.GetComponent<Image>() != null, Is.True);
        }

        [Test]
        public void Gallery_FitsAPhoneInTheCompactProfile()
        {
            Transform scroll = Find(Build(), "Grid").parent.parent;

            Assert.That(scroll.GetComponent<LayoutElement>().preferredHeight, Is.LessThanOrEqualTo(640f));
        }

        [Test]
        public void Endings_ManyOfThemScroll()
        {
            _setup.endings = Enumerable.Range(0, 20).Select(i => new EndingsView.Ending { id = "e" + i, title = "E" + i }).ToArray();
            _setup.story.Source = "> One\n";

            BuiltScene built = Build();

            Transform scroll = Find(built, "EndingsScroll");
            Assert.That(built.Flow.endingsView.rowTemplate.transform.IsChildOf(scroll), Is.True);
            Assert.That(scroll.GetComponent<LayoutElement>().preferredHeight, Is.LessThanOrEqualTo(640f));
            Assert.That(scroll.GetComponent<ScrollRect>().content, Is.EqualTo(built.Flow.endingsView.rowTemplate.transform.parent));
        }

        [Test]
        public void Endings_AFewOfThemTakeTheirOwnHeight()
        {
            Transform scroll = Find(Build(), "EndingsScroll");

            Assert.That(scroll.GetComponent<LayoutElement>().preferredHeight, Is.EqualTo(2 * 72f + 18f));
        }

        [TestCase("")]
        [TestCase(null)]
        public void Validate_RefusesNoScriptId(string id)
        {
            _setup.scriptId = id;

            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("scriptId"));
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        public void Validate_RefusesAStageWithNoSize(float size)
        {
            _setup.stageHeightUnits = size;
            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("stageHeightUnits"));

            _setup.stageHeightUnits = 10.8f;
            _setup.backgroundWidthUnits = size;
            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("backgroundWidthUnits"));
        }

        [Test]
        public void ShotTour_IsInEveryScene_AndReadyToRun()
        {
            BuiltScene built = Build();

            NovelShotTour tour = built.ShotTour;
            Assert.That(tour.gameObject, Is.EqualTo(built.Game));
            Assert.That(tour.flow, Is.EqualTo(built.Flow));
            Assert.That(tour.advance, Is.EqualTo(built.Dialogue.Advance));
            Assert.That(tour.nameText, Is.EqualTo(built.Dialogue.NameText));
        }

        [Test]
        public void Validate_NamesWhatIsMissing()
        {
            Assert.That(NovelSceneBuilder.Validate(_setup), Is.Null);

            _setup.theme = null;
            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("theme"));

            _setup.theme = _theme;
            _setup.story = null;
            Assert.That(NovelSceneBuilder.Validate(_setup), Does.Contain("story"));

            Assert.That(NovelSceneBuilder.Validate(null), Is.Not.Null);
        }

        [Test]
        public void FindSetup_Chooses()
        {
            NovelSetup other = Make<NovelSetup>();

            Assert.That(NovelSceneBuilder.FindSetup(new NovelSetup[0], null, out string none), Is.Null);
            Assert.That(none, Is.Not.Null);
            Assert.That(NovelSceneBuilder.FindSetup(new[] { _setup }, null, out _), Is.EqualTo(_setup));
            Assert.That(NovelSceneBuilder.FindSetup(new[] { _setup, other }, other, out _), Is.EqualTo(other));
            Assert.That(NovelSceneBuilder.FindSetup(new[] { _setup, other }, null, out string many), Is.Null);
            Assert.That(many, Does.Contain("select"));
        }

        [Test]
        public void ScenePath_IsRelativeToTheSetup()
        {
            Assert.That(NovelSceneBuilder.ScenePathFor("Assets/Samples/NovelForge/0.6.0/Demo/Setup.asset", "GettingStarted.unity"),
                Is.EqualTo("Assets/Samples/NovelForge/0.6.0/Demo/GettingStarted.unity"));
            Assert.That(NovelSceneBuilder.ScenePathFor("Assets/Game/Setup.asset", "Scenes/Main.unity"),
                Is.EqualTo("Assets/Game/Scenes/Main.unity"));
        }

        [Test]
        public void BuildSettings_GainTheSceneOnce()
        {
            var first = new[] { new EditorBuildSettingsScene("Assets/A.unity", true) };

            EditorBuildSettingsScene[] added = NovelSceneBuilder.WithScene(first, "Assets/B.unity");
            EditorBuildSettingsScene[] again = NovelSceneBuilder.WithScene(added, "Assets/B.unity");

            Assert.That(added.Select(s => s.path), Is.EqualTo(new[] { "Assets/A.unity", "Assets/B.unity" }));
            Assert.That(again.Length, Is.EqualTo(2));
        }

        [Test]
        public void EventSystem_ModuleMatchesInput()
        {
            GameObject eventSystem = Find(Build(), "EventSystem").gameObject;

            Assert.That(eventSystem.GetComponent<EventSystem>() != null, Is.True);
#if ENABLE_LEGACY_INPUT_MANAGER || !NOVELFORGE_INPUT_SYSTEM
            Assert.That(eventSystem.GetComponent<StandaloneInputModule>() != null, Is.True);
#else
            Assert.That(eventSystem.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>() != null, Is.True);
#endif
        }

        [Test]
        public void ScreenSpaceCanvas_ScalesFrom1080p()
        {
            CanvasScaler scaler = Build().Canvas.GetComponent<CanvasScaler>();

            Assert.That(scaler.uiScaleMode, Is.EqualTo(CanvasScaler.ScaleMode.ScaleWithScreenSize));
            Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(1920, 1080)));
        }
    }
}

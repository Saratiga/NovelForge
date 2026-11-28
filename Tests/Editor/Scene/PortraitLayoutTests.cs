using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NovelForge.Editor.Tests
{
    // A portrait scene laid out at the sizes of the phones it is for.
    public class PortraitLayoutTests
    {
        private readonly List<Object> _created = new();
        private NovelSetup _setup;

        private static IEnumerable<object[]> Phones() => PhoneLayout.Cases();

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var theme = Make<NovelTheme>();
            theme.captions = NovelCaptions.Russian();
            _setup = Make<NovelSetup>();
            _setup.orientation = NovelOrientation.Portrait;
            _setup.title = "Название";
            _setup.subtitle = "Подзаголовок";
            _setup.scriptId = "story";
            _setup.story = Make<NovelScriptAsset>();
            _setup.story.Source = "label start\n> One\nend first\n";
            _setup.characters = Make<CharacterLibrary>();
            _setup.backgrounds = Make<BackgroundLibrary>();
            _setup.audio = Make<AudioLibrary>();
            _setup.theme = theme;
            _setup.endings = new[] { new EndingsView.Ending { id = "first", title = "Первый" } };
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (Object made in _created)
                Object.DestroyImmediate(made);
            _created.Clear();
        }

        private T Make<T>() where T : ScriptableObject
        {
            T made = ScriptableObject.CreateInstance<T>();
            _created.Add(made);
            return made;
        }

        private BuiltScene Build() => NovelSceneBuilder.BuildIntoActiveScene(_setup);

        private BuiltScene OnPhone(int width, int height, bool safeArea)
        {
            BuiltScene built = Build();
            PhoneLayout.Show(built, width, height, safeArea);
            return built;
        }

        [TestCaseSource(nameof(Phones))]
        public void Story_FitsTheSafeArea(int width, int height, bool safeArea)
        {
            BuiltScene built = OnPhone(width, height, safeArea);

            PhoneLayout.ShowStory(built, true);

            Rect safe = PhoneLayout.SafeRect(built, width, height, safeArea);
            Assert.That(PhoneLayout.Outside(built, safe), Is.Empty);
            Assert.That(PhoneLayout.TooSmall(built, width), Is.Empty);
        }

        [TestCaseSource(nameof(Phones))]
        public void Title_FitsTheSafeArea(int width, int height, bool safeArea)
        {
            BuiltScene built = OnPhone(width, height, safeArea);

            PhoneLayout.ShowTitle(built);

            Rect safe = PhoneLayout.SafeRect(built, width, height, safeArea);
            Assert.That(PhoneLayout.Outside(built, safe), Is.Empty);
            Assert.That(PhoneLayout.TooSmall(built, width), Is.Empty);
            Assert.That(PhoneLayout.Overlaps(built.TitleColumn), Is.Empty);
            Assert.That(ColumnOverlapsCorners(built), Is.False);
        }

        private static bool ColumnOverlapsCorners(BuiltScene built)
        {
            Rect column = PhoneLayout.WorldRect(built.TitleColumn);
            return new[] { built.Flow.galleryButton, built.Flow.exitButton }
                .Where(b => b != built.Flow.exitButton)
                .Any(b => PhoneLayout.WorldRect((RectTransform)b.transform).Overlaps(column));
        }

        [TestCaseSource(nameof(Phones))]
        public void ReadingRow_ButtonsDoNotOverlap_AndOptionsStayClearOfIt(int width, int height, bool safeArea)
        {
            BuiltScene built = OnPhone(width, height, safeArea);

            PhoneLayout.ShowStory(built, true);

            RectTransform row = built.Dialogue.ReadingControls.GetComponent<RectTransform>();
            Assert.That(PhoneLayout.Overlaps(row), Is.Empty);
            Rect rowRect = PhoneLayout.WorldRect(row);
            foreach (Button option in built.Dialogue.Choices.optionButtons)
                Assert.That(PhoneLayout.WorldRect((RectTransform)option.transform).Overlaps(rowRect), Is.False, option.name);
            RectTransform box = built.Dialogue.Dialogue.dialogueBox.GetComponent<RectTransform>();
            Assert.That(PhoneLayout.WorldRect(box).Overlaps(rowRect), Is.False, "the row stands above the box");
        }

        [TestCaseSource(nameof(Phones))]
        public void TopButtons_StayClearOfTheOptions(int width, int height, bool safeArea)
        {
            BuiltScene built = OnPhone(width, height, safeArea);

            PhoneLayout.ShowStory(built, true);

            Rect menu = PhoneLayout.WorldRect((RectTransform)built.Dialogue.MenuButton.transform);
            Rect hide = PhoneLayout.WorldRect((RectTransform)built.Dialogue.HideUiButton.transform);
            Assert.That(menu.Overlaps(hide), Is.False);
            foreach (Button option in built.Dialogue.Choices.optionButtons)
            {
                Assert.That(PhoneLayout.WorldRect((RectTransform)option.transform).Overlaps(menu), Is.False, option.name);
                Assert.That(PhoneLayout.WorldRect((RectTransform)option.transform).Overlaps(hide), Is.False, option.name);
            }
        }

        private void AssertPanelFits(System.Func<BuiltScene, NovelPanel> panel, int width, int height, bool safeArea)
        {
            BuiltScene built = OnPhone(width, height, safeArea);

            PhoneLayout.ShowPanel(built, panel(built));

            Rect safe = PhoneLayout.SafeRect(built, width, height, safeArea);
            Assert.That(PhoneLayout.Outside(built, safe), Is.Empty);
            Assert.That(PhoneLayout.ListsOutside(built, safe), Is.Empty);
            Assert.That(PhoneLayout.TooSmall(built, width), Is.Empty);
            Rect root = PhoneLayout.WorldRect((RectTransform)panel(built).transform);
            Rect canvas = PhoneLayout.WorldRect((RectTransform)built.Canvas.transform);
            Assert.That(root.yMax, Is.EqualTo(canvas.yMax).Within(0.5f), "the background reaches the top edge");
            Assert.That(root.yMin, Is.EqualTo(canvas.yMin).Within(0.5f), "and the bottom one");
        }

        [TestCaseSource(nameof(Phones))]
        public void Menu_FitsTheSafeArea(int width, int height, bool safeArea) =>
            AssertPanelFits(b => b.Flow.menuPanel, width, height, safeArea);

        [TestCaseSource(nameof(Phones))]
        public void SaveLoad_FitsTheSafeArea(int width, int height, bool safeArea) =>
            AssertPanelFits(b => b.Flow.saveLoadPanel, width, height, safeArea);

        [TestCaseSource(nameof(Phones))]
        public void Settings_FitsTheSafeArea(int width, int height, bool safeArea) =>
            AssertPanelFits(b => b.Flow.settingsPanel, width, height, safeArea);

        [TestCaseSource(nameof(Phones))]
        public void Settings_WithLanguages_FitsTheSafeArea(int width, int height, bool safeArea)
        {
            var file = new TextAsset("{}");
            _created.Add(file);
            _setup.sourceLanguageCode = "ru";
            _setup.sourceLanguageName = "Русский";
            _setup.languages = new[] { new LanguageEntry { code = "en", name = "English", file = file } };

            AssertPanelFits(b => b.Flow.settingsPanel, width, height, safeArea);
        }

        [TestCaseSource(nameof(Phones))]
        public void Endings_FitsTheSafeArea(int width, int height, bool safeArea) =>
            AssertPanelFits(b => b.Flow.endingsPanel, width, height, safeArea);

        [TestCaseSource(nameof(Phones))]
        public void Gallery_FitsTheSafeArea(int width, int height, bool safeArea) =>
            AssertPanelFits(b => b.Flow.galleryPanel, width, height, safeArea);

        [TestCaseSource(nameof(Phones))]
        public void Viewer_Arrows_AreInsideTheSafeArea(int width, int height, bool safeArea)
        {
            BuiltScene built = OnPhone(width, height, safeArea);

            PhoneLayout.ShowPanel(built, built.Flow.galleryView.viewerPanel);

            Rect safe = PhoneLayout.SafeRect(built, width, height, safeArea);
            Assert.That(PhoneLayout.Outside(built, safe), Is.Empty);
            Assert.That(PhoneLayout.TooSmall(built, width), Is.Empty);
        }

        [TestCaseSource(nameof(Phones))]
        public void History_FitsTheSafeArea(int width, int height, bool safeArea)
        {
            BuiltScene built = OnPhone(width, height, safeArea);

            PhoneLayout.ShowHistory(built);

            Rect safe = PhoneLayout.SafeRect(built, width, height, safeArea);
            Assert.That(PhoneLayout.Outside(built, safe), Is.Empty);
            Assert.That(PhoneLayout.ListsOutside(built, safe), Is.Empty);
            Assert.That(PhoneLayout.TooSmall(built, width), Is.Empty);
        }

        [Test]
        public void ManySlots_ScrollAndKeepBackOnScreen()
        {
            _setup.manualSlots = 30;

            AssertPanelFits(b => b.Flow.saveLoadPanel, 360, 640, true);
        }

        [Test]
        public void ManyEndings_ScrollAndKeepBackOnScreen()
        {
            _setup.endings = Enumerable.Range(0, 20).Select(i => new EndingsView.Ending { id = "e" + i, title = "Финал " + i }).ToArray();
            _setup.story.Source = "> One\n";

            AssertPanelFits(b => b.Flow.endingsPanel, 360, 640, true);
        }

        [Test]
        public void SettingsRows_HoldCaptionAboveControl()
        {
            BuiltScene built = OnPhone(360, 800, false);
            PhoneLayout.ShowPanel(built, built.Flow.settingsPanel);

            var row = built.Flow.settingsView.textSpeed.transform.parent as RectTransform;
            Rect caption = PhoneLayout.WorldRect(row.Find("Label") as RectTransform);
            Rect slider = PhoneLayout.WorldRect((RectTransform)built.Flow.settingsView.textSpeed.transform);

            Assert.That(caption.yMin, Is.GreaterThanOrEqualTo(slider.yMax - 0.5f));
            Assert.That(slider.width, Is.GreaterThan(900f), "a thumb needs the whole width");
            Assert.That(row.GetComponent<LayoutElement>().preferredHeight, Is.EqualTo(216f));
        }

        [Test]
        public void SettingsRows_KeepTheirCaption_UnderATallerButton()
        {
            _setup.theme.portrait.button = 200f;
            BuiltScene built = OnPhone(360, 800, false);
            PhoneLayout.ShowPanel(built, built.Flow.settingsPanel);

            var row = built.Flow.settingsView.textSpeed.transform.parent as RectTransform;
            Rect caption = PhoneLayout.WorldRect(row.Find("Label") as RectTransform);

            Assert.That(caption.height, Is.EqualTo(64f).Within(0.5f));
            Assert.That(row.GetComponent<LayoutElement>().preferredHeight, Is.EqualTo(272f));
        }

        [Test]
        public void SettingsRows_LeaveAGapBetweenCaptionAndControl()
        {
            BuiltScene built = OnPhone(360, 800, false);
            PhoneLayout.ShowPanel(built, built.Flow.settingsPanel);

            var row = built.Flow.settingsView.textSpeed.transform.parent as RectTransform;
            Rect caption = PhoneLayout.WorldRect(row.Find("Label") as RectTransform);
            Rect slider = PhoneLayout.WorldRect((RectTransform)built.Flow.settingsView.textSpeed.transform);

            Assert.That(caption.yMin - slider.yMax, Is.EqualTo(8f).Within(0.5f));
        }

        [TestCase(0f)]
        [TestCase(1f)]
        public void SliderHandle_StaysInsideItsRow_AtTheEnds(float end)
        {
            BuiltScene built = OnPhone(360, 800, false);
            PhoneLayout.ShowPanel(built, built.Flow.settingsPanel);
            Slider slider = built.Flow.settingsView.musicVolume;

            slider.normalizedValue = end;
            Canvas.ForceUpdateCanvases();

            Rect row = PhoneLayout.WorldRect(slider.transform.parent as RectTransform);
            Rect handle = PhoneLayout.WorldRect(slider.handleRect);
            Assert.That(handle.xMin, Is.GreaterThanOrEqualTo(row.xMin - 0.5f), "the scroll area clips what leaves the row");
            Assert.That(handle.xMax, Is.LessThanOrEqualTo(row.xMax + 0.5f), "the scroll area clips what leaves the row");
        }

        [Test]
        public void DialogueBox_StaysAtTheBottom_OnA21To9Phone()
        {
            BuiltScene built = OnPhone(360, 840, false);

            PhoneLayout.ShowStory(built, false);

            Rect box = PhoneLayout.WorldRect(built.Dialogue.Dialogue.dialogueBox.GetComponent<RectTransform>());
            Rect canvas = PhoneLayout.WorldRect((RectTransform)built.Canvas.transform);
            Assert.That(box.yMin - canvas.yMin, Is.LessThan(100f));
            Assert.That(box.height, Is.LessThan(canvas.height * 0.3f), "spare height goes to the stage");
            Assert.That(box.width, Is.GreaterThan(1000f));
        }

        [TestCaseSource(nameof(Phones))]
        public void DimLayer_ReachesTheScreenEdges(int width, int height, bool safeArea)
        {
            BuiltScene built = OnPhone(width, height, safeArea);

            PhoneLayout.ShowStory(built, true);

            Rect dim = PhoneLayout.WorldRect((RectTransform)built.Dialogue.Choices.blocker.transform);
            Rect canvas = PhoneLayout.WorldRect((RectTransform)built.Canvas.transform);
            Assert.That(dim.yMax, Is.EqualTo(canvas.yMax).Within(0.5f));
            Assert.That(dim.yMin, Is.EqualTo(canvas.yMin).Within(0.5f));
        }

        [Test]
        public void Canvas_IsWidthMatched_InPortrait()
        {
            CanvasScaler scaler = Build().Canvas.GetComponent<CanvasScaler>();

            Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(1080f, 2400f)));
            Assert.That(scaler.matchWidthOrHeight, Is.EqualTo(0f));
        }

        [Test]
        public void Layout_UsesThePortraitSizesInBothProfiles()
        {
            LayoutProfile layout = Build().Canvas.GetComponent<LayoutProfile>();

            Assert.That(layout.normal.button, Is.EqualTo(144f));
            Assert.That(layout.compact.button, Is.EqualTo(144f));
            Assert.That(layout.normal.body, Is.EqualTo(48f));
            Assert.That(layout.compact.name, Is.EqualTo(42f));
        }

        [Test]
        public void Flow_GetsTheOrientation()
        {
            Assert.That(Build().Flow.orientation, Is.EqualTo(NovelOrientation.Portrait));
        }

        [Test]
        public void Setup_IsLandscapeByDefault()
        {
            Assert.That(Make<NovelSetup>().orientation, Is.EqualTo(NovelOrientation.Landscape));
        }

        [Test]
        public void Settings_HaveNoFullScreenToggle()
        {
            BuiltScene built = OnPhone(360, 800, false);

            Assert.That(built.Flow.settingsView.fullScreen, Is.Null, "full screen on a wide monitor has no room for this layout");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SettingsArea_IsAsTallAsItsRows(bool withLanguages)
        {
            if (withLanguages)
            {
                var file = new TextAsset("{}");
                _created.Add(file);
                _setup.sourceLanguageCode = "ru";
                _setup.sourceLanguageName = "Русский";
                _setup.languages = new[] { new LanguageEntry { code = "en", name = "English", file = file } };
            }
            BuiltScene built = OnPhone(360, 800, false);
            PhoneLayout.ShowPanel(built, built.Flow.settingsPanel);

            Transform rows = built.Flow.settingsView.textSpeed.transform.parent.parent;
            float spacing = rows.GetComponent<VerticalLayoutGroup>().spacing;
            LayoutElement[] elements = rows.Cast<Transform>().Select(row => row.GetComponent<LayoutElement>()).ToArray();
            float height = elements.Sum(element => element.preferredHeight) + (elements.Length - 1) * spacing;

            // With enough rows the settings scroll caps at the portrait max height and the rows
            // scroll; the panel is always as tall as its rows, bounded by what fits the screen.
            float max = NovelLayoutMetrics.Portrait().SettingsMaxHeight;
            Assert.That(rows.parent.parent.GetComponent<LayoutElement>().preferredHeight, Is.EqualTo(Mathf.Min(height, max)).Within(0.5f));
        }

        [Test]
        public void ScreenMode_IsAppliedOnlyToALandscapeNovel()
        {
            Assert.That(NovelFlow.AppliesScreenMode(NovelOrientation.Landscape), Is.True);
            Assert.That(NovelFlow.AppliesScreenMode(NovelOrientation.Portrait), Is.False);
        }

        [Test]
        public void AllowedRotation_FollowsTheOrientation()
        {
            Assert.That(NovelFlow.AllowedRotation(NovelOrientation.Portrait), Is.EqualTo((true, true, false, false)));
            Assert.That(NovelFlow.AllowedRotation(NovelOrientation.Landscape), Is.EqualTo((false, false, true, true)));
        }
    }
}

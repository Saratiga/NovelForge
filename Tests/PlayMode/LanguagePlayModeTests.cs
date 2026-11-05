using System.Collections;
using System.Linq;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.PlayMode.Tests
{
    // The story and the panels when a player changes language, on real frames.
    public class LanguagePlayModeTests
    {
        private const string Story =
            "label start\n" +
            "vera: Hello. @hello\n" +
            "> Two. @two\n" +
            "choice\n" +
            "\"Yes\" @yes -> a\n" +
            "\"No\" @no -> b\n" +
            "label a\n" +
            "> Took yes. @took_yes\n" +
            "end first\n" +
            "label b\n" +
            "> Took no. @took_no\n" +
            "end second\n";

        private const string Russian =
            "{\"hello\": \"Привет.\", \"two\": \"Два.\", \"yes\": \"Да\", \"no\": \"Нет\", \"took_yes\": \"Выбрано да.\", " +
            "\"took_no\": \"Выбрано нет.\", \"name.vera\": \"Вера\"}";

        private FlowFixture _game;
        private CharacterLibrary _library;
        private CharacterDefinition _vera;
        private TextAsset _file;

        [TearDown]
        public void TearDown()
        {
            _game?.Dispose();
            _game = null;
            if (_library != null) Object.Destroy(_library);
            if (_vera != null) Object.Destroy(_vera);
            if (_file != null) Object.Destroy(_file);
        }

        private void Wire(FlowFixture game, string system = "en", ISettingsStorage settings = null)
        {
            _vera = ScriptableObject.CreateInstance<CharacterDefinition>();
            _vera.id = "vera";
            _vera.displayName = "Vera";
            _library = ScriptableObject.CreateInstance<CharacterLibrary>();
            _library.characters = new[] { _vera };
            game.Runner.dialogue.library = _library;
            game.History.library = _library;
            _file = new TextAsset(Russian);
            game.Runner.sourceLanguageCode = "en";
            game.Runner.sourceLanguageName = "English";
            game.Runner.languages = new[] { new LanguageEntry { code = "ru", name = "Русский", file = _file } };
            game.Runner.SystemLanguageCode = () => system;
            if (settings != null)
                game.Runner.SettingsStorage = settings;
            game.Runner.Settings.TextSpeed = 1f;
            HistoryEntryView row = game.History.entryTemplate;
            row.nameText = game.Object().AddComponent<TextMeshProUGUI>();
            row.nameText.transform.SetParent(row.transform);
            row.bodyText = game.Object().AddComponent<TextMeshProUGUI>();
            row.bodyText.transform.SetParent(row.transform);
        }

        private IEnumerator Started(string system = "en", ISettingsStorage settings = null)
        {
            _game = new FlowFixture(Story, game => Wire(game, system, settings));
            yield return null;
        }

        private IEnumerator Playing()
        {
            yield return Started();
            _game.Flow.NewGame();
            yield return null;
            yield return null;
        }

        private string Body => _game.Runner.dialogue.dialogueBox.bodyText.text;
        private string Name => _game.Runner.dialogue.dialogueBox.nameText.text;

        private void Switch(string code) => _game.Runner.Settings.Language = code;

        private string OptionText(int i) => _game.Options[i].GetComponentInChildren<TMP_Text>(true).text;

        private IEnumerator UntilBodyIs(string text)
        {
            float end = Time.realtimeSinceStartup + 5f;
            while (Body != text && Time.realtimeSinceStartup < end)
                yield return null;
        }

        // Through the panels and the settings button, with the text typing as it does for a player.
        private IEnumerator ThroughThePausePanels(int presses)
        {
            _game = new FlowFixture(Story, game =>
            {
                Wire(game);
                game.Runner.Settings.TextSpeed = 0.5f;
                SettingsView view = game.Flow.settingsView;
                view.languageButton = game.Button(game.Settings.transform);
                view.languageRow = view.languageButton.gameObject;
                view.languageName = view.languageButton.GetComponentInChildren<TMP_Text>(true);
            });
            yield return null;
            _game.Flow.NewGame();
            yield return UntilBodyIs("Hello.");

            _game.Flow.OpenMenu();
            _game.Flow.Open(_game.Settings);
            Assert.That(Time.timeScale, Is.EqualTo(0f));
            for (int i = 0; i < presses; i++)
            {
                _game.Flow.settingsView.languageButton.onClick.Invoke();
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator SettingsButton_OverThePausedStory_ShowsTheLineAfterThePanelsClose_AndOneAdvanceMovesOne()
        {
            yield return ThroughThePausePanels(3);
            Assert.That(_game.Flow.settingsView.languageName.text, Is.EqualTo("Русский"));
            Assert.That(_game.Runner.Settings.Language, Is.EqualTo("ru"));

            _game.Settings.closeButton.onClick.Invoke();
            _game.Menu.closeButton.onClick.Invoke();
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            yield return UntilBodyIs("Привет.");
            Assert.That(Body, Is.EqualTo("Привет."));
            Assert.That(Name, Is.EqualTo("Вера"));

            _game.Advance.Pending = true;
            yield return UntilBodyIs("Два.");
            Assert.That(Body, Is.EqualTo("Два."));
            yield return null;
            yield return null;
            Assert.That(Body, Is.EqualTo("Два."), "one advance is one line");
        }

        [UnityTest]
        public IEnumerator SettingsButton_OverAChoice_OptionsChange_AndTheAutosaveStaysLoadable()
        {
            _game = new FlowFixture(Story, game =>
            {
                Wire(game);
                SettingsView view = game.Flow.settingsView;
                view.languageButton = game.Button(game.Settings.transform);
                view.languageRow = view.languageButton.gameObject;
                view.languageName = view.languageButton.GetComponentInChildren<TMP_Text>(true);
            });
            yield return null;
            _game.Flow.NewGame();
            yield return null;
            yield return _game.AdvanceToChoice();
            _game.Flow.OpenMenu();
            _game.Flow.Open(_game.Settings);

            _game.Flow.settingsView.languageButton.onClick.Invoke();
            yield return null;
            _game.Settings.closeButton.onClick.Invoke();
            _game.Menu.closeButton.onClick.Invoke();
            yield return null;
            yield return null;

            Assert.That(OptionText(0), Is.EqualTo("Да"));
            Assert.That(_game.Flow.IsPlaying, Is.True);
            Assert.That(_game.Flow.Saves.Peek(NovelFlow.AutoSlotId).Status, Is.EqualTo(SaveLoadStatus.Success));
            _game.Options[1].onClick.Invoke();
            yield return null;
            yield return null;
            yield return null;
            Assert.That(Body, Is.EqualTo("Выбрано нет."));
        }

        [UnityTest]
        public IEnumerator SwitchOverALine_ShowsItInTheNewLanguage_WithoutAdvancing()
        {
            yield return Playing();
            Assert.That(Body, Is.EqualTo("Hello."));
            Assert.That(Name, Is.EqualTo("Vera"));
            int position = _game.Runner.Playback.CreateSnapshot().PointerIndex;

            Switch("ru");
            yield return null;
            yield return null;

            Assert.That(Body, Is.EqualTo("Привет."));
            Assert.That(Name, Is.EqualTo("Вера"));
            Assert.That(_game.Runner.Playback.CreateSnapshot().PointerIndex, Is.EqualTo(position));
            Assert.That(_game.Runner.IsRunning, Is.True);
        }

        [UnityTest]
        public IEnumerator SwitchOverAChoice_ChangesTheOptions_AndPickingStillBranches()
        {
            yield return Playing();
            yield return _game.AdvanceToChoice();
            Assert.That(OptionText(0), Is.EqualTo("Yes"));

            Switch("ru");
            yield return null;
            yield return null;

            Assert.That(OptionText(0), Is.EqualTo("Да"));
            Assert.That(OptionText(1), Is.EqualTo("Нет"));
            _game.Options[1].onClick.Invoke();
            yield return null;
            yield return null;
            yield return null;
            Assert.That(Body, Is.EqualTo("Выбрано нет."));
        }

        [UnityTest]
        public IEnumerator SwitchBack_ShowsTheSource()
        {
            yield return Playing();
            Switch("ru");
            yield return null;
            yield return null;

            Switch("en");
            yield return null;
            yield return null;

            Assert.That(Body, Is.EqualTo("Hello."));
            Assert.That(Name, Is.EqualTo("Vera"));
        }

        [UnityTest]
        public IEnumerator TwoSwitchesInARow_LeaveOneRun()
        {
            yield return Playing();

            Switch("ru");
            Switch("en");
            Switch("ru");
            yield return null;
            yield return null;
            Assert.That(Body, Is.EqualTo("Привет."));
            Assert.That(_game.Runner.IsRunning, Is.True);

            _game.Advance.Pending = true;
            yield return null;
            yield return null;
            yield return null;

            Assert.That(Body, Is.EqualTo("Два."), "one advance is one line: only one run is listening");
        }

        [UnityTest]
        public IEnumerator SwitchOnTheTitle_StartsNoStory()
        {
            yield return Started();

            Switch("ru");
            yield return null;

            Assert.That(_game.Flow.IsOnTitle, Is.True);
            Assert.That(_game.Runner.IsRunning, Is.False);
            Assert.That(_game.Runner.Languages.CurrentCode, Is.EqualTo("ru"));
        }

        [UnityTest]
        public IEnumerator SwitchAfterTheEnd_StartsNoStory()
        {
            yield return Playing();
            yield return _game.AdvanceToChoice();
            _game.Options[0].onClick.Invoke();
            yield return _game.AdvanceToEnd();
            Assert.That(_game.Runner.IsRunning, Is.False);

            Switch("ru");
            yield return null;

            Assert.That(_game.Runner.IsRunning, Is.False);
            Assert.That(_game.Flow.IsOnTitle, Is.True);
        }

        [UnityTest]
        public IEnumerator SwitchBeforeBegin_OnlyTakesTheTable()
        {
            yield return Started();
            _game.Runner.Prepare(_game.Story);

            Switch("ru");
            yield return null;

            Assert.That(_game.Runner.IsRunning, Is.False);
            Assert.That(_game.Runner.Context.Localization, Is.Not.Null);
            _game.Runner.Begin();
            yield return null;
            yield return null;
            Assert.That(Body, Is.EqualTo("Привет."));
        }

        [UnityTest]
        public IEnumerator NewGameAfterASwitch_PlaysInTheNewLanguage()
        {
            yield return Started();
            Switch("ru");

            _game.Flow.NewGame();
            yield return null;
            yield return null;

            Assert.That(Body, Is.EqualTo("Привет."));
        }

        [UnityTest]
        public IEnumerator FirstLaunch_TakesTheSystemLanguage()
        {
            yield return Started("ru");

            Assert.That(_game.Runner.Languages.CurrentCode, Is.EqualTo("ru"));
            Assert.That(_game.Runner.Settings.Language, Is.Null, "nothing stored until the player picks");
        }

        [UnityTest]
        public IEnumerator StoredPick_SurvivesANewRunner()
        {
            var storage = new PlayModeStorages.MemorySettings();
            yield return Started("en", storage);
            Switch("ru");
            _game.Runner.Settings.Save();
            _game.Dispose();
            yield return null;

            yield return Started("en", storage);

            Assert.That(_game.Runner.Languages.CurrentCode, Is.EqualTo("ru"));
        }

        [UnityTest]
        public IEnumerator StoredLanguageRemoved_FallsBack_AndStaysStored()
        {
            var storage = new PlayModeStorages.MemorySettings { Stored = new SettingsData { Language = "de" } };
            yield return Started("en", storage);

            Assert.That(_game.Runner.Languages.CurrentCode, Is.EqualTo("en"));
            Assert.That(_game.Runner.Settings.Language, Is.EqualTo("de"));
        }

        private LocalizedLabel Label(Transform parent, string key, string source, bool active = true)
        {
            GameObject go = _game.Object();
            go.SetActive(false);
            go.transform.SetParent(parent);
            var text = go.AddComponent<TextMeshProUGUI>();
            var label = go.AddComponent<LocalizedLabel>();
            label.key = key;
            label.sourceText = source;
            go.SetActive(active);
            return label;
        }

        private Transform Root()
        {
            GameObject go = _game.Object();
            go.AddComponent<LanguageRoot>().runner = _game.Runner;
            return go.transform;
        }

        private static string TextOf(LocalizedLabel label) => label.GetComponent<TMP_Text>().text;

        [UnityTest]
        public IEnumerator Label_ChangesWithTheLanguage()
        {
            yield return Started();
            LocalizedLabel label = Label(Root(), "hello", "Hello.");
            Assert.That(TextOf(label), Is.EqualTo("Hello."));

            Switch("ru");

            Assert.That(TextOf(label), Is.EqualTo("Привет."));
        }

        [UnityTest]
        public IEnumerator Label_InAHiddenPanel_IsRightWhenShown()
        {
            yield return Started();
            LocalizedLabel label = Label(Root(), "hello", "Hello.", active: false);

            Switch("ru");
            label.gameObject.SetActive(true);

            Assert.That(TextOf(label), Is.EqualTo("Привет."));
        }

        [UnityTest]
        public IEnumerator Label_Clone_FollowsTheLanguage()
        {
            yield return Started();
            LocalizedLabel template = Label(Root(), "hello", "Hello.");
            LocalizedLabel clone = _game.Track(Object.Instantiate(template, template.transform.parent));
            _game.Track(clone.gameObject);

            Switch("ru");

            Assert.That(TextOf(clone), Is.EqualTo("Привет."));
        }

        [UnityTest]
        public IEnumerator Label_WithNoRoot_ShowsItsSource()
        {
            yield return Started();
            LocalizedLabel label = Label(_game.Object().transform, "hello", "Hello.");

            Switch("ru");

            Assert.That(TextOf(label), Is.EqualTo("Hello."));
        }

        [UnityTest]
        public IEnumerator Label_Destroyed_StopsListening()
        {
            yield return Started();
            LocalizedLabel label = Label(Root(), "hello", "Hello.");

            Object.DestroyImmediate(label.gameObject);

            Assert.DoesNotThrow(() => Switch("ru"));
        }

        [UnityTest]
        public IEnumerator Label_DestroyedByAnEarlierHandler_LeavesTheOthersWorking()
        {
            yield return Started();
            Transform root = Root();
            LocalizedLabel doomed = null;
            _game.Runner.Languages.Changed += () =>
            {
                if (doomed != null)
                    Object.DestroyImmediate(doomed.gameObject);
            };
            doomed = Label(root, "hello", "Hello.");
            LocalizedLabel other = Label(root, "hello", "Hello.");

            Switch("ru");

            Assert.That(TextOf(other), Is.EqualTo("Привет."));
        }

        [UnityTest]
        public IEnumerator Label_Disabled_ThenShown_TakesTheLanguageAgain()
        {
            yield return Started();
            LocalizedLabel label = Label(Root(), "hello", "Hello.");
            label.gameObject.SetActive(false);
            Switch("ru");
            label.gameObject.SetActive(true);
            Assert.That(TextOf(label), Is.EqualTo("Привет."));

            Switch("en");

            Assert.That(TextOf(label), Is.EqualTo("Hello."));
        }

        // Opens history, reads its rows and closes it again.
        private string[] Rows()
        {
            _game.History.Open();
            string[] rows = _game.History.content.GetComponentsInChildren<HistoryEntryView>(false)
                .Select(row => row.bodyText.text).ToArray();
            _game.History.Close();
            return rows;
        }

        private string FirstRowName()
        {
            _game.History.Open();
            string name = _game.History.content.GetComponentsInChildren<HistoryEntryView>(false)[0].nameText.text;
            _game.History.Close();
            return name;
        }

        private IEnumerator PastTheChoice()
        {
            yield return Playing();
            yield return _game.AdvanceToChoice();
            _game.Options[0].onClick.Invoke();
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator History_ShowsTheCurrentLanguage_AndComesBack()
        {
            yield return PastTheChoice();
            Assert.That(Rows(), Is.EqualTo(new[] { "Hello.", "Two.", "→ Yes" }));
            Assert.That(FirstRowName(), Is.EqualTo("Vera"));

            Switch("ru");
            yield return null;
            yield return null;
            Assert.That(Rows(), Is.EqualTo(new[] { "Привет.", "Два.", "→ Да" }));
            Assert.That(FirstRowName(), Is.EqualTo("Вера"));

            Switch("en");
            yield return null;
            yield return null;
            Assert.That(Rows(), Is.EqualTo(new[] { "Hello.", "Two.", "→ Yes" }));
        }

        [UnityTest]
        public IEnumerator OldEntryWithoutAnId_KeepsItsText()
        {
            yield return Playing();
            _game.Runner.Reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, Text = "From an old save" });

            Switch("ru");
            yield return null;
            yield return null;

            Assert.That(Rows(), Is.EqualTo(new[] { "From an old save" }));
        }

        [UnityTest]
        public IEnumerator LineTheScriptNoLongerHas_KeepsItsText()
        {
            yield return Playing();
            _game.Runner.Reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, LineId = "gone", Text = "Once shown" });

            Assert.That(Rows(), Is.EqualTo(new[] { "Once shown" }));
        }

        [UnityTest]
        public IEnumerator LoadingASaveFromAnotherLanguage_ShowsTheCurrentOne()
        {
            yield return Playing();
            yield return _game.AdvanceToChoice();
            Assert.That(_game.Flow.Saves.Save("slot-0"), Is.True);
            _game.Flow.ReturnToTitle();
            Switch("ru");

            _game.Flow.Continue();
            yield return null;
            yield return null;

            Assert.That(OptionText(0), Is.EqualTo("Да"));
            Assert.That(Rows(), Is.EqualTo(new[] { "Привет.", "Два." }));
        }

        [UnityTest]
        public IEnumerator Reload_KeepsTheLanguage()
        {
            yield return Playing();
            Switch("ru");
            yield return null;
            yield return null;

            _game.Runner.Reload(Story);
            yield return null;
            yield return null;

            Assert.That(Body, Is.EqualTo("Привет."));
        }

        [UnityTest]
        public IEnumerator SwitchInAutoMode_KeepsTheModeAndShowsTheLine()
        {
            yield return Playing();
            _game.Runner.Reading.Mode = ReadingMode.Auto;

            Switch("ru");
            yield return null;
            yield return null;

            Assert.That(Body, Is.EqualTo("Привет."));
            Assert.That(_game.Runner.Reading.Mode, Is.EqualTo(ReadingMode.Auto));
        }

        [UnityTest]
        public IEnumerator SettingsStorageSwappedLater_SelectsItsLanguage()
        {
            yield return Started();
            Assert.That(_game.Runner.Languages.CurrentCode, Is.EqualTo("en"));

            _game.Runner.SettingsStorage = new PlayModeStorages.MemorySettings { Stored = new SettingsData { Language = "ru" } };

            Assert.That(_game.Runner.Languages.CurrentCode, Is.EqualTo("ru"));
        }

        [UnityTest]
        public IEnumerator NoLanguages_FixedTableStillWorks()
        {
            _game = new FlowFixture(Story, game =>
            {
                Wire(game);
                game.Runner.languages = new LanguageEntry[0];
                game.Runner.localizationJson = _file;
            });
            yield return null;

            _game.Flow.NewGame();
            yield return null;
            yield return null;

            Assert.That(Body, Is.EqualTo("Привет."));
        }

        [UnityTest]
        public IEnumerator NoLanguagesAndNoFile_ShowsTheScript()
        {
            _game = new FlowFixture(Story, game =>
            {
                Wire(game);
                game.Runner.languages = new LanguageEntry[0];
            });
            yield return null;

            _game.Flow.NewGame();
            yield return null;
            yield return null;

            Assert.That(Body, Is.EqualTo("Hello."));
            Assert.That(_game.Runner.Context.Localization, Is.Null);
        }
    }

    // Music through a switch: the same track goes on, as in a live reload.
    public class LanguageMusicPlayModeTests
    {
        private GameObject _go;
        private NovelRunner _runner;
        private AudioPresenter _audio;
        private TextAsset _file;

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(_go);
            Object.Destroy(_file);
        }

        [UnityTest]
        public IEnumerator SwitchKeepsMusicPlaying()
        {
            _go = new GameObject("Runner");
            _runner = _go.AddComponent<NovelRunner>();
            PlayModeStorages.UseMemory(_runner);
            _audio = _go.AddComponent<AudioPresenter>();
            _audio.musicSourceA = _go.AddComponent<AudioSource>();
            _audio.musicSourceB = _go.AddComponent<AudioSource>();
            _audio.musicCrossfadeSeconds = 0f;
            var library = ScriptableObject.CreateInstance<AudioLibrary>();
            library.musicTracks = new[] { new AudioLibrary.Entry { id = "rain", clip = AudioClip.Create("rain", 44100, 1, 44100, false) } };
            library.sfxClips = new AudioLibrary.Entry[0];
            _audio.library = library;
            _runner.audio = _audio;
            _file = new TextAsset("{\"a\": \"А\"}");
            _runner.sourceLanguageCode = "en";
            _runner.sourceLanguageName = "English";
            _runner.languages = new[] { new LanguageEntry { code = "ru", name = "Русский", file = _file } };
            _runner.SystemLanguageCode = () => "en";

            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = "music rain\nwait 100\n";
            _runner.Prepare(asset);
            _runner.Begin();
            for (int i = 0; i < 10 && !_audio.IsSteadyOn("rain"); i++)
                yield return null;
            Assert.That(_audio.IsSteadyOn("rain"), Is.True);
            AudioSource playing = _audio.musicSourceA.clip != null ? _audio.musicSourceA : _audio.musicSourceB;
            int samples = playing.timeSamples;

            yield return null;
            _runner.Settings.Language = "ru";
            yield return null;
            yield return null;

            Assert.That(_audio.IsSteadyOn("rain"), Is.True);
            Assert.That(playing.isPlaying, Is.True);
            Assert.That(playing.timeSamples, Is.GreaterThanOrEqualTo(samples), "the track went on and did not start again");
        }
    }
}

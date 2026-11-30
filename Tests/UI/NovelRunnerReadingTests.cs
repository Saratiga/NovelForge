using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class NovelRunnerReadingTests
    {
        private GameObject _go;
        private ActorPresenter _actors;
        private Transform _actorsRoot;
        private MemoryReadLogStorage _storage;

        [TearDown]
        public void TearDown()
        {
            if (_go != null)
                Object.DestroyImmediate(_go);
        }

        private NovelRunner CreateRunner()
        {
            _go = new GameObject("NovelRunner");
            var runner = _go.AddComponent<NovelRunner>();
            runner.dialogue = _go.AddComponent<DialoguePresenter>();
            runner.choices = _go.AddComponent<ChoiceView>();
            runner.audio = _go.AddComponent<AudioPresenter>();
            runner.backgrounds = _go.AddComponent<BackgroundPresenter>();
            var characters = CreateCharacters();
            runner.dialogue.library = characters;
            _actorsRoot = new GameObject("Actors").transform;
            _actorsRoot.SetParent(runner.transform);
            _actors = runner.gameObject.AddComponent<ActorPresenter>();
            _actors.library = characters;
            _actors.actorsRoot = _actorsRoot;
            runner.actors = _actors;
            _storage = new MemoryReadLogStorage();
            runner.ReadLogStorage = _storage;
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = "label start\n> Hi @hi\nend done\n";
            runner.script = asset;
            return runner;
        }

        private static CharacterLibrary CreateCharacters()
        {
            var texture = new Texture2D(4, 4);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero);
            var alice = ScriptableObject.CreateInstance<CharacterDefinition>();
            alice.id = "alice";
            alice.poses = new[] { new CharacterDefinition.Pose { emotion = "happy", sprite = sprite } };
            var library = ScriptableObject.CreateInstance<CharacterLibrary>();
            library.characters = new[] { alice };
            return library;
        }

        [Test]
        public void Prepare_CreatesReadingStateNamedAfterScript()
        {
            NovelRunner runner = CreateRunner();

            runner.Prepare();
            runner.Reading.MarkLineRead("hi");

            Assert.That(runner.Context.Reading, Is.SameAs(runner.Reading));
            Assert.That(runner.Reading.ReadLog.IsRead("story:hi"), Is.True);
        }

        [Test]
        public void Prepare_StartsInNormalMode()
        {
            NovelRunner runner = CreateRunner();
            runner.Prepare();
            ReadingState first = runner.Reading;
            first.Mode = ReadingMode.Skip;
            first.AddHistory(new HistoryEntry { Text = "old" });
            first.MarkLineRead("hi");

            runner.Prepare();

            Assert.That(runner.Reading, Is.Not.SameAs(first));
            Assert.That(runner.Reading.Mode, Is.EqualTo(ReadingMode.Normal));
            Assert.That(runner.Reading.History, Is.Empty);
            Assert.That(runner.Reading.ReadLog, Is.SameAs(first.ReadLog));
            Assert.That(runner.Reading.IsLineRead("hi"), Is.True);
        }

        [Test]
        public void Prepare_SharesSkippingTimeSource()
        {
            NovelRunner runner = CreateRunner();

            runner.Prepare();

            var shared = runner.backgrounds.TimeSource as ReadingDeltaTimeSource;
            Assert.That(shared, Is.Not.Null);
            Assert.That(shared.State, Is.SameAs(runner.Reading));
            Assert.That(runner.audio.TimeSource, Is.SameAs(shared));

            var state = runner.Context.Scene.UpsertActor("alice", "happy", null);
            _actors.ShowActor(state).MoveNext();
            Assert.That(_actorsRoot.Find("alice").GetComponent<ActorView>().TimeSource, Is.SameAs(shared));
        }

        [Test]
        public void Prepare_GivesDialogueBoxTheReadingState()
        {
            NovelRunner runner = CreateRunner();
            var box = _go.AddComponent<DialogueBoxView>();
            runner.dialogue.dialogueBox = box;

            runner.Prepare();

            Assert.That(box.Reading, Is.SameAs(runner.Reading));
        }

        [Test]
        public void Prepare_BindsReadingViews()
        {
            NovelRunner runner = CreateRunner();
            var controls = _go.AddComponent<ReadingControlsView>();
            controls.skipToggle = new GameObject("Skip").AddComponent<UnityEngine.UI.Toggle>();
            controls.skipToggle.transform.SetParent(_go.transform);
            var history = _go.AddComponent<HistoryView>();
            history.panel = new GameObject("Panel", typeof(RectTransform));
            history.panel.transform.SetParent(_go.transform);
            history.content = (RectTransform)history.panel.transform;
            var template = new GameObject("Entry", typeof(RectTransform)).AddComponent<HistoryEntryView>();
            template.transform.SetParent(history.content, false);
            history.entryTemplate = template;
            var keyboard = _go.AddComponent<ReadingKeyboardInput>();
            keyboard.history = history;
            runner.readingControls = controls;
            runner.history = history;
            runner.readingKeyboard = keyboard;
            bool ctrl = false;
            keyboard.CtrlHeld = () => ctrl;

            runner.Prepare();
            runner.Reading.Mode = ReadingMode.Skip;
            Assert.That(controls.skipToggle.isOn, Is.True);

            runner.Reading.Mode = ReadingMode.Normal;
            runner.Reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, Text = "now" });
            history.Open();
            Assert.That(history.content.GetComponentsInChildren<HistoryEntryView>().Length, Is.EqualTo(1));

            ctrl = true;
            keyboard.Tick();
            Assert.That(runner.Reading.Mode, Is.EqualTo(ReadingMode.Normal), "history is open, ctrl ignored");
            history.Close();
            ctrl = false;
            keyboard.Tick();
            ctrl = true;
            keyboard.Tick();
            Assert.That(runner.Reading.Mode, Is.EqualTo(ReadingMode.Skip));
        }

        [Test]
        public void NovelRunner_ExposesEnding()
        {
            NovelRunner runner = CreateRunner();
            runner.script.Source = "label start\nend good\n";
            runner.Prepare();

            CoroutineTestUtil.RunToCompletion(runner.RunAndNotify());

            Assert.That(runner.Ending, Is.EqualTo("good"));
        }

        [Test]
        public void Prepare_ClosesHistory()
        {
            NovelRunner runner = CreateRunner();
            var history = _go.AddComponent<HistoryView>();
            history.panel = new GameObject("Panel", typeof(RectTransform));
            history.panel.transform.SetParent(_go.transform);
            history.content = (RectTransform)history.panel.transform;
            var template = new GameObject("Entry", typeof(RectTransform)).AddComponent<HistoryEntryView>();
            template.transform.SetParent(history.content, false);
            history.entryTemplate = template;
            runner.history = history;
            runner.Prepare();
            history.Open();

            runner.Prepare();

            Assert.That(history.IsOpen, Is.False);
        }

        [Test]
        public void ScriptEnd_StopsSkip()
        {
            NovelRunner runner = CreateRunner();
            runner.script.Source = "label start\nset seen = 1\n";
            runner.Prepare();
            runner.Reading.Mode = ReadingMode.Skip;

            // Nested routines run depth-first, as Unity's coroutine engine runs them.
            CoroutineTestUtil.RunToCompletion(runner.RunAndNotify());

            Assert.That(runner.Reading.Mode, Is.EqualTo(ReadingMode.Normal));
        }

        [Test]
        public void PauseAndDestroy_FlushReadLog()
        {
            NovelRunner runner = CreateRunner();
            runner.Prepare();

            runner.Reading.MarkLineRead("a");
            runner.OnApplicationPause(true);
            Assert.That(_storage.Saves.Count, Is.EqualTo(1));

            // Edit Mode never sends OnDestroy to a script that was not awake, so the message is called directly.
            runner.Reading.MarkLineRead("b");
            runner.OnDestroy();
            Assert.That(_storage.Saves.Count, Is.EqualTo(2));
        }
    }
}

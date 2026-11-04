using System;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI.Tests
{
    public class QuickSaveControlsTests
    {
        private const string Source = "label start\n> A\n> B\n> C\n> D\n";
        private GameObject _go;
        private NovelRunner _runner;
        private NovelScriptAsset _story;
        private MemorySaveStorage _storage;
        private NovelSaves _saves;
        private QuickSaveControls _controls;
        private float _now;
        private bool _f5, _f9;

        [SetUp]
        public void SetUp()
        {
            _now = 0f;
            _f5 = _f9 = false;
            _go = new GameObject("NovelRunner");
            _runner = _go.AddComponent<NovelRunner>();
            _runner.dialogue = _go.AddComponent<DialoguePresenter>();
            _runner.ReadLogStorage = new MemoryReadLogStorage();
            _runner.SettingsStorage = new MemorySettingsStorage();
            _runner.ProgressStorage = new MemoryProgressStorage();
            _story = ScriptableObject.CreateInstance<NovelScriptAsset>();
            _story.name = "story";
            _story.Source = Source;
            _storage = new MemorySaveStorage();
            _saves = new NovelSaves(_runner, _story, _storage, "story");

            var controlsGo = new GameObject("QuickSave");
            controlsGo.transform.SetParent(_go.transform);
            _controls = controlsGo.AddComponent<QuickSaveControls>();
            _controls.quickSaveButton = new GameObject("Save").AddComponent<Button>();
            _controls.quickSaveButton.transform.SetParent(controlsGo.transform);
            _controls.quickLoadButton = new GameObject("Load").AddComponent<Button>();
            _controls.quickLoadButton.transform.SetParent(controlsGo.transform);
            var text = new GameObject("Saved");
            text.transform.SetParent(controlsGo.transform);
            _controls.savedText = text.AddComponent<TextMeshProUGUI>();
            _controls.UnscaledTime = () => _now;
            _controls.SaveKeyDown = () => _f5;
            _controls.LoadKeyDown = () => _f9;
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_go);
            UnityEngine.Object.DestroyImmediate(_story);
        }

        private void RunAt(int index)
        {
            _runner.Prepare(_story);
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = index, CallStack = Array.Empty<int>() });
            _runner.Begin();
        }

        [Test]
        public void SavedText_HiddenAfterBind()
        {
            _controls.Bind(_saves, _runner);

            Assert.That(_controls.savedText.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void QuickSave_ShowsSavedText_ThenHides()
        {
            _controls.Bind(_saves, _runner);
            RunAt(1);

            // The clock is the injected unscaled time, so a paused game (timeScale 0) still hides the text.
            _controls.QuickSave();
            Assert.That(_storage.SlotExists("quick"), Is.True);
            Assert.That(_controls.savedText.gameObject.activeSelf, Is.True);

            _now = 0.5f;
            _controls.Tick();
            Assert.That(_controls.savedText.gameObject.activeSelf, Is.True);

            _now = 1.01f;
            _controls.Tick();
            Assert.That(_controls.savedText.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void QuickSave_Failure_NoSavedText()
        {
            _controls.Bind(_saves, _runner);
            RunAt(1);
            _storage.FailSaves = true;

            _controls.QuickSave();

            Assert.That(_controls.savedText.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void QuickLoadButton_DisabledWithoutSlot()
        {
            _controls.Bind(_saves, _runner);
            Assert.That(_controls.quickLoadButton.interactable, Is.False);

            RunAt(1);
            _controls.QuickSave();

            Assert.That(_controls.quickLoadButton.interactable, Is.True);
        }

        [Test]
        public void QuickLoadButton_FollowsSavesMadeElsewhere()
        {
            _controls.Bind(_saves, _runner);
            RunAt(1);

            _saves.Save("quick");

            Assert.That(_controls.quickLoadButton.interactable, Is.True);
        }

        [Test]
        public void QuickLoad_RestartsAtSavedPlace()
        {
            _controls.Bind(_saves, _runner);
            RunAt(1);
            _controls.QuickSave();
            RunAt(3);
            PlaybackController moved = _runner.Playback;
            int loaded = 0;
            _controls.Loaded += () => loaded++;

            _controls.QuickLoad();

            Assert.That(_runner.Playback, Is.Not.SameAs(moved));
            Assert.That(_runner.Playback.CurrentIndex, Is.EqualTo(1));
            Assert.That(_runner.IsRunning, Is.True);
            Assert.That(loaded, Is.EqualTo(1));
        }

        [Test]
        public void QuickLoad_WithoutSlot_DoesNothing()
        {
            _controls.Bind(_saves, _runner);
            RunAt(3);
            PlaybackController running = _runner.Playback;

            _controls.QuickLoad();

            Assert.That(_runner.Playback, Is.SameAs(running));
        }

        [Test]
        public void QuickLoad_ScriptChanged_KeepsRunAndReportsFailure()
        {
            _controls.Bind(_saves, _runner);
            RunAt(2);
            _controls.QuickSave();
            _story.Source = Source.Replace("> A", "> Alpha");
            RunAt(3);
            PlaybackController running = _runner.Playback;
            SaveLoadStatus failed = SaveLoadStatus.Success;
            _controls.LoadFailed += result => failed = result.Status;

            _controls.QuickLoad();

            Assert.That(_runner.Playback, Is.SameAs(running));
            Assert.That(failed, Is.EqualTo(SaveLoadStatus.ScriptChanged));
        }

        [Test]
        public void Keys_F5_F9()
        {
            _controls.Bind(_saves, _runner);
            RunAt(1);

            _f5 = true;
            _controls.Tick();
            _f5 = false;
            Assert.That(_storage.SlotExists("quick"), Is.True);

            RunAt(3);
            _f9 = true;
            _controls.Tick();
            Assert.That(_runner.Playback.CurrentIndex, Is.EqualTo(1));
        }

        [Test]
        public void KeyboardOff_IgnoresKeys()
        {
            _controls.keyboard = false;
            _controls.Bind(_saves, _runner);
            RunAt(1);

            _f5 = true;
            _controls.Tick();

            Assert.That(_storage.SlotExists("quick"), Is.False);
        }

        [Test]
        public void Buttons_TriggerSaveAndLoad()
        {
            _controls.Bind(_saves, _runner);
            RunAt(2);

            _controls.quickSaveButton.onClick.Invoke();
            RunAt(4);
            _controls.quickLoadButton.onClick.Invoke();

            Assert.That(_runner.Playback.CurrentIndex, Is.EqualTo(2));
        }

        [Test]
        public void Unbound_NoCrash()
        {
            Assert.DoesNotThrow(() => _controls.QuickSave());
            Assert.DoesNotThrow(() => _controls.QuickLoad());
            Assert.DoesNotThrow(() => _controls.Tick());
        }

        [Test]
        public void SaveKey_BeforeAnyRun_DoesNothingAndLogsNothing()
        {
            _controls.Bind(_saves, _runner);
            _f5 = true;

            _controls.Tick();

            Assert.That(_storage.SaveCount, Is.EqualTo(0));
            Assert.That(_controls.savedText.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void Disabling_HidesTheSavedText()
        {
            _controls.Bind(_saves, _runner);
            RunAt(1);
            _controls.QuickSave();
            Assert.That(_controls.savedText.gameObject.activeSelf, Is.True);

            _controls.OnDisable();

            Assert.That(_controls.savedText.gameObject.activeSelf, Is.False);
        }
    }
}

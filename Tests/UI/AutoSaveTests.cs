using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.UI.Tests
{
    public class AutoSaveTests
    {
        private const string Source = "label start\n> A\nchoice\n\"Yes\" -> next\n\"No\" -> next\nlabel next\nend done\n";
        private GameObject _go;
        private NovelRunner _runner;
        private NovelScriptAsset _story;
        private MemorySaveStorage _storage;
        private NovelSaves _saves;
        private AutoSave _autoSave;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("NovelRunner");
            _runner = _go.AddComponent<NovelRunner>();
            _runner.ReadLogStorage = new MemoryReadLogStorage();
            _runner.SettingsStorage = new MemorySettingsStorage();
            _runner.ProgressStorage = new MemoryProgressStorage();
            _story = ScriptableObject.CreateInstance<NovelScriptAsset>();
            _story.name = "story";
            _story.Source = Source;
            _storage = new MemorySaveStorage();
            _saves = new NovelSaves(_runner, _story, _storage, "story");
            _autoSave = _go.AddComponent<AutoSave>();
            _autoSave.runner = _runner;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
            Object.DestroyImmediate(_story);
        }

        private void PrepareWithFakes()
        {
            _runner.Prepare(_story);
            _runner.Context.Dialogue = new RecordingDialoguePresenter();
            _runner.Context.Choices = new RecordingChoicePresenter();
        }

        [Test]
        public void AutoSave_OnBeforeChoice()
        {
            _autoSave.Bind(_saves);
            PrepareWithFakes();

            CoroutineTestUtil.RunToCompletion(_runner.RunAndNotify());

            SaveLoadResult auto = _storage.Load("auto");
            Assert.That(auto.Status, Is.EqualTo(SaveLoadStatus.Success));
            Assert.That(auto.Data.Position.Label, Is.EqualTo("start"));
            Assert.That(auto.Data.Position.Offset, Is.EqualTo(1));
        }

        [Test]
        public void AutoSave_SlotIdConfigurable()
        {
            _autoSave.slotId = "auto-b";
            _autoSave.Bind(_saves);
            PrepareWithFakes();

            CoroutineTestUtil.RunToCompletion(_runner.RunAndNotify());

            Assert.That(_storage.SlotExists("auto-b"), Is.True);
            Assert.That(_storage.SlotExists("auto"), Is.False);
        }

        [Test]
        public void AutoSave_OnPause_OnlyWhileRunning()
        {
            _autoSave.Bind(_saves);
            PrepareWithFakes();

            _autoSave.OnApplicationPause(true);
            Assert.That(_storage.SlotExists("auto"), Is.False);

            _runner.Begin();
            _autoSave.OnApplicationPause(false);
            Assert.That(_storage.SlotExists("auto"), Is.False);
            _autoSave.OnApplicationPause(true);
            Assert.That(_storage.SlotExists("auto"), Is.True);
        }

        [Test]
        public void AutoSave_OnQuit_WhileRunning()
        {
            _autoSave.Bind(_saves);
            PrepareWithFakes();
            _runner.Begin();

            _autoSave.OnApplicationQuit();

            Assert.That(_storage.SlotExists("auto"), Is.True);
        }

        [Test]
        public void AutoSave_Unbound_NoCrash()
        {
            PrepareWithFakes();
            _runner.Begin();

            Assert.DoesNotThrow(() => _autoSave.OnApplicationPause(true));
            Assert.DoesNotThrow(() => _autoSave.OnApplicationQuit());
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void AutoSave_BindTwice_SavesOncePerChoice()
        {
            _autoSave.Bind(_saves);
            _autoSave.Bind(_saves);
            PrepareWithFakes();

            CoroutineTestUtil.RunToCompletion(_runner.RunAndNotify());

            Assert.That(_storage.SaveCount, Is.EqualTo(1));
        }
    }
}

using System;
using System.Text.RegularExpressions;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.UI.Tests
{
    public class NovelSavesTests
    {
        private const string Source = "label start\n> A\n> B\n> C\n> D\n";
        private GameObject _go;
        private NovelRunner _runner;
        private NovelScriptAsset _story;
        private MemorySaveStorage _storage;

        [SetUp]
        public void SetUp()
        {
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
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_go);
            UnityEngine.Object.DestroyImmediate(_story);
        }

        private NovelSaves Saves(string scriptId = "story") => new(_runner, _story, _storage, scriptId);

        // A prepared run moved to command index 2 ("> C").
        private void PrepareAt(int index)
        {
            _runner.Prepare(_story);
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = index, CallStack = Array.Empty<int>() });
        }

        [Test]
        public void Save_WithoutRun_ReturnsFalse()
        {
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*no story run to save"));

            Assert.That(Saves().Save("slot"), Is.False);
            Assert.That(_storage.SlotExists("slot"), Is.False);
        }

        [Test]
        public void Save_ThenLoad_RestoresAfterPrepare()
        {
            NovelSaves saves = Saves();
            PrepareAt(2);
            Assert.That(saves.Save("slot"), Is.True);
            PlaybackController before = _runner.Playback;

            SaveLoadResult result = saves.Load("slot");

            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Success));
            Assert.That(_runner.Playback, Is.Not.SameAs(before));
            Assert.That(_runner.Playback.CurrentIndex, Is.EqualTo(2));
            Assert.That(_runner.IsRunning, Is.False);
        }

        [Test]
        public void Save_StorageFails_ReturnsFalse()
        {
            PrepareAt(1);
            _storage.FailSaves = true;

            Assert.That(Saves().Save("slot"), Is.False);
        }

        [Test]
        public void Saved_RaisedOnSuccessOnly()
        {
            NovelSaves saves = Saves();
            int saved = 0;
            saves.Saved += () => saved++;
            PrepareAt(1);

            saves.Save("slot");
            _storage.FailSaves = true;
            saves.Save("slot");

            Assert.That(saved, Is.EqualTo(1));
        }

        [Test]
        public void FailedLoad_LeavesRunAlone()
        {
            NovelSaves saves = Saves();
            PrepareAt(3);
            saves.Save("changed");
            Saves("another-story").Save("other");
            _story.Source = Source.Replace("> A", "> Alpha");
            PrepareAt(3);
            _runner.Begin();
            PlaybackController running = _runner.Playback;
            int index = running.CurrentIndex;

            Assert.That(saves.Load("missing").Status, Is.EqualTo(SaveLoadStatus.NotFound));
            Assert.That(saves.Load("other").Status, Is.EqualTo(SaveLoadStatus.ScriptMismatch));
            Assert.That(saves.Load("changed").Status, Is.EqualTo(SaveLoadStatus.ScriptChanged));

            Assert.That(_runner.Playback, Is.SameAs(running));
            Assert.That(_runner.Playback.CurrentIndex, Is.EqualTo(index));
            Assert.That(_runner.IsRunning, Is.True);
        }

        [Test]
        public void ScriptChanged_IgnoreScriptChanges_Loads()
        {
            NovelSaves saves = Saves();
            PrepareAt(3);
            saves.Save("changed");
            _story.Source = Source.Replace("> A", "> Alpha");

            SaveLoadResult result = saves.Load("changed", ignoreScriptChanges: true);

            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Success));
            Assert.That(_runner.Playback.CurrentIndex, Is.EqualTo(3));
        }

        [Test]
        public void Peek_ChangesNothing()
        {
            NovelSaves saves = Saves();
            PrepareAt(3);
            saves.Save("slot");
            PrepareAt(1);
            PlaybackController current = _runner.Playback;

            SaveLoadResult result = saves.Peek("slot");

            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Success));
            Assert.That(result.Data.SavedAtUtc, Is.Not.Null);
            Assert.That(_runner.Playback, Is.SameAs(current));
            Assert.That(_runner.Playback.CurrentIndex, Is.EqualTo(1));
        }

        [Test]
        public void Peek_BeforeAnyPrepare_Works()
        {
            NovelSaves saves = Saves();
            PrepareAt(2);
            saves.Save("slot");
            var fresh = new NovelSaves(_runner, _story, _storage, "story");

            Assert.That(fresh.Peek("slot").Status, Is.EqualTo(SaveLoadStatus.Success));
            Assert.That(fresh.Peek("none").Status, Is.EqualTo(SaveLoadStatus.NotFound));
        }

        [Test]
        public void LatestSlot_PicksNewest()
        {
            var t = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);
            _storage.Put("a", new SaveData { ScriptId = "story", SavedAtUtc = t });
            _storage.Put("b", new SaveData { ScriptId = "story", SavedAtUtc = t.AddHours(2) });
            _storage.Put("c", new SaveData { ScriptId = "story" });

            Assert.That(Saves().LatestSlot(new[] { "a", "b", "c", "missing" }), Is.EqualTo("b"));
        }

        [Test]
        public void LatestSlot_UndatedLast()
        {
            _storage.Put("old", new SaveData { ScriptId = "story" });

            Assert.That(Saves().LatestSlot(new[] { "missing", "old" }), Is.EqualTo("old"));
            Assert.That(Saves().LatestSlot(new[] { "missing" }), Is.Null);
        }

        [Test]
        public void LatestSlot_SkipsCorruptAndOtherStorySlots()
        {
            var t = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);
            _storage.Slots["corrupt"] = "{not json";
            _storage.Put("other", new SaveData { ScriptId = "another-story", SavedAtUtc = t.AddDays(1) });
            _storage.Put("old", new SaveData { ScriptId = "story" });
            _storage.Put("dated", new SaveData { ScriptId = "story", SavedAtUtc = t });

            Assert.That(Saves().LatestSlot(new[] { "corrupt", "other", "old" }), Is.EqualTo("old"));
            Assert.That(Saves().LatestSlot(new[] { "corrupt", "other", "old", "dated" }), Is.EqualTo("dated"));
            Assert.That(Saves().LatestSlot(new[] { "corrupt", "other" }), Is.Null);
        }

        [Test]
        public void CompilesOncePerSource()
        {
            NovelSaves saves = Saves();

            saves.Peek("a");
            saves.Peek("b");
            Assert.That(saves.CompileCount, Is.EqualTo(1));

            _story.Source = Source + "> E\n";
            saves.Peek("a");
            Assert.That(saves.CompileCount, Is.EqualTo(2));
        }

        [Test]
        public void SlotExists_AsksTheStorage()
        {
            _storage.Put("a", new SaveData { ScriptId = "story" });

            Assert.That(Saves().SlotExists("a"), Is.True);
            Assert.That(Saves().SlotExists("b"), Is.False);
        }
    }
}

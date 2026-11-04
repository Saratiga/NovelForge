using System;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class NovelSavesLatestSlotTests
    {
        private static readonly DateTime Day = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);
        private GameObject _go;
        private NovelScriptAsset _story;
        private MemorySaveStorage _storage;
        private NovelSaves _saves;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("NovelRunner");
            var runner = _go.AddComponent<NovelRunner>();
            runner.ReadLogStorage = new MemoryReadLogStorage();
            runner.SettingsStorage = new MemorySettingsStorage();
            runner.ProgressStorage = new MemoryProgressStorage();
            _story = ScriptableObject.CreateInstance<NovelScriptAsset>();
            _story.name = "story";
            _story.Source = "label start\n> A\n> B\n";
            _storage = new MemorySaveStorage();
            _saves = new NovelSaves(runner, _story, _storage, "story");
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_go);
            UnityEngine.Object.DestroyImmediate(_story);
        }

        private void Put(string slot, string label, DateTime date) => _storage.Put(slot, new SaveData
        {
            ScriptId = "story",
            SavedAtUtc = date,
            Position = new ScriptPosition { Label = label, Offset = 0 },
        });

        [Test]
        public void ANewestSlotWhoseLabelWasRemoved_GivesWayToTheNextOne()
        {
            Put("older", "start", Day);
            Put("newest", "removed", Day.AddHours(1));

            Assert.That(_saves.LatestSlot(new[] { "older", "newest" }), Is.EqualTo("older"));
        }

        [Test]
        public void OnlyAnUnloadableSlot_MeansThereIsNoLatestSlot()
        {
            Put("newest", "removed", Day);

            Assert.That(_saves.LatestSlot(new[] { "newest" }), Is.Null);
        }

        // A script edit is the player's to wave through in the slot list, so such a save still counts.
        [Test]
        public void ANewestSlotMadeBeforeAScriptEdit_StaysTheLatest()
        {
            Put("older", "start", Day);
            _storage.Put("newest", new SaveData
            {
                ScriptId = "story",
                SavedAtUtc = Day.AddHours(1),
                Position = new ScriptPosition { Label = "start", Offset = 1 },
                PositionHash = "made before the edit",
            });

            Assert.That(_saves.Peek("newest").Status, Is.EqualTo(SaveLoadStatus.ScriptChanged));
            Assert.That(_saves.LatestSlot(new[] { "older", "newest" }), Is.EqualTo("newest"));
        }
    }
}

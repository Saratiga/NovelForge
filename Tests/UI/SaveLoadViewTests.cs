using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace NovelForge.UI.Tests
{
    public class SaveLoadViewTests
    {
        private const string Source = "label start\n> A\n> B\nreturn\n";
        private readonly List<UnityEngine.Object> _spawned = new();
        private string _directory;
        private NovelRunner _runner;
        private NovelScriptAsset _story;
        private JsonSaveStorage _storage;

        private class FakeThumbnails : ISaveThumbnailSource
        {
            public byte[] Bytes;
            public byte[] Capture() => Bytes;
        }

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeSaveLoadViewTests_" + Guid.NewGuid());
            _storage = new JsonSaveStorage(_directory);
            var go = new GameObject("NovelRunner");
            _spawned.Add(go);
            _runner = go.AddComponent<NovelRunner>();
            _runner.ReadLogStorage = new MemoryReadLogStorage();
            _runner.SettingsStorage = new MemorySettingsStorage();
            _runner.ProgressStorage = new MemoryProgressStorage();
            _story = ScriptableObject.CreateInstance<NovelScriptAsset>();
            _story.name = "story";
            _story.Source = Source;
            _spawned.Add(_story);
            _runner.Prepare(_story);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var spawned in _spawned)
            {
                if (spawned != null)
                    UnityEngine.Object.DestroyImmediate(spawned);
            }
            _spawned.Clear();

            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }

        private NovelSaves Saves(string scriptId = "test-script", ISaveThumbnailSource thumbnails = null) =>
            new(_runner, _story, _storage, scriptId, thumbnails);

        [Test]
        public void TranslatesItsTexts_AndKeepsTheSourceForAMissingKey()
        {
            var file = new TextAsset("{\"ui.saveLoad.empty\": \"Пусто\", \"ui.saveLoad.scriptMismatch\": \"Чужая история\"}");
            _spawned.Add(file);
            var languages = new NovelLanguages("en", "English", new[] { new LanguageEntry { code = "ru", name = "Русский", file = file } });
            languages.Select("ru");
            var go = new GameObject("SaveLoad");
            _spawned.Add(go);
            var view = go.AddComponent<SaveLoadView>();
            view.Languages = languages;
            SaveLoadView.SlotUI slot = CreateSlot("slot-0");
            view.slots = new[] { slot };
            view.statusText = new GameObject("Status").AddComponent<TextMeshProUGUI>();
            _spawned.Add(view.statusText.gameObject);
            view.Initialize(Saves());
            view.ShowLoadMode();

            Assert.That(slot.label.text, Is.EqualTo("Пусто"));

            new NovelSaves(_runner, _story, _storage, "other-script").Save("slot-0");
            view.ShowLoadMode();
            slot.button.onClick.Invoke();

            Assert.That(view.statusText.text, Is.EqualTo("Чужая история"));
        }

        private SaveLoadView.SlotUI CreateSlot(string slotId, bool loadOnly = false, bool withExtras = false)
        {
            var go = new GameObject($"Slot_{slotId}");
            _spawned.Add(go);
            var button = go.AddComponent<Button>();
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(go.transform);
            var slot = new SaveLoadView.SlotUI
            {
                slotId = slotId,
                button = button,
                label = labelGo.AddComponent<TextMeshProUGUI>(),
                loadOnly = loadOnly,
            };
            if (withExtras)
            {
                var dateGo = new GameObject("Date");
                dateGo.transform.SetParent(go.transform);
                slot.date = dateGo.AddComponent<TextMeshProUGUI>();
                var imageGo = new GameObject("Thumbnail");
                imageGo.transform.SetParent(go.transform);
                slot.thumbnail = imageGo.AddComponent<RawImage>();
            }
            return slot;
        }

        private SaveLoadView CreateView(NovelSaves saves, params SaveLoadView.SlotUI[] slots)
        {
            var go = new GameObject("SaveLoadView");
            _spawned.Add(go);
            var view = go.AddComponent<SaveLoadView>();
            var statusGo = new GameObject("StatusText");
            statusGo.transform.SetParent(go.transform);
            view.statusText = statusGo.AddComponent<TextMeshProUGUI>();
            view.slots = slots;
            view.Initialize(saves);
            return view;
        }

        private SaveLoadView CreateView(params string[] slotIds) =>
            CreateView(Saves(), Array.ConvertAll(slotIds, id => CreateSlot(id)));

        private static byte[] Jpeg(int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            byte[] bytes = texture.EncodeToJPG(75);
            UnityEngine.Object.DestroyImmediate(texture);
            return bytes;
        }

        [Test]
        public void ShowLoadMode_OnEmptyStorage_AllSlotsShowEmptyAndAreNotInteractable()
        {
            var view = CreateView("slot1", "slot2");

            view.ShowLoadMode();

            Assert.AreEqual("Empty", view.slots[0].label.text);
            Assert.AreEqual("Empty", view.slots[1].label.text);
            Assert.IsFalse(view.slots[0].button.interactable);
            Assert.IsFalse(view.slots[1].button.interactable);
        }

        [Test]
        public void ShowSaveMode_AllSlotsAreInteractable_RegardlessOfOccupancy()
        {
            var view = CreateView("slot1", "slot2");

            view.ShowSaveMode();

            Assert.IsTrue(view.slots[0].button.interactable);
            Assert.IsTrue(view.slots[1].button.interactable);
        }

        [Test]
        public void ClickingSlotInSaveMode_SavesAndRefreshesToOccupied_RaisesOnSaveCompleted()
        {
            var view = CreateView("slot1");
            view.ShowSaveMode();
            bool saveCompleted = false;
            view.OnSaveCompleted += () => saveCompleted = true;

            view.slots[0].button.onClick.Invoke();

            Assert.IsTrue(_storage.SlotExists("slot1"));
            Assert.AreEqual("Occupied", view.slots[0].label.text);
            Assert.IsTrue(saveCompleted);
        }

        [Test]
        public void SaveFailure_KeepsPanelOpen()
        {
            File.WriteAllText(_directory, "a file where the directory should be");
            try
            {
                var view = CreateView("slot1");
                view.ShowSaveMode();
                bool saveCompleted = false;
                view.OnSaveCompleted += () => saveCompleted = true;

                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("NovelForge: could not write save slot"));
                view.slots[0].button.onClick.Invoke();

                Assert.IsFalse(saveCompleted);
            }
            finally
            {
                File.Delete(_directory);
            }
        }

        [Test]
        public void ClickingOccupiedSlotInLoadMode_RaisesOnLoadSucceeded()
        {
            NovelSaves saves = Saves();
            saves.Save("slot1");
            var view = CreateView(saves, CreateSlot("slot1"));
            view.ShowLoadMode();
            bool loadSucceeded = false;
            view.OnLoadSucceeded += () => loadSucceeded = true;

            view.slots[0].button.onClick.Invoke();

            Assert.IsTrue(loadSucceeded);
        }

        [Test]
        public void ClickingSlotInLoadMode_Incompatible_SetsStatusText_DoesNotRaiseOnLoadSucceeded()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(Path.Combine(_directory, "slot1.json"), "{\"SchemaVersion\":999,\"ScriptId\":\"x\"}");
            var view = CreateView("slot1");
            view.ShowLoadMode();
            bool loadSucceeded = false;
            view.OnLoadSucceeded += () => loadSucceeded = true;

            view.slots[0].button.onClick.Invoke();

            Assert.IsFalse(loadSucceeded);
            StringAssert.Contains("incompatible", view.statusText.text.ToLowerInvariant());
        }

        [Test]
        public void SlotLabelsAndMessagesComeFromTheConfiguredTexts()
        {
            Saves("other-story").Save("slot1");
            var view = CreateView("slot1", "slot2");
            view.texts = new SaveLoadView.Texts
            {
                empty = "Пусто",
                occupied = "Занято",
                notFound = "Слот пуст.",
                incompatible = "Старая версия.",
                scriptMismatch = "Это сохранение другой истории.",
            };

            view.ShowLoadMode();
            Assert.AreEqual("Занято", view.slots[0].label.text);
            Assert.AreEqual("Пусто", view.slots[1].label.text);

            view.slots[0].button.onClick.Invoke();
            Assert.AreEqual("Это сохранение другой истории.", view.statusText.text);
        }

        [Test]
        public void LoadMode_ScriptMismatch_ShowsDifferentStoryMessage()
        {
            Saves("other-story").Save("slot1");
            var view = CreateView("slot1");
            view.ShowLoadMode();
            bool loadSucceeded = false;
            view.OnLoadSucceeded += () => loadSucceeded = true;

            view.slots[0].button.onClick.Invoke();

            Assert.IsFalse(loadSucceeded);
            Assert.AreEqual("This save belongs to a different story.", view.statusText.text);
        }

        [Test]
        public void Refresh_MissingSlotWiring_LogsErrorAndSkipsSlot_DoesNotThrow()
        {
            var go = new GameObject("SaveLoadView");
            _spawned.Add(go);
            var view = go.AddComponent<SaveLoadView>();
            view.slots = new[] { new SaveLoadView.SlotUI { slotId = "slot1", button = null, label = null } };
            view.Initialize(Saves());

            LogAssert.Expect(LogType.Error, "NovelForge: SaveLoadView slot 'slot1' is missing button/label — skipping.");
            Assert.DoesNotThrow(() => view.ShowLoadMode());
        }

        [Test]
        public void Date_ShownInLocalTime()
        {
            NovelSaves saves = Saves();
            saves.Save("slot1");
            DateTime savedAt = _storage.Load("slot1").Data.SavedAtUtc.Value;
            var view = CreateView(saves, CreateSlot("slot1", withExtras: true), CreateSlot("slot2", withExtras: true));

            view.ShowLoadMode();

            Assert.AreEqual(savedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), view.slots[0].date.text);
            Assert.AreEqual(string.Empty, view.slots[1].date.text);
        }

        [Test]
        public void BadDateFormat_FallsBackAndWiresEverySlot()
        {
            NovelSaves saves = Saves();
            saves.Save("slot1");
            saves.Save("slot2");
            DateTime savedAt = _storage.Load("slot1").Data.SavedAtUtc.Value;
            var view = CreateView(saves, CreateSlot("slot1", withExtras: true), CreateSlot("slot2", withExtras: true));
            view.texts = SaveLoadView.Texts.English;
            view.texts.dateFormat = "%";

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("NovelForge: .*date format"));
            view.ShowLoadMode();

            Assert.AreEqual(savedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), view.slots[0].date.text);
            Assert.AreEqual("Occupied", view.slots[1].label.text);
            Assert.IsTrue(view.slots[1].button.interactable);
        }

        [Test]
        public void UndatedOldSave_ShowsNoDate()
        {
            NovelSaves saves = Saves();
            saves.Save("slot1");
            SaveData old = _storage.Load("slot1").Data;
            old.SavedAtUtc = null;
            _storage.Save("slot1", old);
            var view = CreateView(saves, CreateSlot("slot1", withExtras: true));

            view.ShowLoadMode();

            Assert.AreEqual(string.Empty, view.slots[0].date.text);
            Assert.AreEqual("Occupied", view.slots[0].label.text);
        }

        private Rect ThumbnailUv(int pictureWidth, int pictureHeight)
        {
            NovelSaves saves = Saves(thumbnails: new FakeThumbnails { Bytes = Jpeg(pictureWidth, pictureHeight) });
            saves.Save("slot1");
            var view = CreateView(saves, CreateSlot("slot1", withExtras: true));
            view.slots[0].thumbnail.rectTransform.sizeDelta = new Vector2(320f, 180f);

            view.ShowLoadMode();

            return view.slots[0].thumbnail.uvRect;
        }

        [Test]
        public void Thumbnail_OfTheSameShape_ShowsWhole()
        {
            Rect uv = ThumbnailUv(320, 180);

            Assert.That(uv.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(uv.y, Is.EqualTo(0f).Within(0.001f));
            Assert.That(uv.width, Is.EqualTo(1f).Within(0.001f));
            Assert.That(uv.height, Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void Thumbnail_FromATallScreen_IsCroppedNotSquashed()
        {
            Rect uv = ThumbnailUv(320, 720);

            Assert.That(uv.width, Is.EqualTo(1f).Within(0.001f));
            Assert.That(uv.height, Is.EqualTo(0.25f).Within(0.001f), "a tall screen in a 16:9 slot");
            Assert.That(uv.y, Is.EqualTo(0.375f).Within(0.001f), "around the middle");
        }

        [Test]
        public void Thumbnail_FromAWideScreen_IsCroppedAtTheSides()
        {
            Rect uv = ThumbnailUv(320, 144);

            Assert.That(uv.height, Is.EqualTo(1f).Within(0.001f));
            Assert.That(uv.width, Is.EqualTo(0.8f).Within(0.001f));
            Assert.That(uv.x, Is.EqualTo(0.1f).Within(0.001f));
        }

        [Test]
        public void Thumbnail_ShownAndReplaced()
        {
            NovelSaves saves = Saves(thumbnails: new FakeThumbnails { Bytes = Jpeg(320, 180) });
            saves.Save("slot1");
            var view = CreateView(saves, CreateSlot("slot1", withExtras: true), CreateSlot("slot2", withExtras: true));

            view.ShowLoadMode();
            Texture first = view.slots[0].thumbnail.texture;
            Assert.IsNotNull(first);
            Assert.AreEqual(320, first.width);
            Assert.IsTrue(view.slots[0].thumbnail.enabled);
            Assert.IsFalse(view.slots[1].thumbnail.enabled);

            view.ShowLoadMode();

            Assert.IsTrue(first == null, "the previous thumbnail texture is destroyed on refresh");
            Assert.IsNotNull(view.slots[0].thumbnail.texture);
        }

        [Test]
        public void LoadOnly_DisabledInSaveMode_EnabledInLoadModeWhenOccupied()
        {
            NovelSaves saves = Saves();
            saves.Save("auto");
            var view = CreateView(saves, CreateSlot("auto", loadOnly: true), CreateSlot("quick", loadOnly: true));

            view.ShowSaveMode();
            Assert.IsFalse(view.slots[0].button.interactable);
            Assert.IsFalse(view.slots[1].button.interactable);

            view.ShowLoadMode();
            Assert.IsTrue(view.slots[0].button.interactable);
            Assert.IsFalse(view.slots[1].button.interactable);
            Assert.AreEqual("Autosave", view.slots[0].label.text);
            Assert.AreEqual("Empty", view.slots[1].label.text);
        }

        [Test]
        public void QuickSlot_UsesQuickLabel()
        {
            NovelSaves saves = Saves();
            saves.Save("quick");
            var view = CreateView(saves, CreateSlot("quick", loadOnly: true));

            view.ShowLoadMode();

            Assert.AreEqual("Quicksave", view.slots[0].label.text);
        }

        private SaveLoadView ViewWithChangedSlot(out NovelSaves saves)
        {
            saves = Saves();
            saves.Save("slot1");
            saves.Save("slot2");
            _story.Source = Source.Replace("> A", "> Alpha");
            return CreateView(saves, CreateSlot("slot1"), CreateSlot("slot2"));
        }

        [Test]
        public void ScriptChanged_FirstClickWarns_SecondLoads()
        {
            var view = ViewWithChangedSlot(out _);
            view.ShowLoadMode();
            int loads = 0;
            view.OnLoadSucceeded += () => loads++;

            view.slots[0].button.onClick.Invoke();
            Assert.AreEqual(0, loads);
            Assert.AreEqual(SaveLoadView.Texts.English.scriptChanged, view.statusText.text);

            view.slots[0].button.onClick.Invoke();
            Assert.AreEqual(1, loads);
        }

        [Test]
        public void ScriptChanged_OtherSlotClearsPending()
        {
            var view = ViewWithChangedSlot(out _);
            view.ShowLoadMode();
            int loads = 0;
            view.OnLoadSucceeded += () => loads++;

            view.slots[0].button.onClick.Invoke();
            view.slots[1].button.onClick.Invoke();
            view.slots[0].button.onClick.Invoke();

            Assert.AreEqual(0, loads);
        }

        [Test]
        public void Reopen_ClearsPending()
        {
            var view = ViewWithChangedSlot(out _);
            view.ShowLoadMode();
            int loads = 0;
            view.OnLoadSucceeded += () => loads++;

            view.slots[0].button.onClick.Invoke();
            view.ShowLoadMode();
            view.slots[0].button.onClick.Invoke();

            Assert.AreEqual(0, loads);
            Assert.AreEqual(SaveLoadView.Texts.English.scriptChanged, view.statusText.text);
        }

        // A scene built with the thumbnail object switched off, as older scenes were, must still show the picture.
        [Test]
        public void AThumbnailObjectLeftInactive_IsSwitchedOnToShowThePicture()
        {
            NovelSaves saves = Saves(thumbnails: new FakeThumbnails { Bytes = Jpeg(320, 180) });
            saves.Save("slot1");
            SaveLoadView.SlotUI slot = CreateSlot("slot1", withExtras: true);
            slot.thumbnail.gameObject.SetActive(false);
            var view = CreateView(saves, slot);

            view.ShowLoadMode();

            Assert.IsTrue(view.slots[0].thumbnail.gameObject.activeSelf);
            Assert.IsTrue(view.slots[0].thumbnail.enabled);
        }

        [Test]
        public void AnEmptySlot_KeepsTheObjectsUnderItsThumbnail()
        {
            var view = CreateView(Saves(), CreateSlot("slot1", withExtras: true));

            view.ShowLoadMode();

            Assert.IsTrue(view.slots[0].thumbnail.gameObject.activeSelf);
            Assert.IsFalse(view.slots[0].thumbnail.enabled);
        }

        [Test]
        public void TheThumbnailTexture_HasNoMipLevels()
        {
            NovelSaves saves = Saves(thumbnails: new FakeThumbnails { Bytes = Jpeg(320, 180) });
            saves.Save("slot1");
            var view = CreateView(saves, CreateSlot("slot1", withExtras: true));

            view.ShowLoadMode();

            Assert.AreEqual(1, view.slots[0].thumbnail.texture.mipmapCount);
        }

        [Test]
        public void AFailedWrite_ShowsAStatus()
        {
            // A file in the folder's place makes every write fail.
            File.WriteAllText(_directory, "not a folder");
            try
            {
                var view = CreateView("slot1");
                view.ShowSaveMode();
                bool completed = false;
                view.OnSaveCompleted += () => completed = true;

                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("NovelForge: could not write save slot"));
                view.slots[0].button.onClick.Invoke();

                Assert.AreEqual(SaveLoadView.Texts.English.saveFailed, view.statusText.text);
                Assert.IsNotEmpty(view.statusText.text);
                Assert.IsFalse(completed);
            }
            finally
            {
                File.Delete(_directory);
            }
        }

        [Test]
        public void ALoadOnlySlot_IsNotSavedIntoEvenWhenClicked()
        {
            var view = CreateView(Saves(), CreateSlot("auto", loadOnly: true));
            view.ShowSaveMode();

            view.slots[0].button.onClick.Invoke();

            Assert.IsFalse(_storage.SlotExists("auto"));
        }
    }
}

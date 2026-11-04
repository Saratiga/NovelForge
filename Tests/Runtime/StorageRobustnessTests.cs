using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class StorageRobustnessTests
    {
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeStorageTests_" + Guid.NewGuid());
            Directory.CreateDirectory(_directory);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_directory, recursive: true);

        private string InDirectory(string fileName) => Path.Combine(_directory, fileName);

        // A folder in the temporary file's place makes the write fail before the real file is touched.
        private void MakeTheTemporaryFileUnwritable(string fileName) =>
            Directory.CreateDirectory(InDirectory(fileName + ".tmp"));

        [Test]
        public void Settings_AKeyOfTheWrongType_ResetsOnlyThatKey()
        {
            File.WriteAllText(InDirectory(JsonSettingsStorage.FileName), "{\"TextSpeed\":\"fast\",\"MusicVolume\":0.25,\"SkipUnread\":true}");

            SettingsData data = new JsonSettingsStorage(_directory).Load();

            Assert.That(data.TextSpeed, Is.EqualTo(new SettingsData().TextSpeed));
            Assert.That(data.MusicVolume, Is.EqualTo(0.25f));
            Assert.That(data.SkipUnread, Is.True);
        }

        [Test]
        public void Settings_SeveralBadKeys_LogOneLine()
        {
            File.WriteAllText(InDirectory(JsonSettingsStorage.FileName), "{\"TextSpeed\":\"fast\",\"AutoSpeed\":\"slow\"}");

            LogAssert.Expect(LogType.Warning, new Regex("NovelForge: .*TextSpeed.*AutoSpeed"));
            new JsonSettingsStorage(_directory).Load();

            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Settings_AFileThatIsNotJson_LoadsNothing()
        {
            File.WriteAllText(InDirectory(JsonSettingsStorage.FileName), "{not json");

            LogAssert.Expect(LogType.Warning, new Regex("NovelForge: could not read"));
            Assert.That(new JsonSettingsStorage(_directory).Load(), Is.Null);
        }

        [Test]
        public void Settings_AFailedWrite_LeavesThePreviousFile()
        {
            string path = InDirectory(JsonSettingsStorage.FileName);
            File.WriteAllText(path, "previous");
            MakeTheTemporaryFileUnwritable(JsonSettingsStorage.FileName);

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: could not write"));
            new JsonSettingsStorage(_directory).Save(new SettingsData());

            Assert.That(File.ReadAllText(path), Is.EqualTo("previous"));
        }

        [Test]
        public void Progress_AFailedWrite_LeavesThePreviousFile()
        {
            string path = InDirectory(JsonProgressStorage.FileName);
            File.WriteAllText(path, "previous");
            MakeTheTemporaryFileUnwritable(JsonProgressStorage.FileName);

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: could not write"));
            new JsonProgressStorage(_directory).Save(new ProgressData());

            Assert.That(File.ReadAllText(path), Is.EqualTo("previous"));
        }

        [Test]
        public void ReadLog_AFailedWrite_LeavesThePreviousFile()
        {
            string path = InDirectory(JsonReadLogStorage.FileName);
            File.WriteAllText(path, "previous");
            MakeTheTemporaryFileUnwritable(JsonReadLogStorage.FileName);

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: could not write"));
            new JsonReadLogStorage(_directory).Save(new[] { "line" });

            Assert.That(File.ReadAllText(path), Is.EqualTo("previous"));
        }

        [Test]
        public void Settings_SaveTwice_LeavesNoTemporaryFile()
        {
            var storage = new JsonSettingsStorage(_directory);

            storage.Save(new SettingsData());
            storage.Save(new SettingsData { MusicVolume = 0.5f });

            Assert.That(storage.Load().MusicVolume, Is.EqualTo(0.5f));
            Assert.That(Directory.GetFiles(_directory), Has.Length.EqualTo(1));
        }

        // Only Windows enforces the lock this test holds.
        [Test]
        [Platform(Include = "Win")]
        public void Saves_ASlotThatCannotBeRead_IsIncompatibleWithoutThrowing()
        {
            var storage = new JsonSaveStorage(_directory);
            string path = InDirectory("slot.json");
            File.WriteAllText(path, "{}");
            using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: could not read save slot 'slot'"));
            SaveLoadResult result = storage.Load("slot");

            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Incompatible));
        }

        [Test]
        public void Settings_WithNoStoredFile_TakeTheCurrentScreenMode()
        {
            Assert.That(NovelSettings.Load(new MemorySettingsStorage(), currentFullScreen: false).FullScreen, Is.False);
            Assert.That(NovelSettings.Load(new MemorySettingsStorage(), currentFullScreen: true).FullScreen, Is.True);
        }

        [Test]
        public void Settings_WithAStoredFile_KeepTheStoredScreenMode()
        {
            var storage = new MemorySettingsStorage { Initial = new SettingsData { FullScreen = true } };

            Assert.That(NovelSettings.Load(storage, currentFullScreen: false).FullScreen, Is.True);
        }
    }
}

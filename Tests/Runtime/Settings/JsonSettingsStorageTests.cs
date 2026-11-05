using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class JsonSettingsStorageTests
    {
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeSettingsTests_" + Guid.NewGuid());
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
            if (File.Exists(_directory))
                File.Delete(_directory);
        }

        [Test]
        public void SaveAndLoad_RoundTrip()
        {
            var settings = NovelSettings.Load(new JsonSettingsStorage(_directory));
            settings.TextSpeed = 0.1f;
            settings.AutoSpeed = 0.9f;
            settings.MusicVolume = 0.2f;
            settings.SfxVolume = 0.3f;
            settings.FullScreen = false;
            settings.SkipUnread = true;
            settings.Save();

            var loaded = NovelSettings.Load(new JsonSettingsStorage(_directory));

            Assert.That(loaded.TextSpeed, Is.EqualTo(0.1f));
            Assert.That(loaded.AutoSpeed, Is.EqualTo(0.9f));
            Assert.That(loaded.MusicVolume, Is.EqualTo(0.2f));
            Assert.That(loaded.SfxVolume, Is.EqualTo(0.3f));
            Assert.That(loaded.FullScreen, Is.False);
            Assert.That(loaded.SkipUnread, Is.True);
            Assert.That(File.Exists(Path.Combine(_directory, JsonSettingsStorage.FileName)), Is.True);
            Assert.That(JsonSettingsStorage.FileName, Is.EqualTo("settings.json"));
        }

        [Test]
        public void Language_RoundTrip_AndAnOldFileHasNone()
        {
            var settings = NovelSettings.Load(new JsonSettingsStorage(_directory));
            settings.Language = "ru";
            settings.Save();

            Assert.That(NovelSettings.Load(new JsonSettingsStorage(_directory)).Language, Is.EqualTo("ru"));

            File.WriteAllText(Path.Combine(_directory, JsonSettingsStorage.FileName), "{\"TextSpeed\": 0.1}");
            Assert.That(NovelSettings.Load(new JsonSettingsStorage(_directory)).Language, Is.Null);
        }

        [Test]
        public void MissingFile_DefaultsSilently()
        {
            var settings = NovelSettings.Load(new JsonSettingsStorage(_directory));

            Assert.That(settings.TextSpeed, Is.EqualTo(0.5f));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void MissingFields_KeepDefaults()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(Path.Combine(_directory, "settings.json"), "{\"MusicVolume\":0.4}");

            var settings = NovelSettings.Load(new JsonSettingsStorage(_directory));

            Assert.That(settings.MusicVolume, Is.EqualTo(0.4f));
            Assert.That(settings.TextSpeed, Is.EqualTo(0.5f));
            Assert.That(settings.FullScreen, Is.True);
        }

        [Test]
        public void CorruptFile_Defaults()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(Path.Combine(_directory, "settings.json"), "{not json");

            LogAssert.Expect(LogType.Warning, new Regex("NovelForge: could not read .*settings"));
            var settings = NovelSettings.Load(new JsonSettingsStorage(_directory));

            Assert.That(settings.TextSpeed, Is.EqualTo(0.5f));
            Assert.That(settings.MusicVolume, Is.EqualTo(1f));
        }

        [Test]
        public void WriteFailure_LogsOnce()
        {
            File.WriteAllText(_directory, "a file where the directory should be");
            var storage = new JsonSettingsStorage(_directory);

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: could not write .*settings"));
            Assert.DoesNotThrow(() => storage.Save(new SettingsData()));
            Assert.DoesNotThrow(() => storage.Save(new SettingsData()));
            LogAssert.NoUnexpectedReceived();
        }
    }
}

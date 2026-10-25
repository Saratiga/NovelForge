using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class JsonProgressStorageTests
    {
        private string _directory;

        [SetUp]
        public void SetUp() => _directory = Path.Combine(Path.GetTempPath(), "NovelForgeProgressTests_" + Guid.NewGuid());

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
            if (File.Exists(_directory))
                File.Delete(_directory);
        }

        private string FilePath => Path.Combine(_directory, "progress.json");

        [Test]
        public void RoundTrip()
        {
            var progress = new PlayerProgress(new JsonProgressStorage(_directory));
            progress.MarkEnding("good");
            progress.MarkCg("photo");

            var loaded = new PlayerProgress(new JsonProgressStorage(_directory));

            Assert.That(loaded.HasEnding("good"), Is.True);
            Assert.That(loaded.HasSeenCg("photo"), Is.True);
            Assert.That(JsonProgressStorage.FileName, Is.EqualTo("progress.json"));
            StringAssert.Contains("\"endings\"", File.ReadAllText(FilePath));
            StringAssert.Contains("\"cgs\"", File.ReadAllText(FilePath));
        }

        [Test]
        public void MissingFile_EmptySilently()
        {
            var progress = new PlayerProgress(new JsonProgressStorage(_directory));

            Assert.That(progress.Endings, Is.Empty);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void CorruptFile_Empty()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(FilePath, "{bad");

            LogAssert.Expect(LogType.Warning, new Regex("NovelForge: could not read .*progress"));
            var progress = new PlayerProgress(new JsonProgressStorage(_directory));

            Assert.That(progress.Endings, Is.Empty);
        }

        [Test]
        public void NullLists_EmptyWithoutWarning()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(FilePath, "{\"endings\":null}");

            var progress = new PlayerProgress(new JsonProgressStorage(_directory));

            Assert.That(progress.Endings, Is.Empty);
            Assert.That(progress.SeenCgs, Is.Empty);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void WriteFailure_LogsOnce()
        {
            File.WriteAllText(_directory, "a file where the directory should be");
            var progress = new PlayerProgress(new JsonProgressStorage(_directory));

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: could not write .*progress"));
            Assert.DoesNotThrow(() => progress.MarkEnding("a"));
            Assert.DoesNotThrow(() => progress.MarkEnding("b"));
            LogAssert.NoUnexpectedReceived();
        }
    }
}

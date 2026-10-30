using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class SaveWriteResultTests
    {
        private string _directory;

        private class FakeThumbnails : ISaveThumbnailSource
        {
            public Func<byte[]> Capture;
            byte[] ISaveThumbnailSource.Capture() => Capture();
        }

        [SetUp]
        public void SetUp() => _directory = Path.Combine(Path.GetTempPath(), "NovelForgeSaveWriteTests_" + Guid.NewGuid());

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
            if (File.Exists(_directory))
                File.Delete(_directory);
        }

        private SaveLoadController Controller(ISaveStorage storage, ISaveThumbnailSource thumbnails = null)
        {
            var context = new StoryContext();
            var playback = new PlaybackController(new ScriptCompiler().Compile("label start\n> A\n"), context);
            return new SaveLoadController(playback, context, "story", storage, thumbnails);
        }

        [Test]
        public void JsonSave_WriteError_ReturnsFalse()
        {
            File.WriteAllText(_directory, "a file where the directory should be");
            var storage = new JsonSaveStorage(_directory);

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: could not write save slot 'slot'"));
            bool saved = false;
            Assert.DoesNotThrow(() => saved = Controller(storage).SaveTo("slot"));

            Assert.That(saved, Is.False);
        }

        [Test]
        public void JsonSave_Success_ReturnsTrue()
        {
            Assert.That(Controller(new JsonSaveStorage(_directory)).SaveTo("slot"), Is.True);
        }

        [Test]
        public void Thumbnail_StoredAndRoundTrips()
        {
            var storage = new JsonSaveStorage(_directory);

            Controller(storage, new FakeThumbnails { Capture = () => new byte[] { 1, 2, 3 } }).SaveTo("slot");

            Assert.That(storage.Load("slot").Data.Thumbnail, Is.EqualTo(new byte[] { 1, 2, 3 }));
        }

        [Test]
        public void ThrowingThumbnail_SavesWithoutPicture()
        {
            var storage = new JsonSaveStorage(_directory);

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: could not capture a save thumbnail"));
            bool saved = Controller(storage, new FakeThumbnails { Capture = () => throw new InvalidOperationException("boom") }).SaveTo("slot");

            Assert.That(saved, Is.True);
            Assert.That(storage.Load("slot").Data.Thumbnail, Is.Null);
        }
    }
}

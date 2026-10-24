using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class JsonReadLogStorageTests
    {
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeReadLogTests_" + Guid.NewGuid());
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }

        [Test]
        public void RoundTrip()
        {
            new JsonReadLogStorage(_directory).Save(new[] { "x:1", "y:2" });

            Assert.That(new JsonReadLogStorage(_directory).Load(), Is.EquivalentTo(new[] { "x:1", "y:2" }));
        }

        [Test]
        public void MissingFile_LoadsEmpty()
        {
            Directory.CreateDirectory(_directory);

            Assert.That(new JsonReadLogStorage(_directory).Load(), Is.Empty);
        }

        [Test]
        public void MissingDirectory_IsCreatedOnSave()
        {
            string nested = Path.Combine(_directory, "a", "b");

            new JsonReadLogStorage(nested).Save(new[] { "k" });

            Assert.That(File.Exists(Path.Combine(nested, "read_lines.json")), Is.True);
        }

        [Test]
        public void CorruptFile_LoadsEmptyWithWarning()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(Path.Combine(_directory, "read_lines.json"), "{not json");

            LogAssert.Expect(LogType.Warning, new Regex("NovelForge: .*read_lines"));
            Assert.That(new JsonReadLogStorage(_directory).Load().ToArray(), Is.Empty);
        }

        [Test]
        public void InvalidPath_LogsInsteadOfThrowing()
        {
            var storage = new JsonReadLogStorage(_directory + Path.DirectorySeparatorChar + "bad|<dir>");

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*read_lines"));
            Assert.DoesNotThrow(() => storage.Save(new[] { "a" }));
            Assert.That(storage.Load(), Is.Empty);
        }

        [Test]
        public void WriteFailure_LogsOnce()
        {
            Directory.CreateDirectory(Path.Combine(_directory, "read_lines.json"));
            var storage = new JsonReadLogStorage(_directory);

            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*read_lines"));
            storage.Save(new[] { "a" });
            storage.Save(new[] { "b" });
            LogAssert.NoUnexpectedReceived();
        }
    }
}

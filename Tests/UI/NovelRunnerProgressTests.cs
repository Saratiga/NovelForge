using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class NovelRunnerProgressTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null)
                Object.DestroyImmediate(_go);
        }

        private NovelRunner CreateRunner(string source)
        {
            _go = new GameObject("NovelRunner");
            var runner = _go.AddComponent<NovelRunner>();
            runner.ReadLogStorage = new MemoryReadLogStorage();
            runner.SettingsStorage = new MemorySettingsStorage();
            runner.ProgressStorage = new MemoryProgressStorage();
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = source;
            runner.script = asset;
            return runner;
        }

        [Test]
        public void Runner_ProgressBeforePrepare()
        {
            NovelRunner runner = CreateRunner("label start\nend good\n");

            Assert.That(runner.Progress, Is.Not.Null);
            Assert.That(runner.Progress, Is.SameAs(runner.Progress));
            Assert.That(runner.Playback, Is.Null);
        }

        [Test]
        public void NewStorage_AfterAccess_LoadsFromIt()
        {
            NovelRunner runner = CreateRunner("label start\nend good\n");
            PlayerProgress first = runner.Progress;
            var storage = new MemoryProgressStorage { Initial = new ProgressData { Endings = new System.Collections.Generic.List<string> { "old" } } };

            runner.ProgressStorage = storage;

            Assert.That(runner.Progress, Is.Not.SameAs(first));
            Assert.That(runner.Progress.HasEnding("old"), Is.True);
        }

        [Test]
        public void Runner_RecordsEnding()
        {
            NovelRunner runner = CreateRunner("label start\nend good\n");
            runner.Prepare();

            CoroutineTestUtil.RunToCompletion(runner.RunAndNotify());

            Assert.That(runner.Context.Progress, Is.SameAs(runner.Progress));
            Assert.That(runner.Progress.HasEnding("good"), Is.True);
        }
    }
}

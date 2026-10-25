using System.Collections;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class NovelRunnerLifecycleTests
    {
        private GameObject _go;

        // A wait that never ends, so a begun run stays running in EditMode.
        private class EndlessTiming : ITimingPresenter
        {
            public IEnumerator Wait(float seconds)
            {
                while (true)
                    yield return null;
            }
        }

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
        public void Runner_RaisesBeforeChoice()
        {
            NovelRunner runner = CreateRunner("label start\nchoice\n\"A\" -> a\n\"B\" -> a\nlabel a\nend done\n");
            runner.Prepare();
            var choices = new RecordingChoicePresenter();
            runner.Context.Choices = choices;
            int raised = 0;
            int choicesShownWhenRaised = -1;
            runner.BeforeChoice += () =>
            {
                raised++;
                choicesShownWhenRaised = choices.Calls.Count;
            };

            CoroutineTestUtil.RunToCompletion(runner.RunAndNotify());

            Assert.That(raised, Is.EqualTo(1));
            Assert.That(choicesShownWhenRaised, Is.EqualTo(0));
        }

        [Test]
        public void ThrowingBeforeChoice_StillShowsTheChoice()
        {
            NovelRunner runner = CreateRunner("label start\nchoice\n\"A\" -> a\nlabel a\nend done\n");
            runner.Prepare();
            var choices = new RecordingChoicePresenter();
            runner.Context.Choices = choices;
            runner.BeforeChoice += () => throw new System.InvalidOperationException("disk full");

            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("NovelForge: .*BeforeChoice.*disk full"));
            CoroutineTestUtil.RunToCompletion(runner.RunAndNotify());

            Assert.That(choices.Calls, Has.Count.EqualTo(1));
            Assert.That(runner.Ending, Is.EqualTo("done"));
            Assert.That(runner.IsRunning, Is.False);
        }

        [Test]
        public void IsRunning_FalseAfterPrepare_TrueAfterBegin()
        {
            NovelRunner runner = CreateRunner("label start\nwait 1\n");
            runner.Timing = new EndlessTiming();
            runner.Prepare();
            Assert.That(runner.IsRunning, Is.False);

            runner.Begin();

            Assert.That(runner.IsRunning, Is.True);
        }

        [Test]
        public void IsRunning_FalseAfterStop()
        {
            NovelRunner runner = CreateRunner("label start\nwait 1\n");
            runner.Timing = new EndlessTiming();
            runner.Prepare();
            runner.Begin();

            runner.Stop();

            Assert.That(runner.IsRunning, Is.False);
        }

        [Test]
        public void IsRunning_FalseAfterNextPrepare()
        {
            NovelRunner runner = CreateRunner("label start\nwait 1\n");
            runner.Timing = new EndlessTiming();
            runner.Prepare();
            runner.Begin();

            runner.Prepare();

            Assert.That(runner.IsRunning, Is.False);
        }

        [Test]
        public void IsRunning_FalseWhenTheRunFinishes()
        {
            NovelRunner runner = CreateRunner("label start\nend done\n");
            runner.Prepare();
            IEnumerator routine = runner.RunAndNotify();
            bool runningDuring = false;
            runner.OnFinished += () => runningDuring = runner.IsRunning;

            CoroutineTestUtil.RunToCompletion(routine);

            Assert.That(runner.IsRunning, Is.False);
            Assert.That(runningDuring, Is.False);
        }
    }
}

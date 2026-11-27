using System.Collections;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    // Ruling 20: a script function is callable from the runtime expression path, not only from
    // another function. The runner is the path that builds the StoryContext the commands read.
    public class NovelRunnerScriptFunctionTests
    {
        private const string Story =
            "function add1(a)\n" +
            "return a + 1\n" +
            "endfunction\n" +
            "label start\n" +
            "set x = add1(1)\n" +
            "end done\n";

        private GameObject _go;
        private NovelRunner _runner;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("NovelRunner");
            _runner = _go.AddComponent<NovelRunner>();
            _runner.dialogue = _go.AddComponent<DialoguePresenter>();
            _runner.choices = _go.AddComponent<ChoiceView>();
            _runner.audio = _go.AddComponent<AudioPresenter>();
            _runner.backgrounds = _go.AddComponent<BackgroundPresenter>();
            _runner.ReadLogStorage = new MemoryReadLogStorage();
            _runner.SettingsStorage = new MemorySettingsStorage();
            _runner.ProgressStorage = new MemoryProgressStorage();

            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = Story;
            _runner.script = asset;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_go);

        // Unity's real coroutine engine auto-drives a yielded IEnumerator to completion before
        // resuming its parent; flatten the nested yields by hand, as NovelRunnerTests does.
        private static void Pump(IEnumerator routine)
        {
            while (routine.MoveNext())
            {
                if (routine.Current is IEnumerator nested)
                    Pump(nested);
            }
        }

        [Test]
        public void Run_ScriptFunctionCalledFromSet_AssignsItsResult()
        {
            _runner.Prepare();

            Pump(_runner.RunAndNotify());

            Assert.That(_runner.Context.Variables.TryGet("x", out object x), Is.True,
                "set x = add1(1) did not assign x; the runtime could not resolve the script function.");
            Assert.That(x, Is.EqualTo(2d));
        }
    }
}

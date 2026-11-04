using System.Collections.Generic;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using NovelForge.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Editor.Tests
{
    public class LiveReloadTests
    {
        private const string Story = "label a\n> one\nend good\n";

        private readonly List<GameObject> _spawned = new();
        private NovelScriptAsset _asset;

        [SetUp]
        public void SetUp()
        {
            _asset = Asset(Story);
            LiveReload.LastResult = null;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned)
                Object.DestroyImmediate(go);
            _spawned.Clear();
            LiveReload.LastResult = null;
        }

        private static NovelScriptAsset Asset(string source)
        {
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = source;
            return asset;
        }

        private NovelRunner RunnerOn(NovelScriptAsset asset)
        {
            var go = new GameObject("Runner");
            _spawned.Add(go);
            var runner = go.AddComponent<NovelRunner>();
            runner.ReadLogStorage = new MemoryReadLogStorage();
            runner.SettingsStorage = new MemorySettingsStorage();
            runner.ProgressStorage = new MemoryProgressStorage();
            runner.Prepare(asset);
            return runner;
        }

        [Test]
        public void TakesTheRunnerOnThisScriptWhenTheTextDiffers()
        {
            NovelRunner runner = RunnerOn(_asset);

            CollectionAssert.AreEqual(new[] { runner }, LiveReload.RunnersToReload(new[] { runner }, _asset, "> changed\n"));
        }

        [Test]
        public void SkipsARunnerOnAnotherScript()
        {
            NovelRunner other = RunnerOn(Asset(Story));

            Assert.IsEmpty(LiveReload.RunnersToReload(new[] { other }, _asset, "> changed\n"));
        }

        [Test]
        public void AnImportThatChangedNothing_ReloadsNothing()
        {
            NovelRunner runner = RunnerOn(_asset);

            Assert.IsEmpty(LiveReload.RunnersToReload(new[] { runner }, _asset, Story));
        }

        [Test]
        public void SkipsADestroyedRunner()
        {
            NovelRunner runner = RunnerOn(_asset);
            Object.DestroyImmediate(runner.gameObject);

            Assert.IsEmpty(LiveReload.RunnersToReload(new[] { runner }, _asset, "> changed\n"));
        }

        [Test]
        public void Apply_LogsTheNewPlaceAndKeepsTheResult()
        {
            NovelRunner runner = RunnerOn(_asset);
            runner.Begin();
            _asset.Source = "label a\n> edited\nend good\n";

            LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex("^NovelForge: script reloaded, continuing at 'a' \\+0 \\(line 2\\)"));
            LiveReload.Apply(new[] { runner }, _asset);

            Assert.AreEqual(StoryReloadStatus.Reloaded, LiveReload.LastResult.Value.Status);
            Assert.AreEqual(_asset.Source, runner.LoadedSource);
        }

        [Test]
        public void Apply_ARunNotBegun_TakesTheNewText()
        {
            NovelRunner runner = RunnerOn(_asset);
            _asset.Source = "label a\n> edited\nend good\n";

            LiveReload.Apply(new[] { runner }, _asset);

            Assert.AreEqual(_asset.Source, runner.LoadedSource);
            Assert.IsFalse(runner.IsRunning);
        }

        [Test]
        public void Apply_ARunThatStopped_LeavesNoResult()
        {
            NovelRunner runner = RunnerOn(_asset);
            runner.Begin();
            runner.Stop();
            _asset.Source = "label a\n> edited\nend good\n";

            LiveReload.Apply(new[] { runner }, _asset);

            Assert.IsNull(LiveReload.LastResult);
        }

        [Test]
        public void Apply_ACompileError_KeepsItForTheWindow()
        {
            NovelRunner runner = RunnerOn(_asset);
            runner.Begin();
            _asset.Source = "jump nowhere\n";

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("^NovelForge: .*nowhere"));
            LiveReload.Apply(new[] { runner }, _asset);

            Assert.AreEqual(StoryReloadStatus.CompileError, LiveReload.LastResult.Value.Status);
            Assert.AreEqual(1, LiveReload.LastResult.Value.Line);
        }

        [Test]
        public void LeavingPlayMode_ForgetsTheLastResult()
        {
            LiveReload.LastResult = new StoryReloadResult(StoryReloadStatus.Reloaded, "done", 1);

            LiveReload.OnPlayModeChanged(UnityEditor.PlayModeStateChange.ExitingPlayMode);
            Assert.That(LiveReload.LastResult, Is.Not.Null);

            LiveReload.OnPlayModeChanged(UnityEditor.PlayModeStateChange.EnteredEditMode);
            Assert.That(LiveReload.LastResult, Is.Null);
        }
    }
}

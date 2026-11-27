using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.UI.Tests
{
    public class NovelRunnerReloadTests
    {
        private const string Story =
            "set n = 1\n" +
            "> before\n" +
            "gosub sub\n" +
            "end good\n" +
            "label sub\n" +
            "> first\n" +
            "> second\n" +
            "return\n";

        private GameObject _go;
        private NovelRunner _runner;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("NovelRunner");
            _runner = _go.AddComponent<NovelRunner>();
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

        // Prepares and begins the story on the line "first", inside the subroutine. In EditMode a begun coroutine takes
        // only its first step, so the run stays there; the lines themselves are checked in ReloadPlayModeTests.
        private void BeginInsideTheSubroutine()
        {
            _runner.Prepare();
            NovelScript script = _runner.Playback.Script;
            _runner.Context.Variables.Set("n", 7);
            _runner.Context.Reading.AddHistory(new HistoryEntry { Kind = HistoryEntryKind.Line, Text = "before" });
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot
            {
                PointerIndex = script.Labels["sub"],
                CallStack = new[] { 3 },
            });
            _runner.Begin();
        }

        [Test]
        public void NotPrepared_ReturnsNotRunning()
        {
            StoryReloadResult result = _runner.Reload("> new\nend x\n");

            Assert.AreEqual(StoryReloadStatus.NotRunning, result.Status);
        }

        [Test]
        public void PreparedButNotBegun_TakesTheNewTextWithoutStarting()
        {
            _runner.Prepare();
            PlaybackController before = _runner.Playback;

            StoryReloadResult result = _runner.Reload("> new\nend x\n");

            Assert.AreEqual(StoryReloadStatus.Reloaded, result.Status);
            Assert.AreNotSame(before, _runner.Playback);
            Assert.AreEqual("> new\nend x\n", _runner.LoadedSource);
            Assert.IsFalse(_runner.IsRunning);
        }

        // A game waits on its title with a run prepared at the top; renaming the first label loses nothing there.
        [Test]
        public void PreparedAtTheTop_TakesTheNewTextEvenWithTheFirstLabelRenamed()
        {
            _runner.Prepare();
            _runner.Reload("label one\n> A\n");
            Assert.AreEqual("label one\n> A\n", _runner.LoadedSource);

            StoryReloadResult result = _runner.Reload("label renamed\n> A\n");

            Assert.AreEqual(StoryReloadStatus.Reloaded, result.Status);
            Assert.AreEqual(0, _runner.Playback.CurrentIndex);
        }

        [Test]
        public void PreparedAndRestoredButNotBegun_KeepsItsPlace()
        {
            _runner.Prepare();
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = _runner.Playback.Script.Labels["sub"], CallStack = new[] { 3 } });

            StoryReloadResult result = _runner.Reload("> more\n" + Story);

            Assert.AreEqual(StoryReloadStatus.Reloaded, result.Status);
            Assert.AreEqual(_runner.Playback.Script.Labels["sub"], _runner.Playback.CurrentIndex);
        }

        [Test]
        public void Stopped_ReturnsNotRunning()
        {
            BeginInsideTheSubroutine();
            _runner.Stop();

            StoryReloadResult result = _runner.Reload("> new\nend x\n");

            Assert.AreEqual(StoryReloadStatus.NotRunning, result.Status);
        }

        [Test]
        public void Finished_ReturnsNotRunning()
        {
            _runner.Prepare();
            _runner.Context.Dialogue = new RecordingDialoguePresenter();
            CoroutineTestUtil.RunToCompletion(_runner.RunAndNotify());

            StoryReloadResult result = _runner.Reload("> new\nend x\n");

            Assert.AreEqual(StoryReloadStatus.NotRunning, result.Status);
        }

        [Test]
        public void ACompileError_KeepsTheRunAndReportsTheLine()
        {
            BeginInsideTheSubroutine();
            PlaybackController before = _runner.Playback;

            LogAssert.Expect(LogType.Error, new Regex("^NovelForge: .*nowhere"));
            StoryReloadResult result = _runner.Reload("> ok\njump nowhere\n");

            Assert.AreEqual(StoryReloadStatus.CompileError, result.Status);
            Assert.AreEqual(2, result.Line);
            Assert.AreSame(before, _runner.Playback);
            Assert.AreEqual(Story, _runner.LoadedSource);
        }

        [Test]
        public void ALostLabel_KeepsTheRun()
        {
            BeginInsideTheSubroutine();
            PlaybackController before = _runner.Playback;

            LogAssert.Expect(LogType.Error, new Regex("^NovelForge: .*sub"));
            StoryReloadResult result = _runner.Reload("> only\nend x\n");

            Assert.AreEqual(StoryReloadStatus.PositionLost, result.Status);
            Assert.AreSame(before, _runner.Playback);
        }

        [Test]
        public void ALostStackLabel_KeepsTheRun()
        {
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = "label top\n> a\ngosub sub\nend x\nlabel sub\n> first\nreturn\n";
            _runner.Prepare(asset);
            NovelScript script = _runner.Playback.Script;
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = script.Labels["sub"], CallStack = new[] { script.Labels["top"] } });
            _runner.Begin();
            PlaybackController before = _runner.Playback;

            LogAssert.Expect(LogType.Error, new Regex("^NovelForge: .*top"));
            StoryReloadResult result = _runner.Reload("label gone\ngosub sub\nlabel sub\n> first\nreturn\n");

            Assert.AreEqual(StoryReloadStatus.PositionLost, result.Status);
            Assert.AreSame(before, _runner.Playback);
        }

        [Test]
        public void AnOffsetPastTheEndOfItsLabel_KeepsTheRunInsteadOfRestartingTheLabel()
        {
            BeginInsideTheSubroutine();
            int atSecond = _runner.Playback.Script.Labels["sub"] + 1;
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = atSecond, CallStack = new[] { 3 } });
            PlaybackController before = _runner.Playback;

            LogAssert.Expect(LogType.Error, new Regex("^NovelForge: .*sub"));
            StoryReloadResult result = _runner.Reload("set n = 1\n> before\ngosub sub\nend good\nlabel sub\n");

            Assert.AreEqual(StoryReloadStatus.PositionLost, result.Status);
            Assert.AreSame(before, _runner.Playback);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void APositionBeforeTheFirstLabel_PastANewLabel_KeepsTheRun()
        {
            _runner.Prepare();
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = 1, CallStack = new int[0] });
            _runner.Begin();
            PlaybackController before = _runner.Playback;

            LogAssert.Expect(LogType.Error, new Regex("^NovelForge: "));
            StoryReloadResult result = _runner.Reload("label new_first\n" + Story);

            Assert.AreEqual(StoryReloadStatus.PositionLost, result.Status);
            Assert.AreSame(before, _runner.Playback);
        }

        [Test]
        public void AReturnToTheEndOfTheScript_StaysValid()
        {
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = "jump go\nlabel sub\n> inside\nreturn\nlabel go\ngosub sub\n";
            _runner.Prepare(asset);
            NovelScript script = _runner.Playback.Script;
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = script.Labels["sub"], CallStack = new[] { script.Commands.Count } });
            _runner.Begin();

            StoryReloadResult result = _runner.Reload(asset.Source.Replace("> inside", "> edited"));

            Assert.AreEqual(StoryReloadStatus.Reloaded, result.Status);
        }

        [Test]
        public void Reloaded_ContinuesAtTheSamePosition()
        {
            BeginInsideTheSubroutine();

            StoryReloadResult result = _runner.Reload(Story.Replace("> first", "> edited"));

            Assert.AreEqual(StoryReloadStatus.Reloaded, result.Status);
            Assert.AreEqual(_runner.Playback.Script.Labels["sub"], _runner.Playback.CurrentIndex);
            Assert.AreEqual(6, result.Line);
            Assert.That(result.Message, Does.Contain("'sub'"));
        }

        [Test]
        public void Reloaded_KeepsTheStateOfTheRun()
        {
            BeginInsideTheSubroutine();
            StoryContext context = _runner.Context;
            PlaybackController before = _runner.Playback;

            _runner.Reload(Story.Replace("> first", "> edited"));

            Assert.AreSame(context, _runner.Context);
            Assert.AreNotSame(before, _runner.Playback);
            Assert.AreEqual(7, _runner.Context.Variables.GetInt("n"));
            Assert.AreEqual(1, _runner.Context.Reading.History.Count);
            Assert.IsTrue(_runner.IsRunning);
            CollectionAssert.AreEqual(new[] { 3 }, _runner.Playback.CreateSnapshot().CallStack);
        }

        [Test]
        public void Reloaded_ThePositionFollowsItsLabelWhenTextAboveGrows()
        {
            BeginInsideTheSubroutine();

            _runner.Reload(Story.Replace("label sub", "> grew\nlabel sub"));

            Assert.AreEqual(_runner.Playback.Script.Labels["sub"], _runner.Playback.CurrentIndex);
        }

        [Test]
        public void Reload_OfAScriptWithIncludes_RecompilesTheIncludedContent()
        {
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = "include \"chapter2.nfscript\"\nlabel start\njump chapter2\n";
            asset.EntryPath = "Assets/Story/main.nfscript";
            asset.IncludePaths = new List<string> { "Assets/Story/chapter2.nfscript" };
            asset.IncludeTexts = new List<string> { "label chapter2\n> Shared\nend good\n" };
            _runner.Prepare(asset);
            _runner.Begin();

            StoryReloadResult result = _runner.Reload(
                "include \"chapter2.nfscript\"\nlabel start\n> edited\njump chapter2\n");

            Assert.AreEqual(StoryReloadStatus.Reloaded, result.Status);
            Assert.That(_runner.Playback.Script.Labels.ContainsKey("chapter2"), Is.True);
            Assert.That(_runner.Playback.Script.SourceTextOf("chapter2_1"), Is.EqualTo("Shared"));
        }

        [Test]
        public void LoadedSource_FollowsPrepareAndReload()
        {
            BeginInsideTheSubroutine();
            Assert.AreEqual(Story, _runner.LoadedSource);

            string edited = Story.Replace("> first", "> edited");
            _runner.Reload(edited);

            Assert.AreEqual(edited, _runner.LoadedSource);
        }
    }
}

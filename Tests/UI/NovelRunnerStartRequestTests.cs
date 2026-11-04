using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.UI.Tests
{
    public class NovelRunnerStartRequestTests
    {
        private const string Story =
            "> one\n" +
            "gosub sub\n" +
            "> after\n" +
            "end good\n" +
            "label sub\n" +
            "> inside\n" +
            "return\n" +
            "label check\n" +
            "if x == 3\n" +
            "> three\n" +
            "endif\n" +
            "end checked\n";

        private GameObject _go;
        private NovelRunner _runner;
        private NovelScriptAsset _asset;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("NovelRunner");
            _runner = _go.AddComponent<NovelRunner>();
            _runner.ReadLogStorage = new MemoryReadLogStorage();
            _runner.SettingsStorage = new MemorySettingsStorage();
            _runner.ProgressStorage = new MemoryProgressStorage();
            _asset = Asset(Story);
            _runner.script = _asset;
        }

        [TearDown]
        public void TearDown()
        {
            NovelRunner.PendingStart = null;
            Object.DestroyImmediate(_go);
        }

        private static NovelScriptAsset Asset(string source)
        {
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = source;
            return asset;
        }

        private StoryStartRequest RequestAt(string label) => new()
        {
            Script = _asset,
            Position = new ScriptPosition { Label = label, Offset = 0 },
            CallStack = new[] { new ScriptPosition { Label = null, Offset = 2 } },
            Variables = new Dictionary<string, object> { ["n"] = 5 },
            Scene = new SceneState { Background = "room" },
        };

        [Test]
        public void Prepare_AppliesPositionStackVariablesAndScene()
        {
            NovelRunner.PendingStart = RequestAt("sub");

            _runner.Prepare();

            PlaybackSnapshot snapshot = _runner.Playback.CreateSnapshot();
            Assert.AreEqual(_runner.Playback.Script.Labels["sub"], snapshot.PointerIndex);
            CollectionAssert.AreEqual(new[] { 2 }, snapshot.CallStack);
            Assert.AreEqual(5, _runner.Context.Variables.GetInt("n"));
            Assert.AreEqual("room", _runner.Context.Scene.Background);
        }

        [Test]
        public void TheRequestIsOneShot()
        {
            NovelRunner.PendingStart = RequestAt("sub");
            Assert.IsTrue(_runner.HasStartRequest);

            _runner.Prepare();
            Assert.IsFalse(_runner.HasStartRequest);

            _runner.Prepare();
            Assert.AreEqual(0, _runner.Playback.CurrentIndex);
        }

        [Test]
        public void AnotherScript_StartsFromTheBeginningAndLeavesTheRequestForItsRunner()
        {
            NovelScriptAsset other = Asset(Story);
            NovelRunner.PendingStart = RequestAt("sub");
            NovelRunner.PendingStart.Script = other;

            LogAssert.Expect(LogType.Warning, new Regex("^NovelForge: .*another script"));
            _runner.Prepare();

            Assert.AreEqual(0, _runner.Playback.CurrentIndex);
            Assert.IsFalse(_runner.Context.Variables.TryGet("n", out _));
            Assert.IsNotNull(NovelRunner.PendingStart);

            _runner.Prepare(other);

            Assert.AreEqual(_runner.Playback.Script.Labels["sub"], _runner.Playback.CurrentIndex);
            Assert.IsFalse(_runner.HasStartRequest);
        }

        // A game checks this where it would show its title; a request for another script must not skip the title.
        [Test]
        public void HasStartRequest_IsOnlyAboutThisRunnersScript()
        {
            NovelRunner.PendingStart = RequestAt("sub");
            Assert.IsTrue(_runner.HasStartRequest);

            NovelRunner.PendingStart.Script = Asset(Story);
            Assert.IsFalse(_runner.HasStartRequest);
        }

        // A game may keep no script on the runner and hand one to Prepare, so before that the answer is yes.
        [Test]
        public void HasStartRequest_WithNoScriptYet_IsTrue()
        {
            _runner.script = null;
            NovelRunner.PendingStart = RequestAt("sub");

            Assert.IsTrue(_runner.HasStartRequest);
        }

        [Test]
        public void HasStartRequest_AfterPreparingAnotherScript_IsFalse()
        {
            _runner.script = null;
            NovelRunner.PendingStart = RequestAt("sub");
            NovelScriptAsset other = Asset(Story);

            LogAssert.Expect(LogType.Warning, new Regex("^NovelForge: .*another script"));
            _runner.Prepare(other);

            Assert.IsFalse(_runner.HasStartRequest);
        }

        [Test]
        public void ALostPositionWithoutALabel_SaysWhereItWas()
        {
            StoryStartRequest request = RequestAt("sub");
            request.Position = new ScriptPosition { Label = null, Offset = -1 };
            NovelRunner.PendingStart = request;

            LogAssert.Expect(LogType.Error, new Regex("^NovelForge: .*before the first label.*starting from the beginning"));
            _runner.Prepare();

            Assert.AreEqual(0, _runner.Playback.CurrentIndex);
        }

        [Test]
        public void ALostLabel_LogsOneErrorAndStartsFromTheBeginning()
        {
            NovelRunner.PendingStart = RequestAt("gone");

            LogAssert.Expect(LogType.Error, new Regex("^NovelForge: .*gone"));
            _runner.Prepare();

            Assert.AreEqual(0, _runner.Playback.CurrentIndex);
            Assert.IsNull(_runner.Context.Scene.Background);
        }

        [Test]
        public void ALostStackLabel_LogsOneErrorAndStartsFromTheBeginning()
        {
            NovelRunner.PendingStart = RequestAt("sub");
            NovelRunner.PendingStart.CallStack = new[] { new ScriptPosition { Label = "gone", Offset = 0 } };

            LogAssert.Expect(LogType.Error, new Regex("^NovelForge: .*gone"));
            _runner.Prepare();

            Assert.AreEqual(0, _runner.Playback.CurrentIndex);
        }

        [Test]
        public void AFailedCompile_KeepsTheRequest()
        {
            NovelRunner.PendingStart = RequestAt("sub");
            _asset.Source = "jump nowhere\n";

            LogAssert.Expect(LogType.Error, new Regex("could not compile"));
            _runner.Prepare();

            Assert.IsTrue(_runner.HasStartRequest);
            Assert.IsNull(_runner.CurrentScript);
        }

        [Test]
        public void CurrentScript_IsWhatPreparePlays()
        {
            _runner.Prepare();

            Assert.AreSame(_asset, _runner.CurrentScript);
        }

        [Test]
        public void ALongFromJson_StillComparesAsANumber()
        {
            NovelRunner.PendingStart = RequestAt("check");
            NovelRunner.PendingStart.CallStack = null;
            NovelRunner.PendingStart.Variables = new Dictionary<string, object> { ["x"] = 3L };
            _runner.Prepare();
            var dialogue = new RecordingDialoguePresenter();
            _runner.Context.Dialogue = dialogue;

            CoroutineTestUtil.RunToCompletion(_runner.RunAndNotify());

            Assert.AreEqual("checked", _runner.Ending);
            Assert.AreEqual(1, dialogue.Calls.Count);
        }
    }
}

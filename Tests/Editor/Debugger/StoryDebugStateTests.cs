using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using NovelForge.Runtime.Tests;
using NovelForge.UI;
using NUnit.Framework;
using UnityEngine;

namespace NovelForge.Editor.Tests
{
    public class StoryDebugStateTests
    {
        private const string Story =
            "set n = 1\n" +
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
            _go = new GameObject("Runner");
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
        public void TearDown()
        {
            if (_go != null)
                Object.DestroyImmediate(_go);
        }

        // A domain reload keeps a window's private strings and turns null into "", which would read as a message to show.
        [Test]
        public void TheWindowsCachedStrings_DoNotSurviveADomainReload()
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            foreach (var field in typeof(StoryDebuggerWindow).GetFields(flags))
            {
                if (field.FieldType != typeof(string) || field.IsDefined(typeof(SerializeField), false))
                    continue;
                Assert.IsTrue(field.IsNotSerialized, field.Name);
            }
        }

        [Test]
        public void NoRunner_SaysSo()
        {
            Assert.AreEqual(StoryDebugStatus.NoRunner, StoryDebugState.Capture(null).Status);
        }

        [Test]
        public void ADestroyedRunner_CountsAsNone()
        {
            Object.DestroyImmediate(_go);

            Assert.AreEqual(StoryDebugStatus.NoRunner, StoryDebugState.Capture(_runner).Status);
        }

        [Test]
        public void NotPrepared_HasNoPositionOrVariables()
        {
            StoryDebugState state = StoryDebugState.Capture(_runner);

            Assert.AreEqual(StoryDebugStatus.NotPrepared, state.Status);
            Assert.IsEmpty(state.Stack);
            Assert.IsEmpty(state.Variables);
        }

        [Test]
        public void PreparedNotBegun_WaitsAtTheStart()
        {
            _runner.Prepare();

            StoryDebugState state = StoryDebugState.Capture(_runner);

            Assert.AreEqual(StoryDebugStatus.WaitingForBegin, state.Status);
            Assert.AreEqual(1, state.Position.Line);
            Assert.AreSame(_runner.script, state.Script);
        }

        [Test]
        public void Running_InsideAGosub_ShowsThePlaceAndTheNearestReturnFirst()
        {
            _runner.Prepare();
            NovelScript script = _runner.Playback.Script;
            _runner.Context.Variables.Set("n", 4);
            _runner.Playback.RestoreSnapshot(new PlaybackSnapshot
            {
                PointerIndex = script.Labels["sub"] + 1,
                CallStack = new[] { script.Labels["sub"], 2 },
            });
            _runner.Begin();

            StoryDebugState state = StoryDebugState.Capture(_runner);

            Assert.AreEqual(StoryDebugStatus.Running, state.Status);
            Assert.AreEqual("sub", state.Position.Label);
            Assert.AreEqual(1, state.Position.Offset);
            Assert.AreEqual(6, state.Position.Line);
            CollectionAssert.AreEqual(new[] { 5, 3 }, state.Stack.Select(p => p.Line));
            Assert.AreEqual("sub", state.Stack[0].Label);
            Assert.AreEqual(4, state.Variables["n"]);
        }

        [Test]
        public void Finished_HasTheEndingAndNoLine()
        {
            _runner.Prepare();
            _runner.Context.Dialogue = new RecordingDialoguePresenter();
            CoroutineTestUtil.RunToCompletion(_runner.RunAndNotify());

            StoryDebugState state = StoryDebugState.Capture(_runner);

            Assert.AreEqual(StoryDebugStatus.Finished, state.Status);
            Assert.AreEqual("good", state.Ending);
            Assert.AreEqual(0, state.Position.Line);
        }

        [Test]
        public void Rows_ListKnownNamesThenOthers_MarkingWhatIsNotSet()
        {
            var known = new[] { ("a", typeof(int)), ("b", typeof(bool)) };
            var values = new Dictionary<string, object> { ["z"] = "text", ["b"] = true, ["c"] = 1.5f };

            var rows = VariableTableGUI.Rows(known, values);

            CollectionAssert.AreEqual(new[] { "a", "b", "c", "z" }, rows.Select(r => r.Name));
            Assert.IsFalse(rows[0].IsSet);
            Assert.AreEqual(typeof(int), rows[0].Type);
            Assert.IsTrue(rows[1].IsSet);
            Assert.AreEqual(true, rows[1].Value);
            Assert.AreEqual(typeof(string), rows[3].Type);
        }

        [Test]
        public void Rows_ShowNumbersFromJsonAsNumbers()
        {
            var values = new Dictionary<string, object> { ["l"] = 3L, ["d"] = 1.5d };

            var rows = VariableTableGUI.Rows(new (string, System.Type)[0], values);

            Assert.AreEqual(1.5f, rows[0].Value);
            Assert.AreEqual(typeof(float), rows[0].Type);
            Assert.AreEqual(3, rows[1].Value);
            Assert.AreEqual(typeof(int), rows[1].Type);
        }

        [Test]
        public void Rows_ALongTooBigForAnInt_IsClamped()
        {
            var rows = VariableTableGUI.Rows(new (string, System.Type)[0], new Dictionary<string, object> { ["l"] = long.MaxValue });

            Assert.AreEqual(int.MaxValue, rows[0].Value);
        }

        [TestCase("flag", "true", true)]
        [TestCase("n", "3", 3)]
        [TestCase("s", "\"a b\"", "a b")]
        public void TryParseNew_AcceptsANameAndALiteral(string name, string literal, object expected)
        {
            Assert.IsTrue(VariableTableGUI.TryParseNew(name, literal, out object value, out string error), error);
            Assert.AreEqual(expected, value);
        }

        [TestCase("", "1")]
        [TestCase("two words", "1")]
        [TestCase("n = 1", "1")]
        [TestCase(" n", "1")]
        [TestCase("n ", "1")]
        [TestCase("n", "abc")]
        [TestCase("n", "")]
        public void TryParseNew_RejectsWithAMessage(string name, string literal)
        {
            Assert.IsFalse(VariableTableGUI.TryParseNew(name, literal, out _, out string error));
            Assert.IsNotEmpty(error);
        }
    }
}

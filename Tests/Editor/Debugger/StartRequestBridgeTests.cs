using System.Collections.Generic;
using System.Text.RegularExpressions;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Editor.Tests
{
    public class StartRequestBridgeTests
    {
        private const string Story =
            "bg room\n" +
            "set n = 1\n" +
            "gosub sub\n" +
            "end good\n" +
            "label sub\n" +
            "> inside\n" +
            "return\n" +
            "label lost\n" +
            "> never\n" +
            "end bad\n";

        private const string Folder = "Assets/Temp_StartRequestBridgeTests";
        private const string Path = Folder + "/story.nfscript";

        private NovelScriptAsset _asset;

        [SetUp]
        public void SetUp()
        {
            System.IO.Directory.CreateDirectory(Folder);
            System.IO.File.WriteAllText(Path, Story);
            AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceSynchronousImport);
            _asset = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(Path);
        }

        [TearDown]
        public void TearDown()
        {
            StartRequestBridge.Take();
            AssetDatabase.DeleteAsset(Folder);
        }

        [Test]
        public void Build_TakesPositionStackVariablesAndSceneFromThePath()
        {
            StoryStartRequest request = StartRequestBridge.Build(_asset, "sub", null, out string warning);

            Assert.IsNull(warning);
            Assert.AreSame(_asset, request.Script);
            Assert.AreEqual("sub", request.Position.Label);
            Assert.AreEqual(0, request.Position.Offset);
            Assert.AreEqual(1, request.CallStack.Length);
            Assert.AreEqual(1, request.Variables["n"]);
            Assert.AreEqual("room", request.Scene.Background);
        }

        [Test]
        public void Build_SaysHowManyChoicesLeadThere()
        {
            StartRequestBridge.Build(_asset, "sub", null, out _, out int? reached);
            Assert.AreEqual(0, reached);

            StartRequestBridge.Build(_asset, "lost", null, out _, out int? unreachable);
            Assert.IsNull(unreachable);
        }

        [TestCase(0, "Reached with no choices on the way.")]
        [TestCase(1, "Reached after 1 choice.")]
        [TestCase(3, "Reached after 3 choices.")]
        public void PathText_ReadsLikeASentence(int choices, string expected)
        {
            Assert.AreEqual(expected, StoryDebuggerWindow.PathText(choices));
        }

        [Test]
        public void Build_OverridesSitOnTopOfThePath()
        {
            var overrides = new Dictionary<string, object> { ["n"] = 9, ["extra"] = true };

            StoryStartRequest request = StartRequestBridge.Build(_asset, "sub", overrides, out _);

            Assert.AreEqual(9, request.Variables["n"]);
            Assert.AreEqual(true, request.Variables["extra"]);
        }

        [Test]
        public void Build_AnUnreachableLabel_StartsEmptyWithAWarning()
        {
            var overrides = new Dictionary<string, object> { ["n"] = 9 };

            StoryStartRequest request = StartRequestBridge.Build(_asset, "lost", overrides, out string warning);

            Assert.That(warning, Does.Contain("lost"));
            Assert.AreEqual("lost", request.Position.Label);
            Assert.IsEmpty(request.CallStack);
            Assert.IsNull(request.Scene.Background);
            Assert.AreEqual(9, request.Variables["n"]);
        }

        [Test]
        public void Build_AScriptThatDoesNotCompile_GivesNullAndTheReason()
        {
            var bad = ScriptableObject.CreateInstance<NovelScriptAsset>();
            bad.Source = "jump nowhere\n";

            Assert.IsNull(StartRequestBridge.Build(bad, "x", null, out string warning));
            Assert.That(warning, Does.Contain("nowhere"));
        }

        [Test]
        public void StoreAndTake_RoundTripEverything()
        {
            var request = new StoryStartRequest
            {
                Script = _asset,
                Position = new ScriptPosition { Label = "sub", Offset = 2 },
                CallStack = new[] { new ScriptPosition { Label = null, Offset = 3 } },
                Variables = new Dictionary<string, object> { ["n"] = 4, ["f"] = 1.5f, ["b"] = true, ["s"] = "text" },
                Scene = new SceneState { Background = "room", Music = "rain" },
            };
            request.Scene.Actors["left"] = new ActorState { CharacterId = "alice", Emotion = "sad" };

            StartRequestBridge.Store(request);
            StoryStartRequest back = StartRequestBridge.Take();

            Assert.AreSame(_asset, back.Script);
            Assert.AreEqual("sub", back.Position.Label);
            Assert.AreEqual(2, back.Position.Offset);
            Assert.IsNull(back.CallStack[0].Label);
            Assert.AreEqual(3, back.CallStack[0].Offset);
            Assert.AreEqual(4L, System.Convert.ToInt64(back.Variables["n"]));
            Assert.AreEqual(1.5f, System.Convert.ToSingle(back.Variables["f"]));
            Assert.AreEqual(true, back.Variables["b"]);
            Assert.AreEqual("text", back.Variables["s"]);
            Assert.AreEqual("room", back.Scene.Background);
            Assert.AreEqual("alice", back.Scene.Actors["left"].CharacterId);
        }

        [Test]
        public void Take_ErasesTheRequest()
        {
            StartRequestBridge.Store(StartRequestBridge.Build(_asset, "sub", null, out _));

            Assert.IsNotNull(StartRequestBridge.Take());
            Assert.IsNull(StartRequestBridge.Take());
        }

        [Test]
        public void Take_IgnoresARequestWhosePlayNeverStarted()
        {
            StoryStartRequest request = StartRequestBridge.Build(_asset, "sub", null, out _);
            StartRequestBridge.Store(request, System.DateTime.UtcNow - System.TimeSpan.FromMinutes(5));

            Assert.IsNull(StartRequestBridge.Take());
        }

        [Test]
        public void Overrides_AreKeptPerScript()
        {
            var overrides = new Dictionary<string, object> { ["n"] = 5 };

            StartRequestBridge.SaveOverrides(_asset, overrides);
            var back = StartRequestBridge.LoadOverrides(_asset);
            StartRequestBridge.SaveOverrides(_asset, null);

            Assert.AreEqual(5L, System.Convert.ToInt64(back["n"]));
            Assert.IsEmpty(StartRequestBridge.LoadOverrides(_asset));
        }

        // '|' marks the caret.
        [TestCase("|> one\r\nlabel first\r\n", null)]
        [TestCase("> one|\r\nlabel first\r\n", null)]
        [TestCase("> one\r\n|label first\r\n", "first")]
        [TestCase("> one\r\nlabel first\r\n> t|wo\r\nlabel second\r\n", "first")]
        [TestCase("label first\r\n> two\r\nlabel sec|ond\r\n> three", "second")]
        [TestCase("label first\n> last line|", "first")]
        public void NearestLabelAbove_FollowsTheCaret(string marked, string expected)
        {
            int caret = marked.IndexOf('|');

            Assert.AreEqual(expected, StartRequestBridge.NearestLabelAbove(marked.Remove(caret, 1), caret));
        }

        [Test]
        public void FilterLabels_IgnoresCaseAndKeepsOrder()
        {
            CollectionAssert.AreEqual(new[] { "Late_Scene", "scene2" },
                StoryDebuggerWindow.FilterLabels(new[] { "intro", "Late_Scene", "scene2" }, "SCENE"));
        }

        [Test]
        public void Take_ABrokenStoredRequest_IsNoRequest()
        {
            SessionState.SetString("NovelForge.StartRequest", "{not json");

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("^NovelForge: .*start request"));
            Assert.That(StartRequestBridge.Take(), Is.Null);
        }

        [Test]
        public void Take_AStoredNull_IsNoRequest()
        {
            SessionState.SetString("NovelForge.StartRequest", "null");

            Assert.That(StartRequestBridge.Take(), Is.Null);
        }

        [Test]
        public void Store_AScriptThatIsNoAsset_IsRefused()
        {
            var scriptInMemory = ScriptableObject.CreateInstance<NovelScriptAsset>();
            var request = new StoryStartRequest { Script = scriptInMemory, Position = new ScriptPosition { Label = "sub" } };

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("^NovelForge: .*not an asset"));
            Assert.That(StartRequestBridge.Store(request), Is.False);

            Assert.That(StartRequestBridge.Take(), Is.Null);
            Object.DestroyImmediate(scriptInMemory);
        }

        [Test]
        public void MissingRunnerWarning_FollowsTheOpenScene()
        {
            Assert.That(StartRequestBridge.MissingRunnerWarning(), Is.Not.Null.And.Contain("NovelRunner"));

            var go = new GameObject("Runner");
            go.AddComponent<NovelForge.UI.NovelRunner>();
            go.SetActive(false);
            try
            {
                Assert.That(StartRequestBridge.MissingRunnerWarning(), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}

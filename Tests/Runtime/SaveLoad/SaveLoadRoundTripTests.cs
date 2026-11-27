using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class SaveLoadRoundTripTests
    {
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeRoundTripTests_" + System.Guid.NewGuid());
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }

        private const string Source = @"
label start
  set score = 0
  gosub greet
  set score += 1
  Alice: Conversation continues.
  end done

label greet
  Alice: Hello!
  set score += 1
  return
";

        [Test]
        public void CreateSnapshot_ThroughRealJsonSaveStorage_RestoresAndFinishesCorrectly()
        {
            var storage = new JsonSaveStorage(_directory);
            var script = new ScriptCompiler().Compile(Source);

            // Run partway (through the mid-gosub dialogue line), same technique as
            // the in-memory integration test in Tasks 5.
            var firstHalfDialogue = new RecordingDialoguePresenter();
            var firstHalfContext = new StoryContext { Dialogue = firstHalfDialogue };
            var firstHalfController = new PlaybackController(script, firstHalfContext);
            IEnumerator routine = firstHalfController.RunAll();
            int guard = 0;
            while (firstHalfDialogue.Calls.Count == 0)
            {
                if (++guard > 100)
                    Assert.Fail("Script never reached a dialogue line — has Source changed?");
                routine.MoveNext();
                if (routine.Current is IEnumerator nested)
                    CoroutineTestUtil.RunToCompletion(nested);
            }

            // Save: build a real SaveData from the live snapshot and write it through
            // JsonSaveStorage — this is the production usage pattern nothing else tests.
            var snapshot = firstHalfController.CreateSnapshot();
            var saveData = new SaveData
            {
                ScriptId = "test-script",
                Position = script.ToPosition(snapshot.PointerIndex),
                CallStack = new List<CallFrameSave>(),
                Variables = new Dictionary<string, object>(firstHalfContext.Variables.Export()),
            };
            for (int i = 0; i < snapshot.CallStack.Length; i++)
            {
                saveData.CallStack.Add(new CallFrameSave
                {
                    Position = script.ToPosition(snapshot.CallStack[i]),
                    Variables = snapshot.CallFrames == null
                        ? new Dictionary<string, object>()
                        : new Dictionary<string, object>(snapshot.CallFrames[i].Variables),
                    Depth = snapshot.CallFrames == null ? 0 : snapshot.CallFrames[i].Depth,
                });
            }
            storage.Save("slot1", saveData);

            // Load: read it back through JsonSaveStorage into a brand-new controller/context.
            var result = storage.Load("slot1");
            Assert.AreEqual(SaveLoadStatus.Success, result.Status);

            var secondHalfDialogue = new RecordingDialoguePresenter();
            var secondHalfContext = new StoryContext { Dialogue = secondHalfDialogue };
            secondHalfContext.Variables.Import(result.Data.Variables);
            var secondHalfController = new PlaybackController(script, secondHalfContext);
            Assert.IsTrue(script.TryResolve(result.Data.Position, out int pointerIndex));
            int[] callStack = new int[result.Data.CallStack.Count];
            var callFrames = new CallFrameSnapshot[result.Data.CallStack.Count];
            for (int i = 0; i < callStack.Length; i++)
            {
                Assert.IsTrue(script.TryResolve(result.Data.CallStack[i].Position, out callStack[i]));
                callFrames[i] = new CallFrameSnapshot
                {
                    Depth = result.Data.CallStack[i].Depth,
                    Variables = result.Data.CallStack[i].Variables,
                };
            }
            secondHalfController.RestoreSnapshot(new PlaybackSnapshot
            {
                PointerIndex = pointerIndex,
                CallStack = callStack,
                CallFrames = callFrames,
            });

            CoroutineTestUtil.RunToCompletion(secondHalfController.RunAll());

            CollectionAssert.AreEqual(new[] { "Hello!" }, firstHalfDialogue.Calls.ConvertAll(c => c.text));
            CollectionAssert.AreEqual(new[] { "Conversation continues." }, secondHalfDialogue.Calls.ConvertAll(c => c.text));
            Assert.AreEqual(2, secondHalfContext.Variables.GetInt("score"));
            Assert.IsTrue(secondHalfController.IsFinished);
        }
    }
}

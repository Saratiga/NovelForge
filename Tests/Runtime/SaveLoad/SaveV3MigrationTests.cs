using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    // Task 10: save schema v3. Typed values (double/List<object>/Dictionary<string,object>) and
    // per-gosub call frames (locals + scope depth) must survive a JSON round-trip, and a v2 save
    // must load through the migration with its numbers normalized.
    public class SaveV3MigrationTests
    {
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeSaveV3Tests_" + Guid.NewGuid());
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }

        [Test]
        public void Load_V2Variables_NormalizesNumbersToDouble()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(Path.Combine(_directory, "slot.json"),
                "{\"SchemaVersion\":2,\"ScriptId\":\"story\"," +
                "\"Position\":{\"Label\":\"start\",\"Offset\":2}," +
                "\"CallStack\":[{\"Label\":\"start\",\"Offset\":1}]," +
                "\"Variables\":{" +
                "\"x\":5,\"ratio\":1.5,\"flag\":true,\"name\":\"a\"," +
                "\"items\":[1,2],\"map\":{\"k\":3}}}");

            SaveLoadResult result = new JsonSaveStorage(_directory).Load("slot");

            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Success));
            // Read as the current version from now on, so a re-save keeps the migrated shape.
            Assert.That(result.Data.SchemaVersion, Is.EqualTo(JsonSaveStorage.CurrentSchemaVersion));
            Assert.That(result.Data.Variables["x"], Is.InstanceOf<double>());
            Assert.That(result.Data.Variables["x"], Is.EqualTo(5d));
            Assert.That(result.Data.Variables["ratio"], Is.EqualTo(1.5d));
            Assert.That(result.Data.Variables["flag"], Is.EqualTo(true));
            Assert.That(result.Data.Variables["name"], Is.EqualTo("a"));
            Assert.That(result.Data.Variables["items"], Is.InstanceOf<List<object>>());
            Assert.That(((List<object>)result.Data.Variables["items"])[0], Is.EqualTo(1d));
            Assert.That(result.Data.Variables["map"], Is.InstanceOf<Dictionary<string, object>>());
            Assert.That(((Dictionary<string, object>)result.Data.Variables["map"])["k"], Is.EqualTo(3d));
            // The old flat call stack becomes frames, one per position, still resolvable.
            Assert.That(result.Data.CallStack, Has.Count.EqualTo(1));
            Assert.That(result.Data.CallStack[0].Position.Label, Is.EqualTo("start"));
            Assert.That(result.Data.CallStack[0].Position.Offset, Is.EqualTo(1));
            Assert.That(result.Data.CallStack[0].Variables, Is.Empty);
            Assert.That(result.Data.CallStack[0].Depth, Is.EqualTo(0));
        }

        [Test]
        public void RoundTrip_ListAndMap_InVariables()
        {
            var storage = new JsonSaveStorage(_directory);
            var data = new SaveData
            {
                ScriptId = "story",
                Position = new ScriptPosition { Label = "start", Offset = 0 },
                Variables = new Dictionary<string, object>
                {
                    ["list"] = new List<object> { 1d, "two", true, new Dictionary<string, object> { ["k"] = 2d } },
                    ["map"] = new Dictionary<string, object> { ["nested"] = new List<object> { 3d } },
                    ["n"] = 7d,
                },
            };

            Assert.That(storage.Save("slot", data), Is.True);
            SaveLoadResult result = storage.Load("slot");

            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Success));
            Assert.That(result.Data.Variables["n"], Is.InstanceOf<double>());
            Assert.That(result.Data.Variables["n"], Is.EqualTo(7d));
            Assert.That(result.Data.Variables["list"], Is.InstanceOf<List<object>>());
            var list = (List<object>)result.Data.Variables["list"];
            Assert.That(list[0], Is.EqualTo(1d));
            Assert.That(list[1], Is.EqualTo("two"));
            Assert.That(list[2], Is.EqualTo(true));
            Assert.That(list[3], Is.InstanceOf<Dictionary<string, object>>());
            Assert.That(((Dictionary<string, object>)list[3])["k"], Is.EqualTo(2d));

            Assert.That(result.Data.Variables["map"], Is.InstanceOf<Dictionary<string, object>>());
            var map = (Dictionary<string, object>)result.Data.Variables["map"];
            Assert.That(map["nested"], Is.InstanceOf<List<object>>());
            Assert.That(((List<object>)map["nested"])[0], Is.EqualTo(3d));
        }

        private const string GosubSource =
            "label start\n" +
            "set seen = 0\n" +
            "gosub helper(5)\n" +
            "set after = \"yes\"\n" +
            "jump done\n" +
            "label helper\n" +
            "params n\n" +
            "local l\n" +
            "set l = n + 1\n" +
            "Alice: inside\n" +
            "set seen = l\n" +
            "return\n" +
            "label done\n";

        [Test]
        public void Gosub_Locals_SurviveSaveLoad()
        {
            NovelScript script = new ScriptCompiler().Compile(GosubSource);
            var storage = new JsonSaveStorage(_directory);

            // Run to the dialogue inside the gosub, where the call frame holds n and l.
            var firstHalfDialogue = new RecordingDialoguePresenter();
            var firstHalfContext = new StoryContext { Dialogue = firstHalfDialogue };
            var firstHalfPlayback = new PlaybackController(script, firstHalfContext);
            IEnumerator routine = firstHalfPlayback.RunAll();
            int guard = 0;
            while (firstHalfDialogue.Calls.Count == 0)
            {
                if (++guard > 100)
                    Assert.Fail("Script never reached a dialogue line — has GosubSource changed?");
                routine.MoveNext();
                if (routine.Current is IEnumerator nested)
                    CoroutineTestUtil.RunToCompletion(nested);
            }
            Assert.That(firstHalfContext.Scopes.Frames, Has.Count.EqualTo(1));
            Assert.That(new SaveLoadController(firstHalfPlayback, firstHalfContext, "story", storage).SaveTo("slot"),
                Is.True);

            // Load into a brand-new context and playback, as the game does.
            var secondHalfDialogue = new RecordingDialoguePresenter();
            var secondHalfContext = new StoryContext { Dialogue = secondHalfDialogue };
            var secondHalfPlayback = new PlaybackController(new ScriptCompiler().Compile(GosubSource), secondHalfContext);
            SaveLoadResult result = new SaveLoadController(secondHalfPlayback, secondHalfContext, "story", storage)
                .LoadInto("slot");

            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Success));
            CoroutineTestUtil.RunToCompletion(secondHalfPlayback.RunAll());

            // l and n came back with the frame: 'set seen = l' computed 6 instead of failing.
            Assert.That(secondHalfContext.Variables.GetNumber("seen"), Is.EqualTo(6d));
            // 'return' popped the restored frame and its depth marker, and resumed the caller.
            Assert.That(secondHalfContext.Scopes.Frames, Is.Empty);
            Assert.That(secondHalfContext.GosubFrameDepths, Is.Empty);
            Assert.That(secondHalfContext.Variables.GetString("after"), Is.EqualTo("yes"));
            Assert.That(secondHalfPlayback.IsFinished, Is.True);
        }
    }
}

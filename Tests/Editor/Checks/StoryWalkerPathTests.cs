using NovelForge.Runtime;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class StoryWalkerPathTests
    {
        private static NovelScript Compile(string source) => new ScriptCompiler().Compile(source);

        [Test]
        public void StraightPath_CarriesVariablesAndPointsAtTheLabel()
        {
            var script = Compile("set n = 3\n> one\nlabel target\n> two\nend good\n");

            StoryPath path = StoryWalker.FindPath(script, "target");

            Assert.AreEqual(script.Labels["target"], path.Snapshot.PointerIndex);
            Assert.AreEqual(3, path.Variables["n"]);
            Assert.AreEqual(0, path.ChoicesTaken);
        }

        [Test]
        public void ThroughAChoice_TakesTheBranchThatLeadsThere()
        {
            var script = Compile("choice\n\"First\" -> a\n\"Second\" -> b\nlabel a\nend one\nlabel b\nset picked = true\njump target\nlabel target\n> hi\nend two\n");

            StoryPath path = StoryWalker.FindPath(script, "target");

            Assert.AreEqual(1, path.ChoicesTaken);
            Assert.AreEqual(true, path.Variables["picked"]);
        }

        [Test]
        public void InsideAGosub_TheStackHoldsTheReturn()
        {
            var script = Compile("gosub sub\n> after\nend good\nlabel sub\n> inside\nreturn\n");

            StoryPath path = StoryWalker.FindPath(script, "sub");

            CollectionAssert.AreEqual(new[] { 1 }, path.Snapshot.CallStack);
        }

        [Test]
        public void TheSceneOnTheWayIsKept()
        {
            var script = Compile("bg room\nmusic rain\nalice: hi #happy left\nlabel target\n> two\nend good\n");

            StoryPath path = StoryWalker.FindPath(script, "target");

            Assert.AreEqual("room", path.Scene.Background);
            Assert.AreEqual("rain", path.Scene.Music);
            Assert.AreEqual("alice", path.Scene.Actors["alice"].CharacterId);
        }

        [Test]
        public void TheSceneBeforeAChoiceIsKeptAfterIt()
        {
            var script = Compile("bg room\nmusic rain\nalice: hi #happy left\nchoice\n\"Go\" -> target\nlabel target\nbg street\nlabel later\n> two\nend good\n");

            StoryPath path = StoryWalker.FindPath(script, "target");
            Assert.AreEqual("room", path.Scene.Background);
            Assert.AreEqual("rain", path.Scene.Music);
            Assert.AreEqual("alice", path.Scene.Actors["alice"].CharacterId);

            Assert.AreEqual("street", StoryWalker.FindPath(script, "later").Scene.Background);
        }

        [Test]
        public void TheSceneSurvivesTwoChoices()
        {
            var script = Compile("bg room\nchoice\n\"A\" -> a\nlabel a\nchoice\n\"B\" -> b\nlabel b\n> x\nend good\n");

            StoryPath path = StoryWalker.FindPath(script, "b");

            Assert.AreEqual(2, path.ChoicesTaken);
            Assert.AreEqual("room", path.Scene.Background);
        }

        [Test]
        public void UnreachableLabel_GivesNull()
        {
            var script = Compile("> one\nend good\nlabel lost\n> two\nend bad\n");

            Assert.IsNull(StoryWalker.FindPath(script, "lost"));
        }

        [Test]
        public void MissingLabel_GivesNull()
        {
            Assert.IsNull(StoryWalker.FindPath(Compile("> one\nend good\n"), "nope"));
        }

        [Test]
        public void LabelWithoutCommands_GivesNull()
        {
            Assert.IsNull(StoryWalker.FindPath(Compile("> one\nlabel last\n"), "last"));
        }

        [Test]
        public void FirstLabelAtCommandZero_WithCrlf_NeedsNoChoices()
        {
            var script = Compile("label first\r\n> one\r\nend good\r\n");

            StoryPath path = StoryWalker.FindPath(script, "first");

            Assert.AreEqual(0, path.Snapshot.PointerIndex);
            Assert.AreEqual(0, path.ChoicesTaken);
        }
    }
}

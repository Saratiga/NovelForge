using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class LocalizationTableTests
    {
        [Test]
        public void FromJson_ThenTryGetText_ReturnsMatchingEntry()
        {
            var table = LocalizationTable.FromJson("{\"greet_1\": \"Привет!\"}");

            Assert.IsTrue(table.TryGetText("greet_1", out string text));
            Assert.AreEqual("Привет!", text);
        }

        [Test]
        public void TryGetText_MissingId_ReturnsFalse()
        {
            var table = LocalizationTable.FromJson("{\"greet_1\": \"Привет!\"}");

            Assert.IsFalse(table.TryGetText("missing_id", out string text));
            Assert.IsNull(text);
        }

        [Test]
        public void WarnMissingOnce_WarnsOncePerKey()
        {
            var table = LocalizationTable.FromJson("{}");
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("NovelForge: .*'a'"));
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("NovelForge: .*'b'"));

            table.WarnMissingOnce("a");
            table.WarnMissingOnce("a");
            table.WarnMissingOnce("b");

            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void SayLine_TwiceWithAMissingId_WarnsOnce()
        {
            var script = new ScriptCompiler().Compile("> Hello @line1\n> Hello again @line2\n");
            var dialogue = new RecordingDialoguePresenter();
            var table = LocalizationTable.FromJson("{}");
            var context = new StoryContext { Dialogue = dialogue, Localization = table };
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("line1"));

            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(context, new StoryPointer()));
            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(context, new StoryPointer()));

            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
            Assert.That(dialogue.Calls.Count, Is.EqualTo(2));
        }

        [Test]
        public void FromJson_Null_ReturnsEmptyTable()
        {
            var table = LocalizationTable.FromJson(null);

            Assert.IsFalse(table.TryGetText("anything", out _));
        }

        [Test]
        public void FromJson_EmptyString_ReturnsEmptyTable()
        {
            var table = LocalizationTable.FromJson(string.Empty);

            Assert.IsFalse(table.TryGetText("anything", out _));
        }
    }
}

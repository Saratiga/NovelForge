using System.Collections.Generic;
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class ScriptCompilerCoreTests
    {
        private static NovelScript Compile(string source) => new ScriptCompiler().Compile(source);

        [Test]
        public void Label_RecordsCommandIndexWithoutEmittingACommand()
        {
            var script = Compile("label start\njump start\n");

            Assert.AreEqual(1, script.Commands.Count);
            Assert.AreEqual(0, script.Labels["start"]);
        }

        [Test]
        public void Jump_ResolvesForwardLabelReference()
        {
            var script = Compile("jump later\nlabel later\nend done\n");

            Assert.IsInstanceOf<JumpCommand>(script.Commands[0]);
            var jump = script.Commands[0] as JumpCommand;
            Assert.AreEqual(1, jump.TargetIndex);
        }

        [Test]
        public void Jump_ToUndefinedLabel_Throws()
        {
            var ex = Assert.Throws<ParseException>(() => Compile("jump nowhere\n"));
            StringAssert.Contains("nowhere", ex.Message);
        }

        [Test]
        public void Gosub_ResolvesToLabelIndex()
        {
            var script = Compile("gosub common\nlabel common\nreturn\n");

            Assert.IsInstanceOf<GosubCommand>(script.Commands[0]);
            var gosub = script.Commands[0] as GosubCommand;
            Assert.AreEqual(1, gosub.TargetIndex);
        }

        [Test]
        public void Set_ParsesAssignAddSubtractAndLiteralTypes()
        {
            var script = Compile("set relationship = 3\nset relationship += 1\nset relationship -= 2\nset metAlice = true\nset playerName = \"Kai\"\n");

            Assert.AreEqual(5, script.Commands.Count);
            Assert.IsInstanceOf<SetVariableCommand>(script.Commands[0]);
        }

        [Test]
        public void DialogueLine_ParsesCharacterTextEmotionAndPosition()
        {
            var script = Compile("Alice: Привет! #happy left\n");

            Assert.IsInstanceOf<SayLineCommand>(script.Commands[0]);
            var say = script.Commands[0] as SayLineCommand;
            var context = new StoryContext
            {
                Dialogue = new RecordingDialoguePresenter(),
                Actors = new RecordingActorPresenter(),
            };
            CoroutineTestUtil.RunToCompletion(say.Execute(context, new StoryPointer()));
            var recorded = ((RecordingDialoguePresenter)context.Dialogue).Calls[0];

            Assert.AreEqual("Alice", recorded.characterId);
            Assert.AreEqual("Привет!", recorded.text);
            Assert.AreEqual("happy", say.Emotion);
            Assert.AreEqual(0.22f, context.Scene.Actors["Alice"].X, 0.0001f);
        }

        [Test]
        public void DialogueLine_WithoutTags_LeavesEmotionAndPositionNull()
        {
            var script = Compile("Alice: Как дела?\n");

            Assert.IsInstanceOf<SayLineCommand>(script.Commands[0]);
            var say = script.Commands[0] as SayLineCommand;
            var context = new StoryContext { Dialogue = new RecordingDialoguePresenter() };
            CoroutineTestUtil.RunToCompletion(say.Execute(context, new StoryPointer()));
            var recorded = ((RecordingDialoguePresenter)context.Dialogue).Calls[0];

            Assert.AreEqual("Как дела?", recorded.text);
            Assert.IsNull(say.Emotion);
            CollectionAssert.IsEmpty(context.Scene.Actors);
        }

        [Test]
        public void GenericCommand_bg_CompilesToShowBackgroundCommand()
        {
            var script = Compile("bg park_day\n");
            Assert.IsInstanceOf<ShowBackgroundCommand>(script.Commands[0]);
        }

        [Test]
        public void Hide_WithPosition_CompilesToHideActorCommandForThatPosition()
        {
            var script = Compile("hide left\n");

            var hide = script.Commands[0] as HideActorCommand;
            Assert.IsNotNull(hide);
            Assert.AreEqual("left", hide.Target);
            Assert.IsFalse(hide.HidesAll);
        }

        [Test]
        public void Hide_All_CompilesToHideActorCommandThatHidesAll()
        {
            var script = Compile("hide all\n");

            var hide = script.Commands[0] as HideActorCommand;
            Assert.IsNotNull(hide);
            Assert.IsTrue(hide.HidesAll);
        }

        [Test]
        public void Hide_WithoutArgument_Throws()
        {
            var ex = Assert.Throws<ParseException>(() => Compile("label a\nhide\n"));
            Assert.AreEqual(2, ex.LineNumber);
        }

        [Test]
        public void GenericCommand_Unknown_Throws()
        {
            var ex = Assert.Throws<ParseException>(() => Compile("frobnicate foo\n"));
            StringAssert.Contains("frobnicate", ex.Message);
        }

        [Test]
        public void CommentLine_AttachesToFollowingCommand()
        {
            var script = Compile("// remember this\njump self\nlabel self\n");
            Assert.AreEqual("remember this", script.Commands[0].SourceComment);
        }

        [Test]
        public void BlankLinesAndComments_AreSkippedBetweenStatements()
        {
            var script = Compile("label a\n\n// a comment\n\njump a\n");
            Assert.AreEqual(1, script.Commands.Count);
        }

        [Test]
        public void GenericCommand_wait_WithMalformedArgument_ThrowsParseExceptionWithLineNumber()
        {
            var ex = Assert.Throws<ParseException>(() => Compile("wait abc\n"));
            Assert.AreEqual(1, ex.LineNumber);
        }

        [Test]
        public void Narration_CompilesToSayLineWithoutCharacterEmotionOrPosition()
        {
            var script = Compile("> Дождь шёл третьи сутки.\n");

            var say = script.Commands[0] as SayLineCommand;
            Assert.IsNotNull(say);
            Assert.IsNull(say.CharacterId);
            Assert.IsNull(say.Emotion);
        }

        [Test]
        public void Narration_KeepsHashWordsAndTrailingPositionWordsAsText()
        {
            var script = Compile("> Room #3 was on the left\n");
            var dialogue = new RecordingDialoguePresenter();

            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(new StoryContext { Dialogue = dialogue }, new StoryPointer()));

            Assert.AreEqual(((string)null, "Room #3 was on the left", false), dialogue.Calls[0]);
        }

        [Test]
        public void Narration_WithExplicitIdTag_UsesThatIdForTranslationLookup()
        {
            var script = Compile("> Rain. @rain_intro\n");
            var dialogue = new RecordingDialoguePresenter();
            var context = new StoryContext { Dialogue = dialogue, Localization = LocalizationTable.FromJson("{\"rain_intro\": \"Дождь.\"}") };

            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(context, new StoryPointer()));

            Assert.AreEqual("Дождь.", dialogue.Calls[0].text);
        }

        [Test]
        public void ParseDialogueRest_StripsTransformTags()
        {
            var (text, emotion, placement, id) = ScriptCompiler.ParseDialogueRest("Hi there #happy @l1 at 0.3 scale 2");

            Assert.AreEqual("Hi there", text);
            Assert.AreEqual("happy", emotion);
            Assert.AreEqual("l1", id);
            Assert.AreEqual(0.3f, placement.X.Value, 0.0001f);
            Assert.AreEqual(2f, placement.Scale.Value, 0.0001f);
        }

        [Test]
        public void ParseDialogueRest_StripsLeadingDotAndExponentTags()
        {
            var (text, _, placement, _) = ScriptCompiler.ParseDialogueRest("Hi at .5 y 1e1");

            Assert.AreEqual("Hi", text);
            Assert.AreEqual(0.5f, placement.X.Value, 0.0001f);
            Assert.AreEqual(10f, placement.Y.Value, 0.0001f);
        }

        [Test]
        public void Narration_WithoutText_Throws()
        {
            var ex = Assert.Throws<ParseException>(() => Compile("label a\n>   \n"));
            Assert.AreEqual(2, ex.LineNumber);
        }
    }
}

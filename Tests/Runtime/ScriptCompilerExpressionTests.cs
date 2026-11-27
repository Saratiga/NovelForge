using NUnit.Framework;
using NovelForge.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class ScriptCompilerExpressionTests
    {
        private static NovelScript Compile(string source) => new ScriptCompiler().Compile(source);

        private static PlaybackController Play(NovelScript script, StoryContext context)
        {
            var controller = new PlaybackController(script, context);
            CoroutineTestUtil.RunToCompletion(controller.RunAll());
            return controller;
        }

        private static string[] DialogueTexts(RecordingDialoguePresenter dialogue) =>
            dialogue.Calls.ConvertAll(c => c.text).ToArray();

        [Test]
        public void Set_FromExpression_CompilesToSetVariable()
        {
            var script = Compile("set x = 1 + 2 * 3");
            Assert.That(script.Commands[0], Is.InstanceOf<SetVariableCommand>());
        }

        [Test]
        public void Set_FromExpression_EvaluatesAtRuntime()
        {
            var dialogue = new RecordingDialoguePresenter();
            Play(Compile("set x = 1 + 2 * 3\nalice: {x}"), new StoryContext { Dialogue = dialogue });

            CollectionAssert.AreEqual(new[] { "7" }, DialogueTexts(dialogue));
        }

        [Test]
        public void ElseIf_CompilesToConditionalChain()
        {
            var script = Compile("if a > 1\nset x = 1\nelseif a < 0\nset x = 2\nendif");
            Assert.That(script.Commands[0], Is.InstanceOf<ConditionalJumpCommand>());
        }

        [Test]
        public void ElseIfElse_RunsOnlyTheMatchingBranch()
        {
            var dialogue = new RecordingDialoguePresenter();
            Play(Compile(
                    "set a = 0\n" +
                    "if a > 1\n" +
                    "alice: first\n" +
                    "elseif a < 0\n" +
                    "alice: second\n" +
                    "else\n" +
                    "alice: third\n" +
                    "endif\n"),
                new StoryContext { Dialogue = dialogue });

            CollectionAssert.AreEqual(new[] { "third" }, DialogueTexts(dialogue));
        }

        [Test]
        public void While_CompilesToWhilePlusBackJump()
        {
            var script = Compile("set i = 0\nwhile i < 3\nset i = i + 1\nendwhile");
            Assert.That(script.Commands[1], Is.InstanceOf<WhileCommand>());
        }

        [Test]
        public void While_RunsBodyUntilConditionIsFalse()
        {
            var dialogue = new RecordingDialoguePresenter();
            Play(Compile("set i = 0\nwhile i < 3\nset i = i + 1\nendwhile\nalice: {i}"), new StoryContext { Dialogue = dialogue });

            CollectionAssert.AreEqual(new[] { "3" }, DialogueTexts(dialogue));
        }

        [Test]
        public void While_BreakAndContinue_ControlTheLoop()
        {
            var dialogue = new RecordingDialoguePresenter();
            Play(Compile(
                    "set i = 0\n" +
                    "while i < 5\n" +
                    "set i = i + 1\n" +
                    "if i == 2\n" +
                    "continue\n" +
                    "endif\n" +
                    "if i == 4\n" +
                    "break\n" +
                    "endif\n" +
                    "set last = i\n" +
                    "endwhile\n" +
                    "alice: {last}\n"),
                new StoryContext { Dialogue = dialogue });

            CollectionAssert.AreEqual(new[] { "3" }, DialogueTexts(dialogue));
        }

        [Test]
        public void For_IteratesTheList()
        {
            var dialogue = new RecordingDialoguePresenter();
            Play(Compile("set total = 0\nfor x in [1, 2, 3]\nset total = total + x\nendfor\nalice: {total}"),
                new StoryContext { Dialogue = dialogue });

            CollectionAssert.AreEqual(new[] { "6" }, DialogueTexts(dialogue));
        }

        [Test]
        public void For_Break_StopsIterating()
        {
            var dialogue = new RecordingDialoguePresenter();
            Play(Compile(
                    "for x in [1, 2, 3]\n" +
                    "if x == 2\n" +
                    "break\n" +
                    "endif\n" +
                    "set last = x\n" +
                    "endfor\n" +
                    "alice: {last}\n"),
                new StoryContext { Dialogue = dialogue });

            CollectionAssert.AreEqual(new[] { "1" }, DialogueTexts(dialogue));
        }

        [Test]
        public void For_EmitsPopScopeAfterTheLoop()
        {
            var script = Compile("for x in [1]\nendfor");

            Assert.That(script.Commands[0], Is.InstanceOf<ForEachCommand>());
            Assert.That(script.Commands[2], Is.InstanceOf<PopScopeCommand>());
        }

        [Test]
        public void While_DoesNotEmitPopScope()
        {
            var script = Compile("while false\nendwhile");

            Assert.That(script.Commands, Has.None.InstanceOf<PopScopeCommand>());
        }

        [Test]
        public void For_LoopVariable_DoesNotLeakAfterTheLoop()
        {
            var context = new StoryContext { Dialogue = new RecordingDialoguePresenter() };
            Play(Compile("for x in [1, 2]\nset y = x\nendfor"), context);

            Assert.That(context.Variables.TryGet("x", out _), Is.False);
        }

        [Test]
        public void For_LoopVariable_DoesNotClobberASameNamedGlobal()
        {
            var dialogue = new RecordingDialoguePresenter();
            var context = new StoryContext { Dialogue = dialogue };
            context.Variables.Set("x", "global");
            Play(Compile("for x in [1, 2]\nset seen = x\nendfor\nalice: {x}"), context);

            CollectionAssert.AreEqual(new[] { "global" }, DialogueTexts(dialogue));
            Assert.That(context.Variables.TryGet("x", out object value), Is.True);
            Assert.That(value, Is.EqualTo("global"));
        }

        [Test]
        public void For_Break_AlsoRemovesTheLoopVariable()
        {
            var context = new StoryContext { Dialogue = new RecordingDialoguePresenter() };
            Play(Compile("for x in [1, 2, 3]\nbreak\nendfor"), context);

            Assert.That(context.Variables.TryGet("x", out _), Is.False);
        }

        // Re-entering the same 'for' after a 'break' (here via the enclosing while) must re-run the
        // init: a fresh frame per pass keeps the loop variable loop-local and no empty frame is popped.
        [Test]
        public void For_Break_InsideAWhile_ReinitializesEachPass()
        {
            var context = new StoryContext { Dialogue = new RecordingDialoguePresenter() };

            Play(Compile(
                "set passes = 0\n" +
                "while passes < 3\n" +
                "set passes = passes + 1\n" +
                "for x in [10, 20]\n" +
                "break\n" +
                "endfor\n" +
                "endwhile\n"), context);

            Assert.That(context.Variables.TryGet("x", out _), Is.False);
            Assert.That(context.Variables.TryGet("passes", out object passes), Is.True);
            Assert.That(passes, Is.EqualTo(3.0));
            Assert.That(context.Scopes.Frames, Is.Empty);
        }

        [Test]
        public void Interpolation_RunsAtRuntime()
        {
            var dialogue = new RecordingDialoguePresenter();
            Play(Compile("set name = \"Bob\"\nalice: Hi {name}!"), new StoryContext { Dialogue = dialogue });

            CollectionAssert.AreEqual(new[] { "Hi Bob!" }, DialogueTexts(dialogue));
        }

        [Test]
        public void Choice_If_HidesFalseOption()
        {
            var choices = new RecordingChoicePresenter();
            Play(Compile("set flag = false\nchoice\n\"Hidden\" if flag -> a\n\"Shown\" -> a\nlabel a\nend e"),
                new StoryContext { Choices = choices, Dialogue = new RecordingDialoguePresenter() });

            CollectionAssert.AreEqual(new[] { "Shown" }, choices.Calls[0]);
        }

        [Test]
        public void Choice_AllOptionsHidden_LogsWarningAndContinues()
        {
            var choices = new RecordingChoicePresenter();
            LogAssert.Expect(LogType.Warning,
                "NovelForge: every choice option is hidden by its condition — skipping the choice.");

            PlaybackController controller = Play(
                Compile("set flag = false\nchoice\n\"One\" if flag -> a\n\"Two\" if flag -> a\nlabel a\nend e"),
                new StoryContext { Choices = choices });

            Assert.That(choices.Calls, Is.Empty);
            Assert.That(controller.IsFinished, Is.True);
        }

        [Test]
        public void CallStatement_IsLoweredToCallFunctionCommand()
        {
            var script = Compile("str(42)");
            Assert.That(script.Commands[0], Is.InstanceOf<CallFunctionCommand>());
        }

        [Test]
        public void CallStatement_EvaluatesAndDiscardsTheValue()
        {
            Assert.DoesNotThrow(() => Play(Compile("str(42)"), new StoryContext()));
        }

        [Test]
        public void Set_CompoundOperators_EvaluateTheRightHandSide()
        {
            var dialogue = new RecordingDialoguePresenter();
            Play(Compile("set x = 2\nset x += 3 * 2\nalice: {x}"), new StoryContext { Dialogue = dialogue });

            CollectionAssert.AreEqual(new[] { "8" }, DialogueTexts(dialogue));
        }

        [Test]
        public void Set_ElementAndMemberTargets_WriteIntoCollections()
        {
            var dialogue = new RecordingDialoguePresenter();
            Play(Compile(
                    "set items = [1, 2, 3]\n" +
                    "set items[1] = 9\n" +
                    "set m = {\"a\": 1}\n" +
                    "set m.a = 2\n" +
                    "alice: {items[1]} {m.a}\n"),
                new StoryContext { Dialogue = dialogue });

            CollectionAssert.AreEqual(new[] { "9 2" }, DialogueTexts(dialogue));
        }

        [Test]
        public void RuntimeError_IsLoggedWithTheSourceLine_AndEndsPlayback()
        {
            var dialogue = new RecordingDialoguePresenter();
            LogAssert.Expect(LogType.Error, "NovelForge: runtime error at line 1: Division by zero.");

            PlaybackController controller = Play(Compile("set x = 1 / 0\nalice: never"),
                new StoryContext { Dialogue = dialogue });

            Assert.That(dialogue.Calls, Is.Empty);
            Assert.That(controller.IsFinished, Is.True);
        }

        [Test]
        public void Jump_OutOfForBody_IsAParseError()
        {
            // Ruling 16: a for body is a closed region [ForEachIndex, PopScopeIndex]. A jump that
            // leaves it would skip the PopScopeCommand and leak the loop frame.
            var ex = Assert.Throws<ParseException>(() => Compile(
                "for x in [1, 2]\n" +
                "jump after\n" +
                "endfor\n" +
                "label after\n" +
                "end e\n"));

            Assert.That(ex.LineNumber, Is.EqualTo(2));
            StringAssert.Contains("escapes a 'for' loop", ex.Message);
        }

        [Test]
        public void ChoiceOption_LeavingForBody_IsAParseError()
        {
            var ex = Assert.Throws<ParseException>(() => Compile(
                "for x in [1, 2]\n" +
                "choice\n" +
                "\"Skip\" -> after\n" +
                "endfor\n" +
                "label after\n" +
                "end e\n"));

            Assert.That(ex.LineNumber, Is.EqualTo(3));
            StringAssert.Contains("escapes a 'for' loop", ex.Message);
        }

        [Test]
        public void Jump_IntoForBody_FromOutside_IsAParseError()
        {
            var ex = Assert.Throws<ParseException>(() => Compile(
                "jump inside\n" +
                "for x in [1]\n" +
                "label inside\n" +
                "endfor\n" +
                "end e\n"));

            Assert.That(ex.LineNumber, Is.EqualTo(1));
            StringAssert.Contains("into a 'for' loop", ex.Message);
        }

        [Test]
        public void Gosub_FromForBody_ToOutsideLabel_ReturnsToTheLoop()
        {
            // gosub/return are not restricted by Ruling 16: 'return' resumes at the call site,
            // which is inside the loop, so the frame stays balanced.
            var dialogue = new RecordingDialoguePresenter();
            Play(Compile(
                    "set total = 0\n" +
                    "for x in [1, 2, 3]\n" +
                    "set total = total + x\n" +
                    "gosub bump\n" +
                    "endfor\n" +
                    "alice: {total}\n" +
                    "jump done\n" +
                    "label bump\n" +
                    "set total = total + 100\n" +
                    "return\n" +
                    "label done\n" +
                    "end e\n"),
                new StoryContext { Dialogue = dialogue });

            CollectionAssert.AreEqual(new[] { "306" }, DialogueTexts(dialogue));
        }

        [Test]
        public void For_OnlyBreakAndNaturalExit_StillRuns()
        {
            var dialogue = new RecordingDialoguePresenter();
            Play(Compile(
                    "for x in [1, 2]\n" +
                    "set natural = x\n" +
                    "endfor\n" +
                    "for y in [1, 2, 3]\n" +
                    "if y == 2\n" +
                    "break\n" +
                    "endif\n" +
                    "set stopped = y\n" +
                    "endfor\n" +
                    "alice: {natural} {stopped}\n"),
                new StoryContext { Dialogue = dialogue });

            CollectionAssert.AreEqual(new[] { "2 1" }, DialogueTexts(dialogue));
        }

        [Test]
        public void NonBoolCondition_IsARuntimeError_NotAnException()
        {
            var dialogue = new RecordingDialoguePresenter();
            LogAssert.Expect(LogType.Error, "NovelForge: runtime error at line 2: Expected a bool.");

            PlaybackController controller = Play(Compile("set x = 1\nif x\nalice: never\nendif"),
                new StoryContext { Dialogue = dialogue });

            Assert.That(dialogue.Calls, Is.Empty);
            Assert.That(controller.IsFinished, Is.True);
        }
    }
}

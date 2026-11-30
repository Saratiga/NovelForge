using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class ScriptCompilerLocalizationTests
    {
        private static string[] Ids(string source)
        {
            var ids = new System.Collections.Generic.List<LineIdEntry>();
            new ScriptCompiler().Compile(source, ids);
            return ids.ConvertAll(e => e.Id).ToArray();
        }

        [Test]
        public void SourceTextOf_FindsLinesAndOptions()
        {
            NovelScript script = new ScriptCompiler().Compile("vera: Hello. #sad @hi left\n> Two.\nchoice\n\"Yes\" @yes -> a\n\"No\" -> a\nlabel a\nend e\n");

            Assert.That(script.SourceTextOf("hi"), Is.EqualTo("Hello."));
            Assert.That(script.SourceTextOf("yes"), Is.EqualTo("Yes"));
        }

        [Test]
        public void SourceTextOf_AutomaticId_IsFound()
        {
            NovelScript script = new ScriptCompiler().Compile("label a\n> One\n");

            Assert.That(script.SourceTextOf("a_1"), Is.EqualTo("One"));
        }

        [Test]
        public void SourceTextOf_Unknown_IsNull()
        {
            NovelScript script = new ScriptCompiler().Compile("> One @x\n");

            Assert.That(script.SourceTextOf("nothing"), Is.Null);
            Assert.That(script.SourceTextOf(null), Is.Null);
        }

        [Test]
        public void AutoId_SkipsANumberAnExplicitIdTakes()
        {
            Assert.That(Ids("label a\n> one\n> two @a_3\n> three\n"), Is.EqualTo(new[] { "a_1", "a_3", "a_4" }));
        }

        [Test]
        public void AutoId_SkipsANumberTakenLaterInTheScript()
        {
            Assert.That(Ids("label a\n> one\n> two @a_1\n"), Is.EqualTo(new[] { "a_2", "a_1" }));
        }

        [Test]
        public void AutoId_NewLineAmongStampedLines_Compiles()
        {
            Assert.That(Ids("label a\n> x @a_1\n> new\n> y @a_2\n"), Is.EqualTo(new[] { "a_1", "a_3", "a_2" }));
        }

        [Test]
        public void AutoId_SkipsANumberAChoiceOptionTakes()
        {
            Assert.That(Ids("label a\n> one\nchoice\n\"Yes\" @a_1 -> a\n\"No\" -> a\n"), Is.EqualTo(new[] { "a_2", "a_1", "a_3" }));
        }

        [Test]
        public void TwoEqualExplicitIds_StillFail()
        {
            var e = Assert.Throws<ParseException>(() => new ScriptCompiler().Compile("> one @x\n> two @x\n"));

            Assert.That(e.Message, Does.Contain("Duplicate localization id"));
            Assert.That(e.LineNumber, Is.EqualTo(2));
        }

        [Test]
        public void Compile_ReportsEveryLineId()
        {
            var ids = new System.Collections.Generic.List<LineIdEntry>();
            new ScriptCompiler().Compile("label a\n> one\nAlice: Hi @named left\nchoice\n\"Yes\" -> a\n// note\n\"No\" @nope -> a\n", ids);

            Assert.That(ids, Is.EqualTo(new[]
            {
                new LineIdEntry(2, "a_1", false, "one"),
                new LineIdEntry(3, "named", true, "Hi"),
                new LineIdEntry(5, "a_3", false, "Yes"),
                new LineIdEntry(7, "nope", true, "No"),
            }));
        }

        [Test]
        public void DialogueLine_WithExplicitIdTag_UsesThatIdForTranslationLookup()
        {
            var script = new ScriptCompiler().Compile("Alice: Hello! @custom_greet\n");
            var dialogue = new RecordingDialoguePresenter();
            var context = new StoryContext { Dialogue = dialogue, Localization = LocalizationTable.FromJson("{\"custom_greet\": \"Привет!\"}") };

            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(context, new StoryPointer()));

            Assert.AreEqual("Привет!", dialogue.Calls[0].text);
        }

        [Test]
        public void DialogueLine_TranslationWithPlaceholder_InterpolatesTheTranslatedText()
        {
            var script = new ScriptCompiler().Compile("Alice: Hi {name}! @greet\n");
            var dialogue = new RecordingDialoguePresenter();
            // The translation moves {name} to the front; a literal '{name}' would be a bug.
            var context = new StoryContext
            {
                Dialogue = dialogue,
                Localization = LocalizationTable.FromJson("{\"greet\": \"{name}, привет!\"}"),
            };
            context.Variables.Set("name", "Боб");

            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(context, new StoryPointer()));

            Assert.AreEqual("Боб, привет!", dialogue.Calls[0].text);
        }

        [Test]
        public void ChoiceOption_TranslationWithPlaceholder_InterpolatesTheTranslatedText()
        {
            const string source =
                "label pick\n" +
                "choice\n" +
                "  \"Take {count}\" @take -> done\n" +
                "label done\n" +
                "  end e\n";
            var script = new ScriptCompiler().Compile(source);
            var choices = new RecordingChoicePresenter { NextSelection = 0 };
            var context = new StoryContext
            {
                Choices = choices,
                Localization = LocalizationTable.FromJson("{\"take\": \"Взять {count + 1}\"}"),
            };
            context.Variables.Set("count", 2.0);

            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(context, new StoryPointer()));

            CollectionAssert.AreEqual(new[] { "Взять 3" }, choices.Calls[0]);
        }

        [Test]
        public void DialogueLine_WithoutIdTag_GeneratesLabelAndOrdinalId()
        {
            var script = new ScriptCompiler().Compile("label greet\nAlice: Hello!\n");
            var dialogue = new RecordingDialoguePresenter();
            var context = new StoryContext { Dialogue = dialogue, Localization = LocalizationTable.FromJson("{\"greet_1\": \"Привет!\"}") };

            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(context, new StoryPointer()));

            Assert.AreEqual("Привет!", dialogue.Calls[0].text);
        }

        [Test]
        public void DialogueLine_BeforeAnyLabel_UsesStartPseudoLabelForAutoId()
        {
            var script = new ScriptCompiler().Compile("Alice: Hello!\n");
            var dialogue = new RecordingDialoguePresenter();
            var context = new StoryContext { Dialogue = dialogue, Localization = LocalizationTable.FromJson("{\"_start_1\": \"Привет!\"}") };

            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(context, new StoryPointer()));

            Assert.AreEqual("Привет!", dialogue.Calls[0].text);
        }

        [Test]
        public void Label_ResetsAutoIdOrdinalForFollowingLines()
        {
            var script = new ScriptCompiler().Compile("label first\nAlice: One\nAlice: Two\nlabel second\nAlice: Three\n");
            var dialogue = new RecordingDialoguePresenter();
            var localization = LocalizationTable.FromJson(@"{
                ""first_1"": ""Один"",
                ""first_2"": ""Два"",
                ""second_1"": ""Три""
            }");
            var context = new StoryContext { Dialogue = dialogue, Localization = localization };
            var controller = new PlaybackController(script, context);

            CoroutineTestUtil.RunToCompletion(controller.RunAll());

            CollectionAssert.AreEqual(new[] { "Один", "Два", "Три" }, dialogue.Calls.ConvertAll(c => c.text));
        }

        [Test]
        public void ChoiceOption_ExplicitAndAutoIdsShareOrdinalCounterWithDialogueLines()
        {
            const string source =
                "label pick\n" +
                "choice\n" +
                "  \"Yes\" @yes_opt -> yes_label\n" +
                "  \"No\" -> no_label\n" +
                "label yes_label\n" +
                "end yes\n" +
                "label no_label\n" +
                "end no\n";
            var script = new ScriptCompiler().Compile(source);
            var choices = new RecordingChoicePresenter { NextSelection = 0 };
            var localization = LocalizationTable.FromJson("{\"yes_opt\": \"Да\", \"pick_2\": \"Нет\"}");
            var context = new StoryContext { Choices = choices, Localization = localization };

            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(context, new StoryPointer()));

            CollectionAssert.AreEqual(new[] { "Да", "Нет" }, choices.Calls[0]);
        }

        [Test]
        public void DialogueLine_WithEmotionIdAndPosition_ParsesAllThreeAndUsesExplicitId()
        {
            var script = new ScriptCompiler().Compile("Alice: Привет! #happy @greet left\n");
            var dialogue = new RecordingDialoguePresenter();
            var context = new StoryContext
            {
                Dialogue = dialogue,
                Actors = new RecordingActorPresenter(),
                Localization = LocalizationTable.FromJson("{\"greet\": \"Hi!\"}"),
            };

            CoroutineTestUtil.RunToCompletion(script.Commands[0].Execute(context, new StoryPointer()));

            var recorded = dialogue.Calls[0];
            Assert.AreEqual("Hi!", recorded.text);
            Assert.AreEqual("happy", context.Scene.Actors["Alice"].Emotion);
            Assert.AreEqual(0.22f, context.Scene.Actors["Alice"].X, 0.0001f);
        }

        [Test]
        public void DuplicateExplicitId_ThrowsParseException()
        {
            var ex = Assert.Throws<ParseException>(() =>
                new ScriptCompiler().Compile("label dup\nAlice: Hello! @dup_id\nAlice: Hi again! @dup_id\n"));

            StringAssert.Contains("dup_id", ex.Message);
        }

        [Test]
        public void ExplicitIdEqualToAutomaticId_TheAutomaticOneMovesOn()
        {
            Assert.That(Ids("label dup2\nAlice: First auto line.\nAlice: Second line! @dup2_1\n"), Is.EqualTo(new[] { "dup2_2", "dup2_1" }));
        }

        [Test]
        public void FullScript_WithMixedAutoAndExplicitIds_PartialTranslation_ResolvesThroughPlaybackController()
        {
            const string source = @"
label opening
  Alice: Hello there! @greeting
  Alice: How are you?

  choice
    ""Good, thanks!"" -> good_path
    ""Not great..."" @choice_bad -> bad_path

label good_path
  Alice: Glad to hear it!
  jump the_end

label bad_path
  Alice: What happened?
  jump the_end

label the_end
  Alice: The end.
";
            var script = new ScriptCompiler().Compile(source);
            var dialogue = new RecordingDialoguePresenter();
            var choices = new RecordingChoicePresenter { NextSelection = 1 };
            var localization = LocalizationTable.FromJson(@"{
                ""greeting"": ""Привет!"",
                ""opening_2"": ""Как дела?"",
                ""opening_3"": ""Хорошо, спасибо!"",
                ""choice_bad"": ""Не очень..."",
                ""good_path_1"": ""Приятно слышать!"",
                ""the_end_1"": ""Конец.""
            }");
            var context = new StoryContext { Dialogue = dialogue, Choices = choices, Localization = localization };
            var controller = new PlaybackController(script, context);

            LogAssert.Expect(LogType.Warning, "NovelForge: no translation for 'bad_path_1' — falling back to source text.");
            CoroutineTestUtil.RunToCompletion(controller.RunAll());

            CollectionAssert.AreEqual(new[] { "Хорошо, спасибо!", "Не очень..." }, choices.Calls[0]);
            CollectionAssert.AreEqual(
                new[] { "Привет!", "Как дела?", "What happened?", "Конец." },
                dialogue.Calls.ConvertAll(c => c.text));
            Assert.IsTrue(controller.IsFinished);
        }
    }
}

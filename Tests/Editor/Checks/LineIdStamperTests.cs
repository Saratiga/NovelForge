using System.Collections.Generic;
using System.IO;
using System.Linq;
using NovelForge.Runtime;
using NUnit.Framework;
using UnityEditor;

namespace NovelForge.Editor.Tests
{
    public class LineIdStamperTests
    {
        private const string Story =
            "// opening\n" +
            "> Before any label.\n" +
            "label start\n" +
            "vera: Question. #neutral left\n" +
            "    lev: Indented answer.\n" +
            "> Narration that ends in left\n" +
            "if met == true\n" +
            "  > Inside the if.\n" +
            "else\n" +
            "  vera: Inside the else. #sad\n" +
            "endif\n" +
            "choice\n" +
            "\"Yes\" -> yes\n" +
            "// a comment between options\n" +
            "\"No\" -> no\n" +
            "label yes\n" +
            "> bob@example.com wrote.\n" +
            "end good\n" +
            "label no\n" +
            "> Named. @named_line\n" +
            "end bad\n";

        private const string TempAsset = "Assets/NovelForgeStampTest.nfscript";
        private const string TempIncludeAsset = "Assets/NovelForgeStampIncludeTest.nfscript";

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(TempAsset);
            AssetDatabase.DeleteAsset(TempIncludeAsset);
        }

        private static List<string> Ids(string source)
        {
            var ids = new List<LineIdEntry>();
            new NovelForge.Runtime.ScriptCompiler().Compile(source, ids);
            return ids.Select(e => e.Id).ToList();
        }

        [Test]
        public void Stamp_KeepsIdsIdentical()
        {
            string stamped = LineIdStamper.Stamp(Story);

            Assert.That(stamped, Is.Not.EqualTo(Story));
            Assert.That(Ids(stamped), Is.EqualTo(Ids(Story)));
        }

        [Test]
        public void Stamp_LeavesNoLineUnstamped()
        {
            Assert.That(LineIdStamper.Unstamped(LineIdStamper.Stamp(Story)), Is.Empty);
        }

        [TestCase("label a\nvera: Q. #n left\n", "label a\nvera: Q. #n @a_1 left\n")]
        [TestCase("label a\nvera: Q.\n", "label a\nvera: Q. @a_1\n")]
        [TestCase("label a\n> text\n", "label a\n> text @a_1\n")]
        [TestCase("label a\n> go left\n", "label a\n> go left @a_1\n")]
        [TestCase("label a\nchoice\n\"Yes\" -> a\n", "label a\nchoice\n\"Yes\" @a_1 -> a\n")]
        [TestCase("label a\nchoice\n\"A -> B\" -> a\n", "label a\nchoice\n\"A -> B\" @a_1 -> a\n")]
        public void Stamp_PutsTheTagWhereTheGrammarWantsIt(string source, string expected)
        {
            Assert.That(LineIdStamper.Stamp(source), Is.EqualTo(expected));
        }

        [Test]
        public void Stamp_PutsTheIdBeforeTheTransformTags()
        {
            string stamped = LineIdStamper.Stamp("label start\nvera: Hi. #neutral at 0.3 scale 1.2\n");

            StringAssert.Contains("vera: Hi. #neutral @start_1 at 0.3 scale 1.2", stamped);
        }

        [Test]
        public void Stamp_PutsTheIdBeforeANegativeTransformTag()
        {
            string stamped = LineIdStamper.Stamp("label start\nvera: Hi. #neutral at -0.3\n");

            StringAssert.Contains("vera: Hi. #neutral @start_1 at -0.3", stamped);
            Assert.That(new RecordingLines(stamped).Lines, Is.EqualTo(new List<string> { "vera|Hi." }));
        }

        [Test]
        public void Stamp_LeavesExistingIdAlone()
        {
            Assert.That(LineIdStamper.Stamp("label a\n> one @mine\n"), Is.EqualTo("label a\n> one @mine\n"));
        }

        [Test]
        public void Stamp_IsIdempotent()
        {
            string once = LineIdStamper.Stamp(Story);

            Assert.That(LineIdStamper.Stamp(once), Is.EqualTo(once));
        }

        [Test]
        public void Stamp_KeepsCrLfIndentAndComments()
        {
            string source = "label a\r\n  // note\r\n    > one\r\n\r\n";

            Assert.That(LineIdStamper.Stamp(source), Is.EqualTo("label a\r\n  // note\r\n    > one @a_1\r\n\r\n"));
        }

        [Test]
        public void Stamp_LeavesAnAtInsideAWordAlone()
        {
            Assert.That(LineIdStamper.Stamp("label a\n> bob@example.com\n"), Is.EqualTo("label a\n> bob@example.com @a_1\n"));
        }

        [TestCase("vera: Hello #left")]
        [TestCase("vera: go    left")]
        [TestCase("vera: go\tleft")]
        [TestCase("vera: a #n  left")]
        [TestCase("vera: turn-left")]
        [TestCase("vera: go left #sad")]
        [TestCase("vera: \\left")]
        [TestCase(">text")]
        [TestCase("vera: mail bob@example now   ")]
        public void Stamp_OddLine_KeepsShownTextAndHash(string line)
        {
            string source = "label a\n" + line + "\n";
            string stamped = LineIdStamper.Stamp(source);
            var at = new ScriptPosition { Label = "a", Offset = 0 };

            Assert.That(stamped, Does.Contain("@a_1"));
            Assert.That(new RecordingLines(stamped).Lines, Is.EqualTo(new RecordingLines(source).Lines));
            Assert.That(new NovelForge.Runtime.ScriptCompiler().Compile(stamped).SegmentHash(at),
                Is.EqualTo(new NovelForge.Runtime.ScriptCompiler().Compile(source).SegmentHash(at)));
        }

        [Test]
        public void Stamp_DoesNotChangeTheShownText()
        {
            var plain = new RecordingLines(Story);
            var stamped = new RecordingLines(LineIdStamper.Stamp(Story));

            Assert.That(stamped.Lines, Is.EqualTo(plain.Lines));
        }

        [Test]
        public void Stamp_DoesNotChangeSegmentHash()
        {
            NovelScript before = new NovelForge.Runtime.ScriptCompiler().Compile(Story);
            NovelScript after = new NovelForge.Runtime.ScriptCompiler().Compile(LineIdStamper.Stamp(Story));

            for (int i = 0; i < before.Commands.Count; i++)
            {
                ScriptPosition position = before.ToPosition(i);
                Assert.That(after.SegmentHash(position), Is.EqualTo(before.SegmentHash(position)), $"command {i}");
            }
        }

        [Test]
        public void Stamp_RefusesAScriptThatDoesNotCompile()
        {
            Assert.Throws<ParseException>(() => LineIdStamper.Stamp("jump nowhere\n"));
        }

        // A tag must be an identifier, and so is a label now: a label that is not one fails to compile.
        [TestCase("label act-1\n> x\n> y\n")]
        [TestCase("label глава1\n> текст\n")]
        public void Stamp_ANonIdentifierLabel_IsACompileError(string source)
        {
            var e = Assert.Throws<ParseException>(() => LineIdStamper.Stamp(source));

            Assert.That(e.LineNumber, Is.EqualTo(1));
            Assert.That(e.Message, Does.Contain("label"));
        }

        [Test]
        public void Stamp_ALabelWithAUsableId_IsFineWhenItsLinesHaveIds()
        {
            const string source = "label act_1\n> x @mine\n";

            Assert.That(LineIdStamper.Stamp(source), Is.EqualTo(source));
        }

        [Test]
        public void StampAsset_AScriptThatDoesNotCompile_LeavesTheFile()
        {
            const string source = "label act-1\n> x\n> y\n";
            File.WriteAllText(TempAsset, source);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error,
                new System.Text.RegularExpressions.Regex("needs exactly one name"));
            AssetDatabase.ImportAsset(TempAsset);
            var asset = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(TempAsset);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, new System.Text.RegularExpressions.Regex("not stamped"));

            Assert.That(LineIdStamper.StampAsset(asset), Is.EqualTo(0));

            Assert.That(File.ReadAllText(TempAsset), Is.EqualTo(source));
        }

        [Test]
        public void Stamped_SurvivesTheGraphRoundTrip()
        {
            string stamped = LineIdStamper.Stamp("label a\n> one\nvera: two #n left\nchoice\n\"Yes\" -> a\n");

            string roundTrip = GraphDocumentFormatter.Serialize(GraphDocumentParser.Parse(stamped));

            Assert.That(Ids(roundTrip), Is.EqualTo(Ids(stamped)));
            Assert.That(LineIdStamper.Unstamped(roundTrip), Is.Empty);
        }

        [Test]
        public void StampAsset_WritesTheFileAndReimports()
        {
            File.WriteAllText(TempAsset, "label a\n> Привет\n");
            AssetDatabase.ImportAsset(TempAsset);
            var asset = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(TempAsset);

            int stamped = LineIdStamper.StampAsset(asset);

            Assert.That(stamped, Is.EqualTo(1));
            Assert.That(File.ReadAllText(TempAsset), Is.EqualTo("label a\n> Привет @a_1\n"));
            Assert.That(AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(TempAsset).Source, Does.Contain("@a_1"));
        }

        [Test]
        public void StampAsset_KeepsAByteOrderMark()
        {
            File.WriteAllText(TempAsset, "label a\n> One\n", new System.Text.UTF8Encoding(true));
            AssetDatabase.ImportAsset(TempAsset);

            LineIdStamper.StampAsset(AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(TempAsset));

            byte[] bytes = File.ReadAllBytes(TempAsset);
            Assert.That(bytes.Take(3), Is.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }));
            Assert.That(File.ReadAllText(TempAsset), Does.Contain("@a_1"));
        }

        [Test]
        public void StampAsset_WithoutAByteOrderMark_AddsNone()
        {
            File.WriteAllText(TempAsset, "label a\n> One\n", new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(TempAsset);

            LineIdStamper.StampAsset(AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(TempAsset));

            Assert.That(File.ReadAllBytes(TempAsset)[0], Is.EqualTo((byte)'l'));
        }

        // Task 15: an entry with 'include' used to fail to stamp ("needs a file loader") because the
        // tool compiled the entry text alone. It now compiles through the asset seam and writes tags
        // into the entry file only: the included file's lines belong to that file.
        [Test]
        public void StampAsset_AnIncludeScript_StampsOnlyTheEntryFile()
        {
            File.WriteAllText(TempIncludeAsset, "label part\n> Included.\n");
            File.WriteAllText(TempAsset,
                "include \"NovelForgeStampIncludeTest.nfscript\"\nlabel start\n> Entry.\n");
            AssetDatabase.ImportAsset(TempIncludeAsset);
            AssetDatabase.ImportAsset(TempAsset);
            var asset = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(TempAsset);

            int stamped = LineIdStamper.StampAsset(asset);

            Assert.That(stamped, Is.EqualTo(1));
            Assert.That(File.ReadAllText(TempAsset),
                Is.EqualTo("include \"NovelForgeStampIncludeTest.nfscript\"\nlabel start\n> Entry. @start_1\n"));
            Assert.That(File.ReadAllText(TempIncludeAsset), Is.EqualTo("label part\n> Included.\n"),
                "a tag on the include's line would be on the wrong line of this file");
        }

        [Test]
        public void StampAsset_ReadOnlyFile_LogsOneErrorAndStampsNothing()
        {
            File.WriteAllText(TempAsset, "label a\n> One\n");
            AssetDatabase.ImportAsset(TempAsset);
            File.SetAttributes(TempAsset, FileAttributes.ReadOnly);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, new System.Text.RegularExpressions.Regex("NovelForge: line ids were not stamped"));
            try
            {
                Assert.That(LineIdStamper.StampAsset(AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(TempAsset)), Is.EqualTo(0));
            }
            finally
            {
                File.SetAttributes(TempAsset, FileAttributes.Normal);
            }

            Assert.That(File.ReadAllText(TempAsset), Is.EqualTo("label a\n> One\n"));
        }

        // Runs every dialogue and narration line with no presenters, to read what the game would show.
        private class RecordingLines
        {
            public readonly List<string> Lines = new();

            public RecordingLines(string source)
            {
                var dialogue = new NovelForge.Runtime.Tests.RecordingDialoguePresenter();
                var context = new StoryContext
                {
                    Dialogue = dialogue,
                    Actors = new NovelForge.Runtime.Tests.RecordingActorPresenter(),
                };
                foreach (Command command in new NovelForge.Runtime.ScriptCompiler().Compile(source).Commands)
                {
                    if (command is SayLineCommand)
                        NovelForge.Runtime.Tests.CoroutineTestUtil.RunToCompletion(command.Execute(context, new StoryPointer()));
                }
                foreach (var call in dialogue.Calls)
                    Lines.Add($"{call.characterId}|{call.text}");
            }
        }
    }
}

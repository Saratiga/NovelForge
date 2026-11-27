using System.IO;
using NovelForge.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace NovelForge.Editor.Tests
{
    public class ScriptDraftExporterTests
    {
        private CharacterLibrary _library;
        private CharacterDefinition _vera;

        [SetUp]
        public void SetUp()
        {
            _vera = ScriptableObject.CreateInstance<CharacterDefinition>();
            _vera.id = "vera";
            _vera.displayName = "Вера";
            _library = ScriptableObject.CreateInstance<CharacterLibrary>();
            _library.characters = new[] { _vera };
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_vera);
            Object.DestroyImmediate(_library);
        }

        private string Export(string source, string prefix = "", string title = "T", NovelLanguage language = NovelLanguage.English) =>
            ScriptDraftExporter.Export(source, _library, prefix, title, language);

        [Test]
        public void Dialogue_TakesTheNameFromTheLibrary()
        {
            Assert.That(Export("vera: Hello.\n"), Does.Contain("**Вера:** Hello."));
        }

        [Test]
        public void Dialogue_WithoutALibraryEntry_ShowsTheId()
        {
            Assert.That(Export("lev: Hello.\n"), Does.Contain("**lev:** Hello."));
            Assert.That(ScriptDraftExporter.Export("vera: Hello.\n", null, "", "T", NovelLanguage.English), Does.Contain("**vera:** Hello."));
        }

        [Test]
        public void Dialogue_LosesItsTags()
        {
            string draft = Export("vera: Go left #sad @v1 left\n");

            Assert.That(draft, Does.Contain("**Вера:** Go left\n"));
            Assert.That(draft, Does.Not.Contain("#sad"));
            Assert.That(draft, Does.Not.Contain("@v1"));
        }

        [Test]
        public void Dialogue_KeepsInterpolatedPlaceholders()
        {
            string draft = Export("vera: Hello, {name}! You have {count + 1} letters.\n");

            Assert.That(draft, Does.Contain("**Вера:** Hello, {name}! You have {count + 1} letters."));
        }

        [Test]
        public void Narration_KeepsInterpolatedPlaceholders()
        {
            Assert.That(Export("> {name} waits for you.\n"), Does.Contain("{name} waits for you."));
        }

        [Test]
        public void Choices_KeepInterpolatedPlaceholders()
        {
            string draft = Export("choice\n\"Ask {name}\" -> ask\n");

            Assert.That(draft, Does.Contain("- *Choice:* “Ask {name}” → `ask`"));
        }

        [Test]
        public void Prose_UnescapesLiteralMarkers()
        {
            string draft = Export("vera: Go \\left, see \\#1, keep \\{name} and \\@home.\n");

            Assert.That(draft, Does.Contain("**Вера:** Go left, see #1, keep {name} and @home."));
        }

        [Test]
        public void Dialogue_AnEscapedTrailingPosition_StaysInTheText()
        {
            Assert.That(Export("vera: The exit is to the \\left\n"), Does.Contain("**Вера:** The exit is to the left\n"));
        }

        [Test]
        public void Narration_AnEscapedTrailingId_StaysInTheText()
        {
            Assert.That(Export("> Ask \\@vera\n"), Does.Contain("Ask @vera\n"));
        }

        [Test]
        public void Choices_UnescapeLiteralMarkers()
        {
            Assert.That(Export("choice\n\"A \\# tag\" -> tag\n"), Does.Contain("- *Choice:* “A # tag” → `tag`"));
        }

        [Test]
        public void Narration_LosesItsIdAndKeepsItsWords()
        {
            string draft = Export("> They went left @n1\n> A #word stays\n");

            Assert.That(draft, Does.Contain("They went left\n"));
            Assert.That(draft, Does.Contain("A #word stays\n"));
            Assert.That(draft, Does.Not.Contain("@n1"));
            Assert.That(draft, Does.Not.Contain(">"));
        }

        [TestCase("else_guy", "else_guy: Hi.")]
        [TestCase("elsewhere", "elsewhere: Hi.")]
        [TestCase("endif_man", "endif_man: Hi.")]
        [TestCase("ending", "ending: Hi.")]
        [TestCase("iffy", "iffy: Hi.")]
        public void AnIdStartingLikeAKeyword_IsASpeaker(string id, string line)
        {
            string draft = Export(line + "\n");

            Assert.That(draft, Does.Contain($"**{id}:** Hi."));
            Assert.That(draft, Does.Not.Contain("`"));
        }

        [Test]
        public void Conditions_ShowAsCode()
        {
            string draft = Export("if met == true\n> A\nelse\n> B\nendif\n");

            Assert.That(draft, Does.Contain("`if met == true`"));
            Assert.That(draft, Does.Contain("`else`"));
            Assert.That(draft, Does.Contain("`endif`"));
        }

        [Test]
        public void Choices_ShowTextAndTarget()
        {
            string draft = Export("choice\n\"Yes\" @c1 -> yes\n\"No\" -> no\n");

            Assert.That(draft, Does.Contain("- *Choice:* “Yes” → `yes`"));
            Assert.That(draft, Does.Contain("- *Choice:* “No” → `no`"));
        }

        [Test]
        public void EndingsAndScenes_AreMarked()
        {
            string draft = Export("gosub study\nend good\nend\n");

            Assert.That(draft, Does.Contain("*(scene `study`)*"));
            Assert.That(draft, Does.Contain("*(ending `good`)*"));
            Assert.That(draft, Does.Contain("*(ending)*"));
        }

        [Test]
        public void Russian_NamesTheMarksInRussian()
        {
            string draft = Export("choice\n\"Да\" -> yes\ngosub study\nend good\n", language: NovelLanguage.Russian);

            Assert.That(draft, Does.Contain("- *Выбор:* „Да“ → `yes`"));
            Assert.That(draft, Does.Contain("*(сцена `study`)*"));
            Assert.That(draft, Does.Contain("*(финал `good`)*"));
        }

        [Test]
        public void EngineCommands_AndComments_StayOut()
        {
            string draft = Export("// note\nbg room\nmusic theme\nsfx door\ncg kiss\nwait 1\nset a = 1\njump b\nreturn\nfade out\nhide vera\n> Only this\n");

            Assert.That(draft, Is.EqualTo("# T\n\nOnly this\n"));
        }

        [Test]
        public void Prefix_TakesOnlyItsLabels_InScriptOrder()
        {
            string source = "> Before\nlabel ch1_a\n> A\nlabel ch2_b\n> B\nlabel ch1_c\n> C\n";

            string draft = Export(source, "ch1_");

            Assert.That(draft, Is.EqualTo("# T\n\n## ch1_a\n\nA\n\n## ch1_c\n\nC\n"));
        }

        [Test]
        public void NoPrefix_TakesEverything_WithWhatComesBeforeTheFirstLabel()
        {
            string draft = Export("> Before\nlabel a\n> A\n");

            Assert.That(draft, Is.EqualTo("# T\n\nBefore\n\n## a\n\nA\n"));
        }

        [Test]
        public void Title_IsTheHeading()
        {
            Assert.That(Export("> A\n", title: "Глава 1"), Does.StartWith("# Глава 1\n\n"));
        }

        [Test]
        public void WindowsLineEnds_AreRead()
        {
            Assert.That(Export("label a\r\nvera: Hi.\r\nelse_guy: Yo.\r\n"), Is.EqualTo("# T\n\n## a\n\n**Вера:** Hi.\n\n**else_guy:** Yo.\n"));
        }

        [Test]
        public void BlankLines_NeverPileUp()
        {
            string draft = Export("if a == 1\nchoice\n\"X\" -> x\nendif\ngosub y\nend\n");

            Assert.That(draft, Does.Not.Contain("\n\n\n"));
            Assert.That(draft, Does.EndWith("\n"));
            Assert.That(draft, Does.Not.EndWith("\n\n"));
        }

        [Test]
        public void WriteFile_IsUtf8WithoutAMarkAndWithLf()
        {
            string path = Path.Combine(Path.GetTempPath(), "nf-draft-" + System.Guid.NewGuid().ToString("N"), "out.md");
            try
            {
                ScriptDraftExporter.WriteFile(path, "# Я\n");

                byte[] bytes = File.ReadAllBytes(path);
                Assert.That(bytes[0], Is.EqualTo((byte)'#'));
                Assert.That(File.ReadAllText(path), Is.EqualTo("# Я\n"));
            }
            finally
            {
                if (File.Exists(path))
                    Directory.Delete(Path.GetDirectoryName(path), true);
            }
        }

        [TestCase("Assets/Story/BlueHeron.nfscript", "ch1_", "BlueHeron-ch1_.md")]
        [TestCase("Assets/Story/BlueHeron.nfscript", "", "BlueHeron.md")]
        public void DefaultFileName_NamesTheScriptAndPrefix(string scriptPath, string prefix, string expected)
        {
            Assert.That(ScriptDraftExporter.DefaultFileName(scriptPath, prefix), Is.EqualTo(expected));
        }
    }
}

using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class SegmentHashTests
    {
        private const string Base = "label start\n> One\n> Two\n> Three\nlabel other\n> X\n";
        private static readonly ScriptPosition AtTwo = new() { Label = "start", Offset = 1 };

        private static string Hash(string source, ScriptPosition position) =>
            new ScriptCompiler().Compile(source).SegmentHash(position);

        [Test]
        public void Fnv_KnownValues()
        {
            Assert.That(NovelScript.Fnv1a64Hex(""), Is.EqualTo("cbf29ce484222325"));
            Assert.That(NovelScript.Fnv1a64Hex("a"), Is.EqualTo("af63dc4c8601ec8c"));
        }

        [Test]
        public void SameScript_SameHash()
        {
            string hash = Hash(Base, AtTwo);

            Assert.That(hash, Has.Length.EqualTo(16));
            Assert.That(hash, Is.EqualTo(Hash(Base, AtTwo)));
        }

        [Test]
        public void CommentsBlankLinesIndent_DoNotChange()
        {
            string edited = "label start\n// note\n\n    > One\n> Two\n> Three\nlabel other\n> X\n";

            Assert.That(Hash(edited, AtTwo), Is.EqualTo(Hash(Base, AtTwo)));
        }

        [Test]
        public void EditBelow_DoesNotChange()
        {
            Assert.That(Hash(Base.Replace("> Three", "> 3"), AtTwo), Is.EqualTo(Hash(Base, AtTwo)));
        }

        [Test]
        public void EditOtherLabel_DoesNotChange()
        {
            Assert.That(Hash(Base.Replace("> X", "> Y"), AtTwo), Is.EqualTo(Hash(Base, AtTwo)));
        }

        [Test]
        public void EditInSegment_Changes()
        {
            Assert.That(Hash(Base.Replace("> One", "> Uno"), AtTwo), Is.Not.EqualTo(Hash(Base, AtTwo)));
        }

        [Test]
        public void EditAtSavedCommand_Changes()
        {
            Assert.That(Hash(Base.Replace("> Two", "> Dos"), AtTwo), Is.Not.EqualTo(Hash(Base, AtTwo)));
        }

        [Test]
        public void InsertBefore_Changes()
        {
            Assert.That(Hash(Base.Replace("> Two", "> New\n> Two"), AtTwo), Is.Not.EqualTo(Hash(Base, AtTwo)));
        }

        [Test]
        public void BeforeFirstLabel_HashesFromZero()
        {
            const string source = "> Intro\n> Second\nlabel start\n> One\n";
            var position = new ScriptPosition { Label = null, Offset = 1 };

            Assert.That(Hash(source, position), Is.Not.Null);
            Assert.That(Hash(source.Replace("> Intro", "> Hello"), position), Is.Not.EqualTo(Hash(source, position)));
            Assert.That(Hash(source.Replace("> One", "> Uno"), position), Is.EqualTo(Hash(source, position)));
        }

        [Test]
        public void Finished_IsNull()
        {
            Assert.That(Hash(Base, new ScriptPosition { Label = null, Offset = NovelScript.FinishedOffset }), Is.Null);
        }

        [Test]
        public void PastLabelEnd_IsNull()
        {
            Assert.That(Hash(Base, new ScriptPosition { Label = "start", Offset = 7 }), Is.Null);
        }

        [Test]
        public void UnknownLabel_IsNull()
        {
            Assert.That(Hash(Base, new ScriptPosition { Label = "nowhere", Offset = 0 }), Is.Null);
        }

        [Test]
        public void ChoiceOptions_DoNotChange()
        {
            const string source = "label start\n> Pick\nchoice\n\"A\" -> a\n\"B\" -> b\nlabel a\n> A\nlabel b\n> B\n";
            var atChoice = new ScriptPosition { Label = "start", Offset = 1 };

            Assert.That(Hash(source.Replace("\"A\"", "\"Alpha\""), atChoice), Is.EqualTo(Hash(source, atChoice)));
        }

        [Test]
        public void Crlf_SameHash()
        {
            Assert.That(Hash(Base.Replace("\n", "\r\n"), AtTwo), Is.EqualTo(Hash(Base, AtTwo)));
        }

        [Test]
        public void ScriptWithoutTexts_IsNull()
        {
            NovelScript compiled = new ScriptCompiler().Compile(Base);
            var bare = new NovelScript(compiled.Commands, compiled.Labels);

            Assert.That(bare.SegmentHash(AtTwo), Is.Null);
        }
    }
}

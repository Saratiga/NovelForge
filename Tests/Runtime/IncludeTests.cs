using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using NovelForge.Runtime;

namespace NovelForge.Runtime.Tests
{
    // Spec §3.9: 'include' compiles the entry script and every transitively included file into one
    // NovelScript. Labels are global across files, every command keeps its own (file, line) for
    // errors and SegmentHash, and a cycle or a duplicate label is a ParseException.
    public class IncludeTests
    {
        private static NovelScript Compile(string entryFile, params (string path, string text)[] files)
        {
            var sources = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string path, string text) in files)
                sources[path] = text;

            return new ScriptCompiler().CompileWithIncludes(sources[entryFile], entryFile, path =>
                sources.TryGetValue(path, out string text)
                    ? text
                    : throw new FileNotFoundException($"no such file: {path}", path));
        }

        [Test]
        public void Include_MergesLabels()
        {
            NovelScript script = Compile("main.nfscript",
                ("main.nfscript", "include \"chapter2.nfscript\"\nlabel start\njump chapter2\n"),
                ("chapter2.nfscript", "label chapter2\n> Second\nend good\n"));

            Assert.That(script.Labels.ContainsKey("chapter2"), Is.True);
            Assert.That(script.Labels["chapter2"], Is.EqualTo(0), "the included file comes first");
            Assert.That(script.SourceTextOf("chapter2_1"), Is.EqualTo("Second"));
        }

        [Test]
        public void IncludedCommands_CarryTheirOwnFileAndLine()
        {
            NovelScript script = Compile("main.nfscript",
                ("main.nfscript", "include \"chapter2.nfscript\"\nlabel start\njump chapter2\n"),
                ("chapter2.nfscript", "label chapter2\n> Second\nend good\n"));

            Command included = script.Commands[0];
            Assert.That(included, Is.InstanceOf<SayLineCommand>());
            Assert.That(included.Source.File, Is.EqualTo("chapter2.nfscript"));
            Assert.That(included.Source.Line, Is.EqualTo(2));
            Assert.That(script.LineOf(0), Is.EqualTo(2), "LineOf stays the line within the command's own file");
            Assert.That(script.SourceRefs[0].File, Is.EqualTo("chapter2.nfscript"));

            Command entry = script.Commands[2];   // label start, jump chapter2
            Assert.That(entry, Is.InstanceOf<JumpCommand>());
            Assert.That(entry.Source.File, Is.EqualTo("main.nfscript"));
            Assert.That(entry.Source.Line, Is.EqualTo(3));
            Assert.That(script.SourceRefs.Count, Is.EqualTo(script.Commands.Count));
        }

        [Test]
        public void Include_IsTransitive()
        {
            NovelScript script = Compile("main.nfscript",
                ("main.nfscript", "include \"middle.nfscript\"\nlabel start\njump leaf\n"),
                ("middle.nfscript", "include \"leaf.nfscript\"\nlabel middle\n> Mid\n"),
                ("leaf.nfscript", "label leaf\n> Leaf\nend done\n"));

            Assert.That(script.Labels.ContainsKey("leaf"), Is.True);
            Assert.That(script.Labels.ContainsKey("middle"), Is.True);
            Assert.That(script.SourceTextOf("leaf_1"), Is.EqualTo("Leaf"));
            Assert.That(script.SourceTextOf("middle_1"), Is.EqualTo("Mid"));
        }

        [Test]
        public void Include_ResolvesRelativeToTheIncludingFile()
        {
            var sources = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Assets/Story/main.nfscript"] = "include \"chapters/part.nfscript\"\nlabel start\njump leaf\n",
                ["Assets/Story/chapters/part.nfscript"] = "include \"more/leaf.nfscript\"\nlabel part\n> Part\n",
                ["Assets/Story/chapters/more/leaf.nfscript"] = "label leaf\n> Leaf\nend done\n",
            };
            var asked = new List<string>();

            NovelScript script = new ScriptCompiler().CompileWithIncludes(sources["Assets/Story/main.nfscript"],
                "Assets/Story/main.nfscript", path =>
                {
                    asked.Add(path);
                    return sources[path];
                });

            Assert.That(asked, Is.EqualTo(new[]
            {
                "Assets/Story/chapters/part.nfscript",
                "Assets/Story/chapters/more/leaf.nfscript",
            }));
            Assert.That(script.Labels.ContainsKey("leaf"), Is.True);
            Assert.That(script.Commands[0].Source.File, Is.EqualTo("Assets/Story/chapters/more/leaf.nfscript"));
        }

        [Test]
        public void TheSameFileIncludedTwice_IsIncludedOnce()
        {
            NovelScript script = Compile("main.nfscript",
                ("main.nfscript", "include \"b.nfscript\"\ninclude \"b.nfscript\"\nlabel start\n> Main\n"),
                ("b.nfscript", "label b\n> B\n"));

            Assert.That(script.Labels.ContainsKey("b"), Is.True);
            Assert.That(script.Commands.Count, Is.EqualTo(2), "the second include adds nothing");
        }

        [Test]
        public void Include_Cycle_ThrowsParseException()
        {
            ParseException ex = Assert.Throws<ParseException>(() => Compile("a.nfscript",
                ("a.nfscript", "include \"b.nfscript\"\nlabel a\n> A\n"),
                ("b.nfscript", "include \"a.nfscript\"\nlabel b\n> B\n")));

            StringAssert.Contains("cycle", ex.Message);
            Assert.That(ex.Source.File, Is.EqualTo("b.nfscript"), "the error points at the include that closes the cycle");
            Assert.That(ex.Source.Line, Is.EqualTo(1));
        }

        [Test]
        public void Include_DuplicateLabelAcrossFiles_ThrowsParseException()
        {
            ParseException ex = Assert.Throws<ParseException>(() => Compile("main.nfscript",
                ("main.nfscript", "include \"b.nfscript\"\nlabel shared\n> Main\n"),
                ("b.nfscript", "label shared\n> B\n")));

            StringAssert.Contains("Duplicate label 'shared'", ex.Message);
            Assert.That(ex.Source.File, Is.EqualTo("main.nfscript"));
            Assert.That(ex.Source.Line, Is.EqualTo(2));
        }

        [Test]
        public void Include_AfterALabel_IsAParseException()
        {
            ParseException ex = Assert.Throws<ParseException>(() => Compile("main.nfscript",
                ("main.nfscript", "label start\ninclude \"b.nfscript\"\n"),
                ("b.nfscript", "label b\n> B\n")));

            StringAssert.Contains("top of a script", ex.Message);
            Assert.That(ex.Source.File, Is.EqualTo("main.nfscript"));
            Assert.That(ex.Source.Line, Is.EqualTo(2));
        }

        [Test]
        public void Include_InsideABlock_IsAParseException()
        {
            ParseException ex = Assert.Throws<ParseException>(() => Compile("main.nfscript",
                ("main.nfscript", "if true\ninclude \"b.nfscript\"\nendif\n"),
                ("b.nfscript", "> B\n")));

            StringAssert.Contains("include", ex.Message);
            Assert.That(ex.Source.File, Is.EqualTo("main.nfscript"));
            Assert.That(ex.Source.Line, Is.EqualTo(2));
        }

        [Test]
        public void Include_OfAMissingFile_IsAParseException()
        {
            ParseException ex = Assert.Throws<ParseException>(() => Compile("main.nfscript",
                ("main.nfscript", "include \"gone.nfscript\"\nlabel start\n")));

            StringAssert.Contains("Cannot include 'gone.nfscript'", ex.Message);
            Assert.That(ex.Source.File, Is.EqualTo("main.nfscript"));
            Assert.That(ex.Source.Line, Is.EqualTo(1));
        }

        [Test]
        public void SegmentHash_WorksAcrossFiles()
        {
            NovelScript script = Compile("main.nfscript",
                ("main.nfscript", "include \"b.nfscript\"\nlabel start\n> Start\n"),
                ("b.nfscript", "label two\n> Second\n"));

            string hash = script.SegmentHash(new ScriptPosition { Label = "two", Offset = 0 });

            Assert.That(hash, Is.EqualTo(NovelScript.Fnv1a64Hex("> Second")));
        }

        [Test]
        public void FunctionsFromIncludedFiles_AreMerged()
        {
            ResolvedScript resolved = IncludeResolver.Resolve(
                "include \"lib.nfscript\"\nlabel start\nset x = twice(2)\n", "main.nfscript",
                path => path == "lib.nfscript"
                    ? "function twice(n)\nreturn n * 2\nendfunction\n"
                    : throw new FileNotFoundException(path, path));

            Assert.That(resolved.Parsed.Functions.ContainsKey("twice"), Is.True);
            Assert.That(resolved.Files, Is.EqualTo(new[] { "main.nfscript", "lib.nfscript" }));
        }
    }
}

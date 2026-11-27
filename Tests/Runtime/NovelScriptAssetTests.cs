using System.Collections.Generic;
using NUnit.Framework;
using NovelForge.Runtime;
using UnityEngine;

namespace NovelForge.Runtime.Tests
{
    // Task 9b (Ruling 18): an imported script carries the content of every file it includes, so the
    // asset compiles the same merged script in a player build, where no file system is available.
    public class NovelScriptAssetTests
    {
        private static NovelScriptAsset Asset(string source, string entryPath,
            params (string path, string text)[] includes)
        {
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = source;
            asset.EntryPath = entryPath;
            asset.IncludePaths = new List<string>();
            asset.IncludeTexts = new List<string>();
            foreach ((string path, string text) in includes)
            {
                asset.IncludePaths.Add(path);
                asset.IncludeTexts.Add(text);
            }
            return asset;
        }

        [Test]
        public void AssetWithStoredIncludes_CompilesTheMergedScript()
        {
            var asset = Asset(
                "include \"chapter2.nfscript\"\nlabel start\njump chapter2\n",
                "Assets/Story/main.nfscript",
                ("Assets/Story/chapter2.nfscript", "label chapter2\n> Second\nend good\n"));
            var ids = new List<LineIdEntry>();

            NovelScript script = asset.Compile(ids);

            // "jump chapter2" only compiles when the included file's label is part of the merged script.
            Assert.That(script.Labels.ContainsKey("chapter2"), Is.True);
            Assert.That(script.Labels["chapter2"], Is.EqualTo(0), "the included file comes first");
            Assert.That(script.SourceTextOf("chapter2_1"), Is.EqualTo("Second"));
            Assert.That(ids, Is.EqualTo(new[]
            {
                new LineIdEntry(2, "chapter2_1", false, "Second", "Assets/Story/chapter2.nfscript"),
            }));
        }

        // Task 15: the ids overload says which file each line belongs to, so the stamping tool writes
        // tags into the entry file only and never onto a coincidentally matching line of an include.
        [Test]
        public void CompileWithIds_KeepsEachLineWithItsOwnFile()
        {
            var asset = Asset(
                "include \"chapter2.nfscript\"\nlabel start\n> First\n",
                "Assets/Story/main.nfscript",
                ("Assets/Story/chapter2.nfscript", "label chapter2\n> Second\n"));
            var ids = new List<LineIdEntry>();

            asset.Compile(ids);

            Assert.That(ids, Is.EqualTo(new[]
            {
                new LineIdEntry(2, "chapter2_1", false, "Second", "Assets/Story/chapter2.nfscript"),
                new LineIdEntry(3, "start_1", false, "First", "Assets/Story/main.nfscript"),
            }));
        }

        [Test]
        public void AssetWithoutIncludes_CompilesLikeThePlainSource()
        {
            const string source = "label start\n> Hello\nAlice: Hi @greet\n";
            var asset = Asset(source, "Assets/Story/main.nfscript");

            NovelScript viaAsset = asset.Compile();
            NovelScript direct = new ScriptCompiler().Compile(source);

            Assert.That(viaAsset.Commands.Count, Is.EqualTo(direct.Commands.Count));
            Assert.That(viaAsset.Labels, Is.EqualTo(direct.Labels));
            Assert.That(viaAsset.SourceTextOf("start_1"), Is.EqualTo("Hello"));
            Assert.That(viaAsset.SourceTextOf("greet"), Is.EqualTo("Hi"));
            Assert.That(viaAsset.LineOf(0), Is.EqualTo(2));
        }

        [Test]
        public void AnIncludeThatIsNotStored_FailsWithAClearError()
        {
            var asset = Asset("include \"chapter2.nfscript\"\nlabel start\n", "Assets/Story/main.nfscript");
            // The path is known but its text is missing (a stale asset serialized before version 4).
            asset.IncludePaths = new List<string> { "Assets/Story/chapter2.nfscript" };

            ParseException error = Assert.Throws<ParseException>(() => asset.Compile());

            StringAssert.Contains("not stored", error.Message);
        }
    }
}

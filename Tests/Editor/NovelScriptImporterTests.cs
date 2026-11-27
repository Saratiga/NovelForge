using System.IO;
using System.Text.RegularExpressions;
using NovelForge.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Editor.Tests
{
    public class NovelScriptImporterTests
    {
        private const string TestFolder = "Assets/Temp_NovelScriptImporterTests";

        [TearDown]
        public void TearDown()
        {
            if (AssetDatabase.IsValidFolder(TestFolder))
                AssetDatabase.DeleteAsset(TestFolder);
        }

        private static string WriteScriptFile(string fileName, string source)
        {
            string absoluteFolder = Path.Combine(Application.dataPath, "Temp_NovelScriptImporterTests");
            Directory.CreateDirectory(absoluteFolder);
            File.WriteAllText(Path.Combine(absoluteFolder, fileName), source);
            return $"{TestFolder}/{fileName}";
        }

        [Test]
        public void ValidScript_ImportsCleanlyWithSourcePreserved()
        {
            string assetPath = WriteScriptFile("valid.nfscript", "label start\nAlice: Hello!\n");

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            var asset = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(assetPath);

            Assert.IsNotNull(asset);
            Assert.AreEqual("label start\nAlice: Hello!\n", asset.Source);
        }

        [Test]
        public void InvalidScript_StillCreatesAssetAndLogsImportError()
        {
            string assetPath = WriteScriptFile("invalid.nfscript", "jump nowhere\n");

            // The entry is compiled under its asset path, so the error names the file (spec §3.9).
            LogAssert.Expect(LogType.Error,
                "NovelForge: Assets/Temp_NovelScriptImporterTests/invalid.nfscript(1,1): Undefined label 'nowhere'.");
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);

            var asset = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(assetPath);

            Assert.IsNotNull(asset);
            Assert.AreEqual("jump nowhere\n", asset.Source);
        }

        [Test]
        public void ScriptIncludingAnotherFile_ImportsCleanlyAndKeepsTheEntrySource()
        {
            string includedPath = WriteScriptFile("chapter2.nfscript", "label chapter2\n> Shared\nend good\n");
            AssetDatabase.ImportAsset(includedPath, ImportAssetOptions.ForceSynchronousImport);
            string assetPath = WriteScriptFile("entry.nfscript",
                "include \"chapter2.nfscript\"\nlabel start\njump chapter2\n");

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);

            LogAssert.NoUnexpectedReceived();
            var asset = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(assetPath);
            Assert.IsNotNull(asset);
            // The asset keeps the entry text; the merged script is what compiles.
            Assert.AreEqual("include \"chapter2.nfscript\"\nlabel start\njump chapter2\n", asset.Source);
        }

        [Test]
        public void ScriptIncludingAnotherFile_StoresTheResolvedIncludeForRuntime()
        {
            string includedPath = WriteScriptFile("chapter2.nfscript", "label chapter2\n> Shared\nend good\n");
            AssetDatabase.ImportAsset(includedPath, ImportAssetOptions.ForceSynchronousImport);
            string assetPath = WriteScriptFile("entry_stored.nfscript",
                "include \"chapter2.nfscript\"\nlabel start\njump chapter2\n");

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);

            LogAssert.NoUnexpectedReceived();
            var asset = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(assetPath);
            Assert.IsNotNull(asset);
            Assert.AreEqual(assetPath, asset.EntryPath);
            CollectionAssert.AreEqual(new[] { includedPath }, asset.IncludePaths);
            CollectionAssert.AreEqual(new[] { "label chapter2\n> Shared\nend good\n" }, asset.IncludeTexts);
            // The stored text is what makes the asset playable without the file system.
            NovelScript script = asset.Compile();
            Assert.That(script.Labels.ContainsKey("chapter2"), Is.True);
            Assert.That(script.SourceTextOf("chapter2_1"), Is.EqualTo("Shared"));
        }

        [Test]
        public void MissingIncludedFile_LogsTheIncludeErrorAndStillImports()
        {
            string assetPath = WriteScriptFile("missing.nfscript",
                "include \"nope.nfscript\"\nlabel start\n> A\n");

            LogAssert.Expect(LogType.Error, new Regex("Cannot include 'nope\\.nfscript'"));
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);

            var asset = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(assetPath);
            Assert.IsNotNull(asset);
            Assert.AreEqual("include \"nope.nfscript\"\nlabel start\n> A\n", asset.Source);
        }

        [Test]
        public void EditingAnIncludedFile_ReimportsTheEntryScript()
        {
            string includedPath = WriteScriptFile("part.nfscript", "label part\n> one\nend e\n");
            AssetDatabase.ImportAsset(includedPath, ImportAssetOptions.ForceSynchronousImport);
            string entryPath = WriteScriptFile("entry_dep.nfscript",
                "include \"part.nfscript\"\nlabel start\njump part\n");
            AssetDatabase.ImportAsset(entryPath, ImportAssetOptions.ForceSynchronousImport);
            int importsBefore = NovelScriptImporter.ImportCountForTesting;

            File.WriteAllText(Path.Combine(Application.dataPath, "Temp_NovelScriptImporterTests", "part.nfscript"),
                "label part\n> two\nend e\n");
            AssetDatabase.ImportAsset(includedPath, ImportAssetOptions.ForceSynchronousImport);

            // At least two imports: the edited part itself and the entry that depends on it. A single
            // import would mean the dependency was not registered and the entry stayed stale.
            Assert.GreaterOrEqual(NovelScriptImporter.ImportCountForTesting, importsBefore + 2,
                "editing an included file must reimport the script that includes it");
        }

        [Test]
        public void ChangingTheCommandSet_ReimportsScripts()
        {
            string assetPath = WriteScriptFile("dependency.nfscript", "label start\nunknown_cmd_xyz 1\n");
            LogAssert.Expect(LogType.Error,
                "NovelForge: Assets/Temp_NovelScriptImporterTests/dependency.nfscript(2,1): Unknown command 'unknown_cmd_xyz'.");
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            // A script of the host project with an error of its own, which this test must not trip over.
            string foreignPath = WriteScriptFile("foreign.nfscript", "label start\nforeign_cmd 1\n");
            LogAssert.Expect(LogType.Error,
                "NovelForge: Assets/Temp_NovelScriptImporterTests/foreign.nfscript(2,1): Unknown command 'foreign_cmd'.");
            AssetDatabase.ImportAsset(foreignPath, ImportAssetOptions.ForceSynchronousImport);
            int importsBefore = NovelScriptImporter.ImportCountForTesting;

            // Every script of the host project reimports here, and any of them may log errors of its own.
            LogAssert.ignoreFailingMessages = true;
            try
            {
                // Simulates a new [NovelCommand] class appearing: the registered command-set hash changes.
                AssetDatabase.RegisterCustomDependency(NovelCommandDependency.Name, Hash128.Compute("changed-" + System.Guid.NewGuid()));
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

                Assert.Greater(NovelScriptImporter.ImportCountForTesting, importsBefore);
            }
            finally
            {
                AssetDatabase.RegisterCustomDependency(NovelCommandDependency.Name, NovelCommandDependency.ComputeHash());
                try
                {
                    AssetDatabase.DeleteAsset(TestFolder);
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                }
                finally
                {
                    LogAssert.ignoreFailingMessages = false;
                }
            }
        }

        [Test]
        public void CommandDependencyHash_ChangesWithTheSetOfNames()
        {
            Assert.AreEqual(NovelCommandDependency.ComputeHash(new[] { "bg", "shake" }), NovelCommandDependency.ComputeHash(new[] { "shake", "bg" }));
            Assert.AreNotEqual(NovelCommandDependency.ComputeHash(new[] { "bg" }), NovelCommandDependency.ComputeHash(new[] { "bg", "shake" }));
        }

        [Test]
        public void ScriptWithAttributedCustomCommand_ImportsWithoutError()
        {
            string assetPath = WriteScriptFile("custom.nfscript", "label start\ntest_editor_cmd 1\n");

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);

            LogAssert.NoUnexpectedReceived();
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(assetPath));
        }
    }
}

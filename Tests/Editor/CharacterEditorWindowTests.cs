using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using NovelForge.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Editor.Tests
{
    public class CharacterEditorWindowTests
    {
        private const string TestFolder = "Assets/Temp_CharacterEditorWindowTests";
        private CharacterEditorWindow _window;

        [SetUp]
        public void SetUp()
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Temp_CharacterEditorWindowTests"));
            _window = ScriptableObject.CreateInstance<CharacterEditorWindow>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_window != null)
                Object.DestroyImmediate(_window);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (AssetDatabase.IsValidFolder(TestFolder))
                AssetDatabase.DeleteAsset(TestFolder);
        }

        private NovelScriptAsset WriteScript(string fileName, string source)
        {
            string path = $"{TestFolder}/{fileName}.nfscript";
            File.WriteAllText(path, source);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(path);
        }

        [Test]
        public void SameSource_Twice_ReturnsTheSameCompiledInstance()
        {
            WriteScript("a", "label start\nAlice: hi\nend good\n");

            IReadOnlyList<NovelScript> first = _window.AllCompiledScripts();
            IReadOnlyList<NovelScript> second = _window.AllCompiledScripts();

            Assert.AreEqual(1, first.Count);
            Assert.AreSame(first[0], second[0]);
        }

        [Test]
        public void ChangedSource_IsRecompiledOnTheNextRead()
        {
            NovelScriptAsset asset = WriteScript("a", "label start\nAlice: hi\nend good\n");
            IReadOnlyList<NovelScript> before = _window.AllCompiledScripts();

            // `end bad` names an ending, not a label — a new `label bad` is what makes the
            // Labels assertion below meaningful.
            asset.Source = "label start\nAlice: hi\nlabel bad\nAlice: bye\nend good\n";
            IReadOnlyList<NovelScript> after = _window.AllCompiledScripts();

            Assert.AreNotSame(before[0], after[0]);
            Assert.Contains("bad", after[0].Labels.Keys.ToList());
        }

        [Test]
        public void Invalidate_DropsTheCache()
        {
            WriteScript("a", "label start\nAlice: hi\nend good\n");
            IReadOnlyList<NovelScript> first = _window.AllCompiledScripts();

            _window.InvalidateScriptCache();
            IReadOnlyList<NovelScript> second = _window.AllCompiledScripts();

            Assert.AreNotSame(first[0], second[0]);
        }

        [Test]
        public void ScriptThatDoesNotCompile_IsSkippedWithAWarning()
        {
            // The importer itself reports the compile failure; this test is about the window skipping it.
            // The importer compiles the entry under its asset path, so the error names the file.
            LogAssert.Expect(LogType.Error,
                "NovelForge: Assets/Temp_CharacterEditorWindowTests/broken.nfscript(1,1): Unknown command 'this'.");
            WriteScript("broken", "this is not valid dsl at all!!!\n");

            LogAssert.Expect(LogType.Warning,
                $"NovelForge: skipping '{TestFolder}/broken.nfscript' for character usage validation — Line 1: Unknown command 'this'.");
            Assert.AreEqual(0, _window.AllCompiledScripts().Count);
        }
    }
}

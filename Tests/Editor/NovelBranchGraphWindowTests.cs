using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace NovelForge.Editor.Tests
{
    public class NovelBranchGraphWindowTests
    {
        private const string TestFolder = "Assets/Temp_NovelBranchGraphWindowTests";
        private NovelBranchGraphWindow _window;

        [TearDown]
        public void TearDown()
        {
            if (_window != null)
                Object.DestroyImmediate(_window);
            // A legacy "*.nfgraph.meta" sidecar is an orphan .meta to the AssetDatabase, not a
            // tracked file, so it has to be removed by hand before deleting the folder.
            string folderOnDisk = Path.Combine(Application.dataPath, "Temp_NovelBranchGraphWindowTests");
            string layoutSidecar = Path.Combine(folderOnDisk, "graph.nfgraph.meta");
            if (File.Exists(layoutSidecar))
                File.Delete(layoutSidecar);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (AssetDatabase.IsValidFolder(TestFolder))
                AssetDatabase.DeleteAsset(TestFolder);
        }

        private NovelBranchGraphWindow OpenOn(string source)
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Temp_NovelBranchGraphWindowTests"));
            string path = $"{TestFolder}/graph.nfscript";
            File.WriteAllText(path, source);
            _window = ScriptableObject.CreateInstance<NovelBranchGraphWindow>();
            _window.Load(path);
            return _window;
        }

        private static string SidecarPath(string fileName) =>
            Path.Combine(Application.dataPath, "Temp_NovelBranchGraphWindowTests", fileName);

        // Nodes overlap and the title bar is pale: at the far end in the default colour the caption could not be read.
        [Test]
        public void TheNodeCaption_SitsRightAfterTheNameInAColourOfItsOwn()
        {
            NovelBranchGraphWindow window = OpenOn("label start\n> one two three\nend good\n");

            var caption = window.rootVisualElement.Q<UnityEngine.UIElements.Label>("node-stats");

            Assert.AreEqual("3 words · <1 min", caption.text);
            Assert.AreEqual(1, caption.parent.IndexOf(caption));
            Assert.AreEqual(UnityEngine.UIElements.StyleKeyword.Undefined, caption.style.color.keyword);
        }

        [Test]
        public void ClosingTheWindow_WritesLayoutAsJsonSidecar_NotAMetaFile()
        {
            OpenOn("label start\nAlice: hi\nend done\n");

            Object.DestroyImmediate(_window);
            _window = null;

            Assert.IsTrue(File.Exists(SidecarPath("graph.nfgraph.json")));
            Assert.IsFalse(File.Exists(SidecarPath("graph.nfgraph.meta")));
        }

        [Test]
        public void LegacyMetaSidecar_IsMovedToJsonOnLoad()
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Temp_NovelBranchGraphWindowTests"));
            File.WriteAllText(SidecarPath("graph.nfgraph.meta"), "{\"nodes\":[{\"label\":\"start\",\"x\":123.0,\"y\":45.0}]}");

            OpenOn("label start\nAlice: hi\nend done\n");

            Assert.IsFalse(File.Exists(SidecarPath("graph.nfgraph.meta")));
            Assert.IsTrue(File.Exists(SidecarPath("graph.nfgraph.json")));
            StringAssert.Contains("123", File.ReadAllText(SidecarPath("graph.nfgraph.json")));
        }

        [Test]
        public void BodyFieldLosesFocusUnchanged_DoesNotRebuildOrDirty()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nend done\n");
            int rebuilds = window.RebuildCountForTesting;

            window.OnBodyFieldChanged(0, window.Document.Nodes[0].Body);

            Assert.AreEqual(rebuilds, window.RebuildCountForTesting);
            Assert.IsFalse(window.IsDirty);
        }

        [Test]
        public void ChoiceFieldLosesFocusUnchanged_DoesNotRebuildOrDirty()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nchoice\n\"Go\" -> start\n");
            int rebuilds = window.RebuildCountForTesting;

            window.OnChoiceTextChanged(0, 0, "Go");

            Assert.AreEqual(rebuilds, window.RebuildCountForTesting);
            Assert.IsFalse(window.IsDirty);
        }

        [Test]
        public void BodyFieldChanged_RebuildsAndMarksDirty()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nend done\n");
            int rebuilds = window.RebuildCountForTesting;

            window.OnBodyFieldChanged(0, "Alice: hello");

            Assert.AreEqual(rebuilds + 1, window.RebuildCountForTesting);
            Assert.IsTrue(window.IsDirty);
        }

        [Test]
        public void DeleteNode_Confirmed_RemovesTheNode()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nend done\n");
            window.ConfirmNodeDeletion = _ => true;

            window.RequestDeleteNode(0);

            Assert.AreEqual(0, window.Document.Nodes.Count);
        }

        [Test]
        public void DeleteNode_Cancelled_KeepsTheNode()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nend done\n");
            window.ConfirmNodeDeletion = _ => false;

            window.RequestDeleteNode(0);

            Assert.AreEqual(1, window.Document.Nodes.Count);
            Assert.IsFalse(window.IsDirty);
        }

        [Test]
        public void Edit_ThenUndo_RestoresThePreviousTextAndDocument()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\njump end\nlabel end\nend done\n");

            window.OnBodyFieldChanged(0, "Alice: hello");
            Assert.IsTrue(window.Undo());

            Assert.AreEqual("label start\nAlice: hi\njump end\nlabel end\nend done\n", window.TextForTesting);
            Assert.AreEqual("hi", DialogueLine(window, 0));
        }

        [Test]
        public void Undo_ThenRedo_ReappliesTheEdit()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nend done\n");

            window.OnBodyFieldChanged(0, "Alice: hello");
            window.Undo();
            Assert.IsTrue(window.Redo());

            Assert.AreEqual("hello", DialogueLine(window, 0));
        }

        [Test]
        public void NewEdit_ClearsTheRedoStack()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nend done\n");

            window.OnBodyFieldChanged(0, "Alice: hello");
            window.Undo();
            window.OnBodyFieldChanged(0, "Alice: hey");
            Assert.IsFalse(window.Redo());
        }

        [Test]
        public void Undo_WithEmptyHistory_ReturnsFalse()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nend done\n");

            Assert.IsFalse(window.Undo());
        }

        [Test]
        public void Undo_AfterSave_KnowsTheTextStillDiffersFromDisk()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nend done\n");

            window.OnBodyFieldChanged(0, "Alice: hello");
            window.SaveForTesting();
            Assert.IsFalse(window.IsDirty);
            window.Undo();

            Assert.IsTrue(window.IsDirty);
        }

        [Test]
        public void Load_AnotherFile_StartsAFreshHistory()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\njump end\nlabel end\nend done\n");
            window.OnBodyFieldChanged(0, "Alice: hello");
            string otherPath = $"{TestFolder}/other.nfscript";
            File.WriteAllText(otherPath, "label other\nBob: yo\njump end\nlabel end\nend done\n");

            window.Load(otherPath);

            Assert.IsFalse(window.Undo());
            Assert.AreEqual("other", window.Document.Nodes[0].LabelName);
            Assert.AreEqual("Bob: yo", window.Document.Nodes[0].Body);
        }

        [Test]
        public void Rebuild_KeepsTheViewTransform()
        {
            NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nend done\n");
            window.GraphViewForTesting.UpdateViewTransform(new Vector3(120f, 80f, 0f), new Vector3(1.5f, 1.5f, 1.5f));

            window.OnBodyFieldChanged(0, "Alice: hello");

            (Vector3 position, Vector3 scale) = window.ViewTransformForTesting;
            Assert.AreEqual(new Vector3(120f, 80f, 0f), position);
            Assert.AreEqual(1.5f, scale.x, 1e-4f);
        }

        // The first dialogue line's text inside the node's body, via a fresh compile.
        private static string DialogueLine(NovelBranchGraphWindow window, int nodeIndex)
        {
            string body = window.Document.Nodes[nodeIndex].Body;
            int colon = body.IndexOf(':');
            return colon >= 0 ? body.Substring(colon + 1).Trim() : body;
        }

        // Recognising 'gosub helper("x")' as an edge must not drop its arguments when an edit
        // makes the window rewrite the node list through the formatter.
        [Test]
        public void BodyEdit_KeepsTrailingGosubArguments()
        {
            NovelBranchGraphWindow window = OpenOn(
                "label start\nAlice: hi\ngosub helper(\"x\")\nlabel helper\nreturn\n");

            window.OnBodyFieldChanged(0, "Alice: hello");

            StringAssert.Contains("gosub helper(\"x\")", window.TextForTesting);
        }

        // Same for a conditional choice option: the port UI only knows text/target, so the
        // condition has to survive an edit to an unrelated node unmodified.
        [Test]
        public void LabelRename_KeepsConditionalChoiceOptions()
        {
            NovelBranchGraphWindow window = OpenOn(
                "label start\nchoice\n  \"Yes\" if seen -> ending\n\nlabel ending\nend\nlabel spare\nend\n");

            window.OnLabelChanged(2, "spare2");

            StringAssert.Contains("\"Yes\" if seen -> ending", window.TextForTesting);
        }
    }
}

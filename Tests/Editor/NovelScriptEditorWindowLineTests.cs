using System.IO;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class NovelScriptEditorWindowLineTests
    {
        [TestCase("a\nbb\nccc", 3, 5)]
        [TestCase("a\r\nbb\r\nccc", 3, 7)]    // the text area holds the CRLFs, so they count
        [TestCase("a\nbb\nccc", 1, 0)]
        [TestCase("a\nbb\nccc", 0, 0)]
        [TestCase("a\nbb\nccc", 99, 5)]      // past the end: start of the last line
        public void CaretIndexOfLine(string text, int line, int expected) =>
            Assert.That(NovelScriptEditorWindow.CaretIndexOfLine(text, line), Is.EqualTo(expected));

        [TestCase(1, 15f, 300f, 0f)]
        [TestCase(100, 15f, 300f, 99 * 15f - 150f)]   // the line sits mid-view
        public void ScrollYForLine(int line, float lineHeight, float viewHeight, float expected) =>
            Assert.That(NovelScriptEditorWindow.ScrollYForLine(line, lineHeight, viewHeight), Is.EqualTo(expected));

        // Caret moves and reads go through this internal field; when Unity renames it they silently stop working.
        [Test]
        public void TheRecycledTextEditorFieldIsFound()
        {
            Assert.That(NovelScriptEditorWindow.RecycledEditorField, Is.Not.Null);
            Assert.That(typeof(UnityEngine.TextEditor).IsAssignableFrom(NovelScriptEditorWindow.RecycledEditorField.FieldType));
        }

        // Check Script opens a script at an issue's line; the editor jumps there on its next repaint.
        [Test]
        public void Open_WithLine_QueuesTheJump()
        {
            string path = Path.Combine(Path.GetTempPath(), "nf_line_" + System.Guid.NewGuid() + ".nfscript");
            File.WriteAllText(path, "label start\n> A\n> B\n");
            NovelScriptEditorWindow window = null;
            try
            {
                window = NovelScriptEditorWindow.Open(path, 3);

                Assert.That(window.PendingLine, Is.EqualTo(3));
            }
            finally
            {
                if (window != null)
                    window.Close();
                File.Delete(path);
            }
        }
    }
}

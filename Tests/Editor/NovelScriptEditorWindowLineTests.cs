using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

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

        [Test]
        public void AutocompleteRect_CaretOnFirstLine_OpensBelowIt()
        {
            var layout = new List<(float Top, float Height)> { (0f, 18f), (18f, 30f) };
            var area = new Rect(40f, 100f, 500f, 400f);

            Rect rect = NovelScriptEditorWindow.AutocompleteRect(layout, 2, "ab\ncd", area, Vector2.zero, 18f);

            Assert.AreEqual(area.x, rect.x);
            Assert.AreEqual(100f + 18f, rect.y, 1e-3f);
        }

        [Test]
        public void AutocompleteRect_CaretAfterANewLine_UsesThatLine()
        {
            var layout = new List<(float Top, float Height)> { (0f, 18f), (18f, 30f) };
            var area = new Rect(40f, 100f, 500f, 400f);

            Rect rect = NovelScriptEditorWindow.AutocompleteRect(layout, 3, "ab\ncd", area, Vector2.zero, 18f);

            Assert.AreEqual(100f + 48f, rect.y, 1e-3f);
        }

        [Test]
        public void AutocompleteRect_ScrolledView_CompensatesTheScroll()
        {
            var layout = new List<(float Top, float Height)> { (0f, 18f), (18f, 30f) };
            var area = new Rect(40f, 100f, 500f, 400f);

            Rect rect = NovelScriptEditorWindow.AutocompleteRect(layout, 3, "ab\ncd", area, new Vector2(0f, 20f), 18f);

            Assert.AreEqual(100f + 28f, rect.y, 1e-3f);
        }

        [Test]
        public void AutocompleteRect_NoLayoutYet_FallsBackToLineHeight()
        {
            var area = new Rect(40f, 100f, 500f, 400f);

            Rect rect = NovelScriptEditorWindow.AutocompleteRect(null, 3, "ab\ncd", area, Vector2.zero, 18f);

            Assert.AreEqual(100f + 36f, rect.y, 1e-3f);
        }
    }
}

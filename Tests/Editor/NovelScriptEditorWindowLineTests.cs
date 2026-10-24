using System.IO;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class NovelScriptEditorWindowLineTests
    {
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

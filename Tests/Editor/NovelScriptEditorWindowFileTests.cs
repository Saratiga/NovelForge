using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor.Tests
{
    public class NovelScriptEditorWindowFileTests
    {
        private const string Folder = "Assets/Temp_ScriptEditorFileTests";
        private const string ScriptPath = Folder + "/story.nfscript";
        private const string Original = "label start\n> original\n";
        private const string External = "label start\n> from outside\n";
        private const string Mine = "label start\n> typed in the window\n";

        private NovelScriptEditorWindow _window;

        [SetUp]
        public void SetUp()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(ScriptPath, Original);
            AssetDatabase.ImportAsset(ScriptPath, ImportAssetOptions.ForceSynchronousImport);
            _window = NovelScriptEditorWindow.Open(ScriptPath);
        }

        [TearDown]
        public void TearDown()
        {
            if (_window != null)
            {
                _window.TakeFile();
                _window.Close();
            }
            AssetDatabase.DeleteAsset(Folder);
        }

        [Test]
        public void AnExternalEdit_WithNothingUnsaved_IsReadIntoTheWindow()
        {
            File.WriteAllText(ScriptPath, External);

            _window.CheckFile();

            Assert.That(_window.Text, Is.EqualTo(External));
            Assert.That(_window.IsDirty, Is.False);
            Assert.That(_window.HasFileConflict, Is.False);
        }

        [Test]
        public void AnExternalEdit_OverUnsavedText_IsAConflictAndKeepsBoth()
        {
            _window.EditText(Mine, 0);
            File.WriteAllText(ScriptPath, External);

            _window.CheckFile();

            Assert.That(_window.HasFileConflict, Is.True);
            Assert.That(_window.Text, Is.EqualTo(Mine));
            Assert.That(File.ReadAllText(ScriptPath), Is.EqualTo(External));
        }

        // The window saves itself when it loses focus; that must not wipe out the external edit.
        [Test]
        public void SavingOverAnExternalEdit_DoesNotWrite()
        {
            _window.EditText(Mine, 0);
            File.WriteAllText(ScriptPath, External);

            _window.SaveIfDirty();

            Assert.That(File.ReadAllText(ScriptPath), Is.EqualTo(External));
            Assert.That(_window.HasFileConflict, Is.True);
            Assert.That(_window.IsDirty, Is.True);
        }

        [Test]
        public void TakeFile_ReplacesTheWindowText()
        {
            _window.EditText(Mine, 0);
            File.WriteAllText(ScriptPath, External);
            _window.CheckFile();

            _window.TakeFile();

            Assert.That(_window.Text, Is.EqualTo(External));
            Assert.That(_window.IsDirty, Is.False);
            Assert.That(_window.HasFileConflict, Is.False);
        }

        [Test]
        public void KeepMine_OverwritesTheFile()
        {
            _window.EditText(Mine, 0);
            File.WriteAllText(ScriptPath, External);
            _window.CheckFile();

            _window.KeepMine();

            Assert.That(File.ReadAllText(ScriptPath), Is.EqualTo(Mine));
            Assert.That(_window.IsDirty, Is.False);
            Assert.That(_window.HasFileConflict, Is.False);
        }

        [Test]
        public void TheSameTextOnBothSides_IsNoConflict()
        {
            _window.EditText(External, 0);
            File.WriteAllText(ScriptPath, External);

            _window.CheckFile();

            Assert.That(_window.HasFileConflict, Is.False);
            Assert.That(_window.IsDirty, Is.False);
        }

        [Test]
        public void TheFileGoingBackToWhatTheWindowKnew_EndsTheConflict()
        {
            _window.EditText(Mine, 0);
            File.WriteAllText(ScriptPath, External);
            _window.CheckFile();

            File.WriteAllText(ScriptPath, Original);
            _window.CheckFile();

            Assert.That(_window.HasFileConflict, Is.False);
            Assert.That(_window.IsDirty, Is.True);
        }

        [Test]
        public void TheWindowsOwnSave_IsNotAnExternalEdit()
        {
            _window.EditText(Mine, 0);
            _window.SaveIfDirty();

            _window.CheckFile();

            Assert.That(File.ReadAllText(ScriptPath), Is.EqualTo(Mine));
            Assert.That(_window.Text, Is.EqualTo(Mine));
            Assert.That(_window.HasFileConflict, Is.False);
        }

        [Test]
        public void AnExternalEdit_AfterTheWindowsOwnSave_IsSeen()
        {
            _window.EditText(Mine, 0);
            _window.SaveIfDirty();
            File.WriteAllText(ScriptPath, External);

            _window.CheckFile();

            Assert.That(_window.Text, Is.EqualTo(External));
        }

        [Test]
        public void KeepMine_WithTheFileDeleted_WritesTheFileAgain()
        {
            _window.EditText(Mine, 0);
            File.WriteAllText(ScriptPath, External);
            _window.CheckFile();
            File.Delete(ScriptPath);

            _window.KeepMine();

            Assert.That(File.ReadAllText(ScriptPath), Is.EqualTo(Mine));
            Assert.That(_window.HasFileConflict, Is.False);
        }

        [Test]
        [Platform(Include = "Win")]
        public void KeepMine_WithTheFileHeld_ThrowsNothingAndKeepsTheConflict()
        {
            _window.EditText(Mine, 0);
            File.WriteAllText(ScriptPath, External);
            _window.CheckFile();

            using (new FileStream(ScriptPath, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.DoesNotThrow(() => _window.KeepMine());

            Assert.That(_window.HasFileConflict, Is.True);
            Assert.That(_window.Text, Is.EqualTo(Mine));
        }

        // A conflict found only as the window closes has no panel left to choose on.
        [Test]
        public void ClosingWithAConflictFoundJustThen_KeepsTheTextInACopy()
        {
            _window.EditText(Mine, 0);
            File.WriteAllText(ScriptPath, External);
            string copy = NovelScriptEditorWindow.UnsavedCopyPath(ScriptPath);

            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("NovelForge: .*unsaved text"));
            _window.Close();
            _window = null;

            try
            {
                Assert.That(File.ReadAllText(ScriptPath), Is.EqualTo(External));
                Assert.That(File.ReadAllText(copy), Is.EqualTo(Mine));
            }
            finally
            {
                if (File.Exists(copy))
                    File.Delete(copy);
            }
        }

        [Test]
        public void ClosingAfterChoosingTheFile_KeepsNoCopy()
        {
            _window.EditText(Mine, 0);
            File.WriteAllText(ScriptPath, External);
            _window.CheckFile();
            _window.TakeFile();
            string copy = NovelScriptEditorWindow.UnsavedCopyPath(ScriptPath);

            _window.Close();
            _window = null;

            Assert.That(File.Exists(copy), Is.False);
        }

        // Another program may hold the file while it writes; the edit is taken once the file is free.
        [Test]
        [Platform(Include = "Win")]
        public void AFileHeldByAnotherProgram_IsCheckedAgainLater()
        {
            File.WriteAllText(ScriptPath, External);
            using (new FileStream(ScriptPath, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.DoesNotThrow(() => _window.CheckFile());
            Assert.That(_window.Text, Is.EqualTo(Original));

            _window.CheckFile();

            Assert.That(_window.Text, Is.EqualTo(External));
        }

        // The file is polled, not watched: the write time is read at most twice a second, not every editor frame.
        [Test]
        public void FileCheck_IsThrottled_AnExternalEditDoesNotApplyUntilTheIntervalPasses()
        {
            _window.FileCheckIntervalSeconds = 1000.0;
            // The check this allows sees no change and starts the interval.
            _window.Update();
            File.WriteAllText(ScriptPath, External);

            _window.Update();
            _window.Update();

            Assert.That(_window.Text, Is.EqualTo(Original));

            _window.FileCheckIntervalSeconds = 0.0;
            _window.Update();

            Assert.That(_window.Text, Is.EqualTo(External));
            Assert.That(_window.IsDirty, Is.False);
        }

        // Selecting all on the first click goes through this internal field; when Unity renames it the fix silently stops.
        [Test]
        public void TheSelectAllOnMouseUpFieldIsFound()
        {
            Assert.That(NovelScriptEditorWindow.SelectAllOnMouseUpField, Is.Not.Null);
            Assert.That(NovelScriptEditorWindow.SelectAllOnMouseUpField.FieldType, Is.EqualTo(typeof(bool)));
        }

        [Test]
        public void TheFirstClickInTheText_SelectsNothing()
        {
            _window.position = new Rect(100f, 100f, 800f, 500f);
            _window.Focus();
            _window.SendEvent(new Event { type = EventType.Layout });
            var inside = new Vector2(80f, 60f);
            _window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = inside, button = 0, clickCount = 1 });
            _window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = inside, button = 0, clickCount = 1 });

            var editor = (TextEditor)NovelScriptEditorWindow.RecycledEditorField.GetValue(null);
            Assert.That(editor, Is.Not.Null);
            Assert.That(editor.text, Is.EqualTo(Original), "the click must have reached the text area");
            Assert.That(editor.hasSelection, Is.False);
        }
    }
}

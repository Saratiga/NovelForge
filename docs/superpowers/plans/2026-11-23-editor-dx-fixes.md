# Editor DX Fixes — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix the developer-facing issues found in the 2026-11-23 review of NovelForge's author tools: a silent destructive delete and missing undo in the branch graph, per-keystroke full-project recompiles in the Character Editor, a graph view that loses pan/zoom on every edit, autocomplete that appears at the mouse instead of the caret, and three editor-perf hot spots.

**Architecture:** All changes are confined to the `NovelForge.Editor` assembly and its EditMode test assembly. No public API changes — every new member is `internal` (the assemblies are already friends via `Editor/AssemblyInfo.cs`: `InternalsVisibleTo("NovelForge.Editor.Tests")`). Each task is independent; none consumes another task's output.

**Tech Stack:** Unity 6000.6.0f1, C#, NUnit EditMode tests in `TestProject~`.

**Source:** findings of the code review on 2026-11-23 (chat session; no written spec).

## Global Constraints

- Unity Editor version: **6000.6.0f1**; tests run against `TestProject~` at the package root.
- Work on branch `fix/editor-dx` (create from current `master` if absent).
- No public API changes: all new members are `internal`. Comments and UI strings are in English, matching the surrounding code.
- Run only the EditMode tests named in each task. PlayMode tests and IL2CPP smoke builds are out of scope.
- Test command (run from the package root `G:\ClaudeProjects\NovelForge`):
  ```bash
  unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~<TestClassName>" --output TestProject~/TestResults.xml
  ```
  Then check `TestProject~/TestResults.xml`: the `<test-run>` element must have `failed="0"`. If the file is missing, read `TestProject~/Logs/` for where the run stopped. If the `unity` CLI is unavailable, the equivalent raw command is:
  ```powershell
  & "C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor\Unity.exe" -batchmode -projectPath "G:\ClaudeProjects\NovelForge\TestProject~" -runTests -testPlatform EditMode -testFilter "<TestClassName>" -testResults "G:\ClaudeProjects\NovelForge\TestProject~\TestResults.xml" -logFile "G:\ClaudeProjects\NovelForge\TestProject~\Logs\RunTests.log"
  ```
  (no `-quit`: `-runTests` quits by itself, and `-quit` races ahead of the test run.)
- Every `git add` of a newly created `.cs` file must also stage its Unity-generated `.meta` companion — a fresh clone without it gets a different GUID.
- Git commit messages end with: `Co-Authored-By: Claude Sonnet 5 <noreply@anthropic.com>`
- Known limitations accepted in this plan (left for the backlog, do NOT implement here): undo inside the IMGUI script text area (Task is infeasible for a live-editing TextArea), usage-report locations in the Character Editor, multi-setup "Rebuild Content".

---

### Task 1: Confirm node deletion in the branch graph

**Files:**
- Modify: `Editor/NovelBranchGraphWindow.cs` (`DeleteNode` at 236, `BranchGraphNodeView` context menu at 578-582)
- Test: `Tests/Editor/NovelBranchGraphWindowTests.cs`

**Interfaces:**
- Consumes: existing `internal void DeleteNode(int index)` and `internal bool IsDirty` / `internal GraphDocument Document` test surface of `NovelBranchGraphWindow`.
- Produces: `internal Func<string, bool> ConfirmNodeDeletion` field and `internal void RequestDeleteNode(int index)` on `NovelBranchGraphWindow`, called from `BranchGraphNodeView`'s Delete menu item. Tests rely on overriding the field, never on the default `EditorUtility.DisplayDialog` (which must not fire in batch mode).

- [ ] **Step 1: Write the failing tests**

Append to `Tests/Editor/NovelBranchGraphWindowTests.cs`:

```csharp
[Test]
public void DeleteNode_Confirmed_RemovesTheNode()
{
    NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nreturn\n");
    window.ConfirmNodeDeletion = _ => true;

    window.RequestDeleteNode(0);

    Assert.AreEqual(0, window.Document.Nodes.Count);
}

[Test]
public void DeleteNode_Cancelled_KeepsTheNode()
{
    NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nreturn\n");
    window.ConfirmNodeDeletion = _ => false;

    window.RequestDeleteNode(0);

    Assert.AreEqual(1, window.Document.Nodes.Count);
    Assert.IsFalse(window.IsDirty);
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelBranchGraphWindowTests" --output TestProject~/TestResults.xml`
Expected: the two new tests FAIL to compile (`NovelBranchGraphWindow` has no `ConfirmNodeDeletion`/`RequestDeleteNode`).

- [ ] **Step 3: Implement**

In `Editor/NovelBranchGraphWindow.cs`, inside `NovelBranchGraphWindow`, add:

```csharp
// A seam for tests: the default asks, a test substitutes its own answer so no dialog shows in batch mode.
internal Func<string, bool> ConfirmNodeDeletion = label => EditorUtility.DisplayDialog(
    "Delete node",
    $"Delete the block at '{label}'? The script is rewritten at once and the graph has no undo.",
    "Delete", "Cancel");

// The Delete menu item goes through here, never straight to DeleteNode.
internal void RequestDeleteNode(int index)
{
    if (index < 0 || index >= _document.Nodes.Count)
        return;
    string label = _document.Nodes[index].LabelName ?? "(no label)";
    if (!ConfirmNodeDeletion(label))
        return;
    DeleteNode(index);
}
```

In `BranchGraphNodeView`'s context-menu registration (the `RegisterCallback<ContextualMenuPopulateEvent>` block), change the Delete action:

```csharp
evt.menu.AppendAction("Delete", _ => window.RequestDeleteNode(NodeIndex));
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelBranchGraphWindowTests" --output TestProject~/TestResults.xml`
Expected: all tests in the class PASS (`failed="0"`).

- [ ] **Step 5: Commit**

```bash
git add Editor/NovelBranchGraphWindow.cs Tests/Editor/NovelBranchGraphWindowTests.cs
git commit -m "fix: deleting a graph node asks for confirmation

Co-Authored-By: Claude Sonnet 5 <noreply@anthropic.com>"
```

---

### Task 2: Undo/redo for graph edits

**Files:**
- Modify: `Editor/NovelBranchGraphWindow.cs` (`ApplyNodes` at 126, `OnEnable` at 79)
- Test: `Tests/Editor/NovelBranchGraphWindowTests.cs`

**Interfaces:**
- Consumes: everything from Task 1 (same file). If Task 1 was rejected, this task still stands: it only requires `DeleteNode`/`ApplyNodes` as they are now.
- Produces: `internal bool Undo()` and `internal bool Redo()` on `NovelBranchGraphWindow`; Ctrl+Z / Ctrl+Shift+Z / Ctrl+Y wired in the window's UI Toolkit root. History is a plain text-snapshot stack inside the window — deliberately NOT Unity's Undo system, because the graph rewrites a text file, not a serialized asset.

- [ ] **Step 1: Write the failing tests**

Append to `Tests/Editor/NovelBranchGraphWindowTests.cs`:

```csharp
[Test]
public void Edit_ThenUndo_RestoresThePreviousTextAndDocument()
{
    NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nreturn\n");

    window.OnBodyFieldChanged(0, "Alice: hello");
    Assert.IsTrue(window.Undo());

    Assert.AreEqual("label start\nAlice: hi\nreturn\n", window.TextForTesting);
    Assert.AreEqual("hi", DialogueLine(window, 0));
}

[Test]
public void Undo_ThenRedo_ReappliesTheEdit()
{
    NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nreturn\n");

    window.OnBodyFieldChanged(0, "Alice: hello");
    window.Undo();
    Assert.IsTrue(window.Redo());

    Assert.AreEqual("hello", DialogueLine(window, 0));
}

[Test]
public void NewEdit_ClearsTheRedoStack()
{
    NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nreturn\n");

    window.OnBodyFieldChanged(0, "Alice: hello");
    window.Undo();
    window.OnBodyFieldChanged(0, "Alice: hey");
    Assert.IsFalse(window.Redo());
}

[Test]
public void Undo_WithEmptyHistory_ReturnsFalse()
{
    NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nreturn\n");

    Assert.IsFalse(window.Undo());
}

[Test]
public void Undo_AfterSave_KnowsTheTextStillDiffersFromDisk()
{
    NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nreturn\n");

    window.OnBodyFieldChanged(0, "Alice: hello");
    window.SaveForTesting();
    Assert.IsFalse(window.IsDirty);
    window.Undo();

    Assert.IsTrue(window.IsDirty);
}
```

Add these helpers to the same test class (they reuse the window's test seams added in this task's Step 3):

```csharp
// The first dialogue line's text inside the node's body, via a fresh compile.
private static string DialogueLine(NovelBranchGraphWindow window, int nodeIndex)
{
    string body = window.Document.Nodes[nodeIndex].Body;
    int colon = body.IndexOf(':');
    return colon >= 0 ? body.Substring(colon + 1).Trim() : body;
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelBranchGraphWindowTests" --output TestProject~/TestResults.xml`
Expected: the new tests FAIL to compile (`Undo`, `Redo`, `TextForTesting`, `SaveForTesting` missing).

- [ ] **Step 3: Implement**

In `Editor/NovelBranchGraphWindow.cs`, inside `NovelBranchGraphWindow`:

Add fields next to the existing private fields:

```csharp
// Text snapshots for Undo/Redo. Private fields reset on a domain reload (same as _document today):
// history survives an edit session, not a recompile. The graph rewrites a text file, so Unity's
// Undo system does not apply — plain snapshots keep every edit path (body, label, ports, add,
// delete) undoable through the single ApplyNodes choke point.
private readonly List<string> _undoStack = new();
private readonly List<string> _redoStack = new();
private const int MaxHistory = 100;
```

Add the test seams and the history core:

```csharp
internal string TextForTesting => _text;

// Batch-mode EditMode tests cannot drive SaveIfDirty's file dialog paths; this saves unconditionally
// through the same body SaveIfDirty uses after its conflict check.
internal void SaveForTesting()
{
    File.WriteAllText(_assetPath, _text);
    _lastSavedText = _text;
    _isDirty = false;
    UpdateTitle();
}

internal bool Undo()
{
    if (_undoStack.Count == 0)
        return false;
    _redoStack.Add(_text);
    string target = _undoStack[_undoStack.Count - 1];
    _undoStack.RemoveAt(_undoStack.Count - 1);
    SetDocument(target);
    return true;
}

internal bool Redo()
{
    if (_redoStack.Count == 0)
        return false;
    _undoStack.Add(_text);
    string target = _redoStack[_redoStack.Count - 1];
    _redoStack.RemoveAt(_redoStack.Count - 1);
    SetDocument(target);
    return true;
}
```

Replace the body of `ApplyNodes` and extract `SetDocument`:

```csharp
private void ApplyNodes(List<GraphNode> nodes)
{
    _undoStack.Add(_text);
    if (_undoStack.Count > MaxHistory)
        _undoStack.RemoveAt(0);
    _redoStack.Clear();
    SetDocument(GraphDocumentFormatter.Serialize(new GraphDocument(nodes)));
}

private void SetDocument(string newText)
{
    _document = GraphDocumentParser.Parse(newText);
    _text = newText;
    _isDirty = _text != _lastSavedText;
    UpdateTitle();
    RebuildGraphView();
}
```

Add the keyboard wiring in `OnEnable` (register once per enable; the callback dies with the domain reload together with the window's other private state):

```csharp
private void OnEnable()
{
    if (!string.IsNullOrEmpty(_assetPath))
        Load(_assetPath);
    // Bubble phase: a focused UI Toolkit TextField gets Ctrl+Z first for its own text undo and
    // consumes it, so reaching the root means no field wanted the key.
    rootVisualElement.RegisterCallback<KeyDownEvent>(OnGraphKeyDown);
}

private void OnGraphKeyDown(KeyDownEvent evt)
{
    if (!evt.actionKey)
        return;
    if (evt.keyCode == KeyCode.Z)
    {
        bool done = evt.shiftKey ? Redo() : Undo();
        if (done)
            evt.StopPropagation();
    }
    else if (evt.keyCode == KeyCode.Y)
    {
        if (Redo())
            evt.StopPropagation();
    }
}
```

The file already has `using System.Collections.Generic;`, `using System.IO;`, `using UnityEngine;` and `using UnityEngine.UIElements;` — no new usings needed (`KeyDownEvent` is in `UnityEngine.UIElements`).

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelBranchGraphWindowTests" --output TestProject~/TestResults.xml`
Expected: all tests in the class PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/NovelBranchGraphWindow.cs Tests/Editor/NovelBranchGraphWindowTests.cs
git commit -m "fix: undo and redo in the branch graph

Co-Authored-By: Claude Sonnet 5 <noreply@anthropic.com>"
```

---

### Task 3: Cache compiled scripts in the Character Editor

**Files:**
- Modify: `Editor/CharacterEditorWindow.cs` (`RefreshUsage` at 204-231, add `OnProjectChange`)
- Test: create `Tests/Editor/CharacterEditorWindowTests.cs` (+ `.meta`)

**Interfaces:**
- Consumes: nothing from Tasks 1-2.
- Produces: `internal IReadOnlyList<NovelScript> AllCompiledScripts()` and `internal void InvalidateScriptCache()` on `CharacterEditorWindow`; `OnProjectChange` clears the cache. `RefreshUsage` uses `AllCompiledScripts()`.

- [ ] **Step 1: Write the failing tests**

Create `Tests/Editor/CharacterEditorWindowTests.cs`:

```csharp
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using NovelForge.Runtime;
using UnityEditor;
using UnityEngine;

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

            asset.Source = "label start\nAlice: hi\nend bad\n";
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
            WriteScript("broken", "this is not valid dsl at all!!!\n");

            Assert.AreEqual(0, _window.AllCompiledScripts().Count);
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~CharacterEditorWindowTests" --output TestProject~/TestResults.xml`
Expected: FAIL to compile (`AllCompiledScripts`/`InvalidateScriptCache` missing).

- [ ] **Step 3: Implement**

In `Editor/CharacterEditorWindow.cs`, add the cache and replace `RefreshUsage`'s compile loop:

```csharp
// Compiled scripts by asset path, kept until the source changes or the project does: RefreshUsage
// runs on every pose edit, and recompiling every script of the project per keystroke made the
// window stutter on real projects.
private readonly Dictionary<string, (string Source, NovelScript Script)> _compiledScripts = new();

private void OnProjectChange() => InvalidateScriptCache();

internal void InvalidateScriptCache() => _compiledScripts.Clear();

internal IReadOnlyList<NovelScript> AllCompiledScripts()
{
    var scripts = new List<NovelScript>();
    foreach (string guid in AssetDatabase.FindAssets("t:NovelScriptAsset"))
    {
        string path = AssetDatabase.GUIDToAssetPath(guid);
        var asset = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(path);
        if (asset == null)
            continue;
        if (_compiledScripts.TryGetValue(path, out var cached) && cached.Source == asset.Source)
        {
            scripts.Add(cached.Script);
            continue;
        }
        try
        {
            NovelScript compiled = new NovelForge.Runtime.ScriptCompiler().Compile(asset.Source);
            _compiledScripts[path] = (asset.Source, compiled);
            scripts.Add(compiled);
        }
        catch (ParseException e)
        {
            Debug.LogWarning($"NovelForge: skipping '{path}' for character usage validation — {e.Message}");
        }
    }
    return scripts;
}
```

Then `RefreshUsage` becomes:

```csharp
private void RefreshUsage()
{
    _usageResult = _selected == null
        ? default
        : CharacterUsageValidator.Validate(_selected, AllCompiledScripts());
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~CharacterEditorWindowTests" --output TestProject~/TestResults.xml`
Expected: PASS. Then run the neighboring suite for regressions: `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~CharacterUsageValidatorTests" --output TestProject~/TestResults.xml` — PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/CharacterEditorWindow.cs Tests/Editor/CharacterEditorWindowTests.cs Tests/Editor/CharacterEditorWindowTests.cs.meta
git commit -m "fix: character editor caches compiled scripts between usage refreshes

Co-Authored-By: Claude Sonnet 5 <noreply@anthropic.com>"
```

(If Unity has not generated `Tests/Editor/CharacterEditorWindowTests.cs.meta` yet, open the project once or run the full EditMode suite to force import, then stage both.)

---

### Task 4: Keep the graph's pan and zoom across rebuilds

**Files:**
- Modify: `Editor/NovelBranchGraphWindow.cs` (`RebuildGraphView` at 97-118)
- Test: `Tests/Editor/NovelBranchGraphWindowTests.cs`

**Interfaces:**
- Consumes: nothing from Tasks 1-3 (same file as 1-2; applies cleanly on top of them).
- Produces: `internal (Vector3 Position, Vector3 Scale) ViewTransformForTesting` on `NovelBranchGraphWindow`.

- [ ] **Step 1: Write the failing test**

Append to `Tests/Editor/NovelBranchGraphWindowTests.cs`:

```csharp
[Test]
public void Rebuild_KeepsTheViewTransform()
{
    NovelBranchGraphWindow window = OpenOn("label start\nAlice: hi\nreturn\n");
    window.GraphViewForTesting.UpdateViewTransform(new Vector3(120f, 80f, 0f), new Vector3(1.5f, 1.5f, 1.5f));

    window.OnBodyFieldChanged(0, "Alice: hello");

    (Vector3 position, Vector3 scale) = window.ViewTransformForTesting;
    Assert.AreEqual(new Vector3(120f, 80f, 0f), position);
    Assert.AreEqual(1.5f, scale.x, 1e-4f);
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelBranchGraphWindowTests" --output TestProject~/TestResults.xml`
Expected: FAIL to compile (`GraphViewForTesting` / `ViewTransformForTesting` missing).

- [ ] **Step 3: Implement**

In `Editor/NovelBranchGraphWindow.cs`:

Add the test seams inside `NovelBranchGraphWindow`:

```csharp
internal BranchGraphView GraphViewForTesting => _graphView;
internal (Vector3 Position, Vector3 Scale) ViewTransformForTesting =>
    _graphView != null ? (_graphView.viewTransform.position, _graphView.viewTransform.scale) : (Vector3.zero, Vector3.one);
```

In `RebuildGraphView`, capture the old transform before `rootVisualElement.Clear()` and reapply after `Populate`:

```csharp
private void RebuildGraphView()
{
    RebuildCountForTesting++;
    // Every edit rebuilds the view; without this the author's pan and zoom reset to default each time.
    Vector3 viewPosition = _graphView != null ? _graphView.viewTransform.position : Vector3.zero;
    Vector3 viewScale = _graphView != null ? _graphView.viewTransform.scale : Vector3.one;
    rootVisualElement.Clear();
    // ... the existing toolbar code stays exactly as it is ...
    _graphView = new BranchGraphView(this);
    _graphView.style.flexGrow = 1;
    rootVisualElement.Add(_graphView);
    _graphView.Populate(_document, LoadLayout());
    _graphView.UpdateViewTransform(viewPosition, viewScale);
}
```

(If `viewTransform` turns out get-only in 6000.6, read via `_graphView.viewTransform` first — the property exists on `GraphView`; only the write goes through `UpdateViewTransform`.)

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelBranchGraphWindowTests" --output TestProject~/TestResults.xml`
Expected: all tests in the class PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/NovelBranchGraphWindow.cs Tests/Editor/NovelBranchGraphWindowTests.cs
git commit -m "fix: the branch graph keeps pan and zoom across rebuilds

Co-Authored-By: Claude Sonnet 5 <noreply@anthropic.com>"
```

---

### Task 5: Open autocomplete at the caret, not at the mouse

**Files:**
- Modify: `Editor/NovelScriptEditorWindow.cs` (`ShowAutocomplete` at 587-604, `DrawEditableTextArea`/`DrawLineMarks` at 427-503)
- Test: `Tests/Editor/NovelScriptEditorWindowLineTests.cs`

**Interfaces:**
- Consumes: nothing from Tasks 1-4.
- Produces: `internal static Rect AutocompleteRect(IReadOnlyList<(float Top, float Height)> layout, int caretIndex, string text, Rect textAreaRect, Vector2 scrollPosition, float lineHeight)` on `NovelScriptEditorWindow`; the menu opens with `GenericMenu.DropDown(rect)` instead of `ShowAsContext()`.

- [ ] **Step 1: Write the failing tests**

Append to `Tests/Editor/NovelScriptEditorWindowLineTests.cs` (follow that file's existing using/namespace conventions):

```csharp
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
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelScriptEditorWindowLineTests" --output TestProject~/TestResults.xml`
Expected: FAIL to compile (`AutocompleteRect` missing).

- [ ] **Step 3: Implement**

In `Editor/NovelScriptEditorWindow.cs`:

Add a field next to the other NonSerialized fields:

```csharp
// The text area's rect from the last repaint; the autocomplete menu opens under the caret line.
[System.NonSerialized] private Rect _textAreaRect;
```

Capture it in `DrawLineMarks` (it already computes the same rect on Repaint) — at the top of the `if (Event.current.type == EventType.Repaint)` block in `DrawEditableTextArea`, after `area.xMin += gutterWidth`, add:

```csharp
_textAreaRect = area;
```

Replace the menu-show part of `ShowAutocomplete`:

```csharp
if (candidates.Count == 0)
    return;

var menu = new GenericMenu();
foreach (string candidate in candidates)
{
    string captured = candidate;
    menu.AddItem(new GUIContent(captured), false, () => InsertCandidate(captured, caret));
}
// Before the first repaint there is no rect yet; the mouse position is the only fallback then.
if (_textAreaRect.width > 0f)
    menu.DropDown(AutocompleteRectForCaret());
else
    menu.ShowAsContext();
```

Add:

```csharp
private Rect AutocompleteRectForCaret()
{
    return AutocompleteRect(_layout, GetCaretPosition(), _text, _textAreaRect, _scrollPosition, EditorStyles.textArea.lineHeight);
}

// Where the autocomplete menu opens: the left edge of the text area, just below the caret's line.
// The exact caret column needs editor internals that do not expose it; the line is enough for a menu.
internal static Rect AutocompleteRect(IReadOnlyList<(float Top, float Height)> layout, int caretIndex, string text,
    Rect textAreaRect, Vector2 scrollPosition, float lineHeight)
{
    int line = 1;
    for (int i = 0; i < caretIndex && i < text.Length; i++)
    {
        if (text[i] == '\n')
            line++;
    }
    float y = layout != null && line >= 1 && line <= layout.Count
        ? textAreaRect.y + layout[line - 1].Top + layout[line - 1].Height - scrollPosition.y
        : textAreaRect.y + (line - 1) * lineHeight - scrollPosition.y;
    y = Mathf.Max(textAreaRect.y, y);
    return new Rect(textAreaRect.x, y, 150f, EditorGUIUtility.singleLineHeight);
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelScriptEditorWindowLineTests" --output TestProject~/TestResults.xml`
Expected: PASS. Then run `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelScriptEditorWindowFileTests" --output TestProject~/TestResults.xml` for regressions — PASS.

- [ ] **Step 5: Commit**

```bash
git add Editor/NovelScriptEditorWindow.cs Tests/Editor/NovelScriptEditorWindowLineTests.cs
git commit -m "fix: autocomplete opens at the caret line, not at the mouse

Co-Authored-By: Claude Sonnet 5 <noreply@anthropic.com>"
```

---

### Task 6: Editor perf batch — file-check throttle, scoped content import, profile cache

**Files:**
- Modify: `Editor/NovelScriptEditorWindow.cs` (`Update` at 105-111)
- Modify: `Editor/Content/NovelContentBuilder.cs` (`Rebuild` at 31-67)
- Modify: `Editor/Checks/ScriptChecker.cs` (`FindProfile` at 91-102)
- Test: `Tests/Editor/NovelScriptEditorWindowFileTests.cs`, `Tests/Editor/Checks/ScriptCheckerTests.cs`, `Tests/Editor/Content/NovelContentBuilderTests.cs`

**Interfaces:**
- Consumes: nothing from Tasks 1-5.
- Produces: `internal double FileCheckIntervalSeconds = 0.5` and an `internal` `Update()` on `NovelScriptEditorWindow`; `ScriptChecker.FindProfile` gains a self-healing static cache plus `internal static void InvalidateProfileCache()` for tests.

- [ ] **Step 1: Write the failing tests**

a) Append to `Tests/Editor/NovelScriptEditorWindowFileTests.cs` (follow its existing window-construction helper; the test needs a window opened on a real temp `.nfscript` asset and must leave no dialog paths — it only calls `Update()` and reads `Text`/`IsDirty`):

```csharp
[Test]
public void FileCheck_IsThrottled_AnExternalEditDoesNotApplyUntilTheIntervalPasses()
{
    // Open a window on a temp script (reuse this file's existing Open-on-temp-asset helper pattern),
    // set a long interval, edit the file on disk, call Update() twice: nothing applies.
    // Then zero the interval, call Update(): the file text applies.
}
```

Implement the body following the file's existing helpers; the assertions are:

```csharp
window.FileCheckIntervalSeconds = 1000.0;
File.WriteAllText(path, "label start\nBob: changed\nend good\n");
window.Update();
window.Update();
Assert.AreEqual("label start\nAlice: hi\nend good\n", window.Text);

window.FileCheckIntervalSeconds = 0.0;
window.Update();
Assert.AreEqual("label start\nBob: changed\nend good\n", window.Text);
```

b) Append to `Tests/Editor/Checks/ScriptCheckerTests.cs` (follow its existing profile-creation helpers):

```csharp
[Test]
public void FindProfile_WithSeveralProfiles_ReturnsTheOneForTheScript()
{
    // Two profiles pointing at two different scripts; FindProfile(scriptA) is profileA.
}

[Test]
public void FindProfile_AfterTheProfileAssetIsDeleted_DoesNotReturnTheStaleOne()
{
    // FindProfile hits the cache, then the profile asset is deleted; the next FindProfile
    // for the same script re-scans and returns null instead of the dead reference.
}

[Test]
public void FindProfile_AfterRepointing_RespectsTheNewScript()
{
    // Profile.script changes from scriptA to scriptB; FindProfile(scriptA) must not return it.
}
```

c) NovelContentBuilder: no new test — the existing `NovelContentBuilderTests` cover that a dropped-in file becomes a library entry; run them as the regression gate in Step 4.

- [ ] **Step 2: Run the tests to verify they fail**

Run each filter:
- `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelScriptEditorWindowFileTests" --output TestProject~/TestResults.xml`
- `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~ScriptCheckerTests" --output TestProject~/TestResults.xml`

Expected: compile failures (`FileCheckIntervalSeconds` missing; for the ScriptChecker tests, decide after Step 3 whether they fail — write them so they pass only with correct caching behavior: with no cache at all they also pass, so make `AfterTheProfileAssetIsDeleted` assert `IsNull` — it passes uncached too. To make it fail first, have the test call `ScriptChecker.FindProfile` twice (priming) — still passes uncached. Conclusion: these two tests document behavior and may pass before Step 3; that is acceptable, note it and rely on the compile-fail of (a) plus the regression suites.)

- [ ] **Step 3: Implement**

a) In `Editor/NovelScriptEditorWindow.cs`, change `Update` and add the interval field:

```csharp
// The file is polled, not watched: mtime I/O every editor frame per open window added up on big
// projects. Half a second of lag on an external edit is not noticeable while typing pauses at 0.3.
[System.NonSerialized] private double _nextFileCheckTime;
internal double FileCheckIntervalSeconds = 0.5;

internal void Update()
{
    if (UpdateIssues(EditorApplication.timeSinceStartup))
        Repaint();
    double now = EditorApplication.timeSinceStartup;
    if (now < _nextFileCheckTime)
        return;
    _nextFileCheckTime = now + FileCheckIntervalSeconds;
    if (!string.IsNullOrEmpty(_assetPath) && File.GetLastWriteTimeUtc(_assetPath) != _checkedWriteTime)
        CheckFile();
}
```

b) In `Editor/Content/NovelContentBuilder.cs` `Rebuild`, replace the full-project refresh:

```csharp
// Files dropped in since the last import become assets here, or they would look missing below.
// Scoped to the novel's own root: a full AssetDatabase.Refresh() cost seconds on big projects.
AssetDatabase.ImportAsset(root, ImportAssetOptions.ImportRecursive);
```

(`root` is a folder asset path, so `ImportAsset` on it with `ImportRecursive` imports the subtree, including brand-new files.)

c) In `Editor/Checks/ScriptChecker.cs`, add the self-healing cache:

```csharp
// guid of a script asset -> its profile. Only successful lookups are cached, so a miss always
// re-scans and a brand-new profile is found without any invalidation hook; a hit is verified
// against the live object (a deleted profile turns into a null and the entry drops out, a
// re-pointed profile mismatches its key) — so the cache heals itself on every project change.
private static Dictionary<string, ScriptCheckProfile> _profileCache;

internal static void InvalidateProfileCache() => _profileCache = null;

public static ScriptCheckProfile FindProfile(NovelScriptAsset script)
{
    if (script == null)
        return null;
    string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script));
    if (guid.Length == 0)
        return null;
    _profileCache ??= new Dictionary<string, ScriptCheckProfile>();
    if (_profileCache.TryGetValue(guid, out var cached))
    {
        if (cached != null && cached.Script == script)
            return cached;
        _profileCache.Remove(guid);
    }
    foreach (string profileGuid in AssetDatabase.FindAssets("t:ScriptCheckProfile"))
    {
        var profile = AssetDatabase.LoadAssetAtPath<ScriptCheckProfile>(AssetDatabase.GUIDToAssetPath(profileGuid));
        if (profile != null && profile.Script == script)
        {
            _profileCache[guid] = profile;
            return profile;
        }
    }
    return null;
}
```

- [ ] **Step 4: Run all touched suites**

Run each and check `failed="0"`:
- `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelScriptEditorWindowFileTests" --output TestProject~/TestResults.xml`
- `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~ScriptCheckerTests" --output TestProject~/TestResults.xml`
- `unity test TestProject~ --mode EditMode --filter "FullyQualifiedName~NovelContentBuilderTests" --output TestProject~/TestResults.xml`

- [ ] **Step 5: Commit**

```bash
git add Editor/NovelScriptEditorWindow.cs Editor/Content/NovelContentBuilder.cs Editor/Checks/ScriptChecker.cs Tests/Editor/NovelScriptEditorWindowFileTests.cs Tests/Editor/Checks/ScriptCheckerTests.cs
git commit -m "fix: poll script files twice a second, import content per novel, cache check profiles

Co-Authored-By: Claude Sonnet 5 <noreply@anthropic.com>"
```

---

## Self-review notes (checked against the findings)

- Finding 1 (silent delete) → Task 1. Finding 2 (no undo in graph) → Task 2. Finding 6 (per-edit recompiles) → Task 3. Finding 3 (pan/zoom reset) → Task 4. Finding 4 (autocomplete at mouse) → Task 5. Performance items (per-frame file I/O, full `AssetDatabase.Refresh`, `FindProfile` scan) → Task 6.
- Explicitly out of scope: undo in the IMGUI script text area, usage-report locations in the Character Editor, multi-setup Rebuild Content.
- Type consistency: `AutocompleteRect` uses `IReadOnlyList<(float Top, float Height)>`, matching the window's `_layout` field type. `AllCompiledScripts` returns `IReadOnlyList<NovelScript>` (from `NovelForge.Runtime`), matching `CharacterUsageValidator.Validate`'s second parameter. `RequestDeleteNode`/`Undo`/`Redo` are `internal` on `NovelBranchGraphWindow`, the same visibility as the existing `DeleteNode`/`OnBodyFieldChanged` test surface.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NovelForge.Runtime;
using NovelForge.UI;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace NovelForge.Editor
{
    public class NovelScriptEditorWindow : EditorWindow
    {
        private const string TextAreaControlName = "NovelScriptEditorTextArea";
        private const double CheckPauseSeconds = 0.3;
        private const float MarkWidth = 4f;
        private const int VisibleIssueRows = 6;
        private static readonly Color ErrorColor = new(0.9f, 0.2f, 0.2f);
        private static readonly Color WarningColor = new(0.95f, 0.75f, 0.1f);
        private static readonly Dictionary<string, NovelScriptEditorWindow> OpenWindows = new();

        [SerializeField] private string _assetPath;
        [SerializeField] private string _text = string.Empty;
        [SerializeField] private bool _isDirty;
        [SerializeField] private bool _previewMode;
        // What the file held when this window last read or wrote it; anything else on disk is someone else's edit.
        [SerializeField] private string _fileText;
        // Someone else edited the file while this window has unsaved text; nothing is saved until the author chooses.
        [SerializeField] private bool _fileConflict;
        [System.NonSerialized] private System.DateTime _checkedWriteTime;
        [System.NonSerialized] private bool _showFileConflict;
        [System.NonSerialized] private bool _releaseTextArea;
        // The quick checks' results for _checkedText; a walk's results replace them until the next edit.
        // A domain reload would keep these strings while the issues and layout they describe reset to empty.
        [System.NonSerialized] private string _checkedText;
        // The text area's rect from the last repaint; the autocomplete menu opens under the caret line.
        [System.NonSerialized] private Rect _textAreaRect;
        private IReadOnlyList<ScriptIssue> _issues = new ScriptIssue[0];
        private IReadOnlyList<ScriptIssue> _branchIssues;
        private double _lastEditTime = double.NegativeInfinity;
        private ScriptCheckProfile _profile;
        private bool _profileFound;
        private IReadOnlyList<(float Top, float Height)> _layout;
        [System.NonSerialized] private string _layoutText;
        [System.NonSerialized] private float _layoutWidth = -1f;
        private Vector2 _scrollPosition;
        private Vector2 _issuesScroll;
        // Where the caret last was while the text area had focus, for "Play from here" after the focus has gone.
        private int _lastCaret;

        // Unity 6000.5+ deprecated the int-based instanceID overloads used across the Editor API
        // (EditorUtility.InstanceIDToObject, AssetDatabase.GetAssetPath(int), and the implicit
        // int->EntityId conversion are all hard compile errors as of this Unity version). The
        // [OnOpenAsset] reflection invoker accepts an EntityId-typed first parameter in place of
        // the historical int, which sidesteps the obsolete conversion entirely.
        [OnOpenAsset(1)]
        public static bool OnOpenAsset(EntityId instanceId, int line)
        {
            if (EditorUtility.EntityIdToObject(instanceId) is not NovelScriptAsset)
                return false;

            Open(AssetDatabase.GetAssetPath(instanceId), line);
            return true;
        }

        // The line the window jumps to on its next repaint (0 for none): the caret can only move inside OnGUI.
        internal int PendingLine { get; private set; }
        private int _pendingCaret = -1;

        internal static NovelScriptEditorWindow Open(string assetPath, int line = 0)
        {
            if (OpenWindows.TryGetValue(assetPath, out var existing) && existing != null)
            {
                existing.PendingLine = line > 0 ? line : 0;
                existing.Focus();
                existing.Repaint();
                return existing;
            }

            var window = CreateInstance<NovelScriptEditorWindow>();
            window._assetPath = assetPath;
            window._text = File.ReadAllText(assetPath);
            window._fileText = window._text;
            window._isDirty = false;
            window._previewMode = false;
            window.UpdateTitle();
            window.PendingLine = line > 0 ? line : 0;
            OpenWindows[assetPath] = window;
            window.Show();
            return window;
        }

        private void UpdateTitle()
        {
            string fileName = Path.GetFileName(_assetPath);
            titleContent = new GUIContent(_isDirty ? fileName + " *" : fileName);
        }

        private void OnEnable()
        {
            wantsMouseMove = true;
            if (!string.IsNullOrEmpty(_assetPath))
                OpenWindows[_assetPath] = this;
        }

        // The file is polled, not watched: mtime I/O every editor frame per open window added up on big
        // projects. Half a second of lag on an external edit is not noticeable while typing pauses at 0.3.
        [System.NonSerialized] private double _lastFileCheckTime = double.NegativeInfinity;
        internal double FileCheckIntervalSeconds = 0.5;

        internal void Update()
        {
            if (UpdateIssues(EditorApplication.timeSinceStartup))
                Repaint();
            double now = EditorApplication.timeSinceStartup;
            if (now - _lastFileCheckTime < FileCheckIntervalSeconds)
                return;
            _lastFileCheckTime = now;
            if (!string.IsNullOrEmpty(_assetPath) && File.GetLastWriteTimeUtc(_assetPath) != _checkedWriteTime)
                CheckFile();
        }

        // Kept under Library, where Unity imports nothing: one copy per script, the latest wins.
        internal static string UnsavedCopyPath(string assetPath) =>
            Path.GetFullPath(Path.Combine("Library", "NovelForge", "Unsaved", AssetDatabase.AssetPathToGUID(assetPath) + "_" + Path.GetFileName(assetPath)));

        internal string Text => _text;
        internal bool IsDirty => _isDirty;
        internal bool HasFileConflict => _fileConflict;

        // Takes in an edit made outside this window. Over unsaved text it only raises the conflict: both versions stay.
        internal void CheckFile()
        {
            if (string.IsNullOrEmpty(_assetPath))
                return;
            System.DateTime writeTime = File.GetLastWriteTimeUtc(_assetPath);
            // While another program holds the file the write time stays unseen, so the next check tries again.
            if (!TryReadFile(out string onDisk))
                return;
            _checkedWriteTime = writeTime;
            if (onDisk == null)
                return;
            _fileText ??= onDisk;
            if (onDisk == _fileText)
                SetFileConflict(false);
            else if (!_isDirty || onDisk == _text)
                ReplaceText(onDisk);
            else
                SetFileConflict(true);
        }

        internal void TakeFile()
        {
            if (TryReadFile(out string onDisk) && onDisk != null)
                ReplaceText(onDisk);
            else
                ShowNotification(new GUIContent("The file cannot be read"));
        }

        internal void KeepMine()
        {
            if (!TryReadFile(out string onDisk))
            {
                ShowNotification(new GUIContent("The file cannot be read"));
                return;
            }
            _fileText = onDisk ?? _text;
            SetFileConflict(false);
            SaveIfDirty();
        }

        // False while another program holds the file; a missing file reads as null.
        private bool TryReadFile(out string text)
        {
            text = null;
            try
            {
                if (!string.IsNullOrEmpty(_assetPath) && File.Exists(_assetPath))
                    text = File.ReadAllText(_assetPath);
                return true;
            }
            catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException)
            {
                return false;
            }
        }

        // Unity asks about these when the author closes the window during a conflict.
        public override void SaveChanges()
        {
            KeepMine();
            base.SaveChanges();
        }

        public override void DiscardChanges()
        {
            TakeFile();
            base.DiscardChanges();
        }

        private void SetFileConflict(bool conflict)
        {
            _fileConflict = conflict;
            hasUnsavedChanges = conflict;
            saveChangesMessage = "The file changed on disk while this window has unsaved text. Save the text from the window over it?";
            Repaint();
        }

        private void ReplaceText(string onDisk)
        {
            _text = onDisk;
            _fileText = onDisk;
            _isDirty = false;
            _checkedText = null;
            _branchIssues = null;
            _lastEditTime = double.NegativeInfinity;
            // The text area edits its own copy while it has focus and would hand the old text back.
            _releaseTextArea = true;
            SetFileConflict(false);
            UpdateTitle();
        }

        // A profile may have been made or changed, and with it the limits and the libraries.
        private void OnProjectChange()
        {
            _profileFound = false;
            _checkedText = null;
        }

        internal IReadOnlyList<ScriptIssue> Issues => _branchIssues ?? _issues;

        // Runs the quick checks once the typing has paused; true when it ran them.
        internal bool UpdateIssues(double now)
        {
            if (_text == _checkedText || now - _lastEditTime < CheckPauseSeconds)
                return false;
            if (!_profileFound)
            {
                _profile = ScriptChecker.FindProfile(AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(_assetPath));
                _profileFound = true;
            }
            _issues = ScriptChecker.Quick(_text, _profile);
            _checkedText = _text;
            return true;
        }

        // A walk's line numbers go stale with the next edit, so its results last until then.
        internal void ShowBranchIssues(IReadOnlyList<ScriptIssue> issues) => _branchIssues = issues;

        internal void EditText(string text, double now)
        {
            _text = text;
            _isDirty = true;
            _lastEditTime = now;
            _branchIssues = null;
            UpdateTitle();
        }

        internal static ScriptLineMark MarkForLine(IReadOnlyList<ScriptIssue> issues, int line)
        {
            var mark = ScriptLineMark.None;
            foreach (ScriptIssue issue in issues)
            {
                if (issue.Line != line)
                    continue;
                if (issue.IsError)
                    return ScriptLineMark.Error;
                mark = ScriptLineMark.Warning;
            }
            return mark;
        }

        internal static string Summary(IReadOnlyList<ScriptIssue> issues)
        {
            if (issues.Count == 0)
                return "No problems.";
            int errors = issues.Count(i => i.IsError);
            int warnings = issues.Count - errors;
            return $"{errors} {(errors == 1 ? "error" : "errors")}, {warnings} {(warnings == 1 ? "warning" : "warnings")}";
        }

        private void OnLostFocus() => SaveIfDirty();

        private void OnDestroy()
        {
            SaveIfDirty();
            KeepUnsavedTextInACopy();
            if (_assetPath != null && OpenWindows.TryGetValue(_assetPath, out var registered) && registered == this)
                OpenWindows.Remove(_assetPath);
        }

        // A conflict that came up on closing has no panel left to choose on, and neither version may be lost.
        private void KeepUnsavedTextInACopy()
        {
            if (!_fileConflict || !_isDirty)
                return;
            string copy = UnsavedCopyPath(_assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(copy));
            File.WriteAllText(copy, _text);
            Debug.LogWarning($"NovelForge: '{_assetPath}' changed on disk as its window closed; the unsaved text is in '{copy}'.");
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.Layout)
            {
                _showFileConflict = _fileConflict;
                if (_releaseTextArea)
                {
                    _releaseTextArea = false;
                    GUI.FocusControl(null);
                }
            }
            HandleKeyboardShortcuts();
            if (Event.current.type == EventType.MouseMove)
                Repaint();

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(_assetPath, EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (GUILayout.Button("Play from here", EditorStyles.toolbarButton, GUILayout.Width(100)))
                        PlayFromHere();
                }
                _previewMode = GUILayout.Toggle(_previewMode, "Preview", EditorStyles.toolbarButton, GUILayout.Width(70));
            }

            if (_showFileConflict)
                DrawFileConflict();

            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);
            if (_previewMode)
                DrawPreview();
            else
                DrawEditableTextArea();
            EditorGUILayout.EndScrollView();

            DrawIssuesPanel();

            // The text editor is shared between windows, so only the focused window may read the caret from it.
            if (Event.current.type == EventType.Repaint && focusedWindow == this && GUI.GetNameOfFocusedControl() == TextAreaControlName)
                _lastCaret = GetCaretPosition();

            if (PendingLine > 0 && Event.current.type == EventType.Repaint)
            {
                int line = PendingLine;
                PendingLine = 0;
                JumpToLine(line);
            }
            else if (_pendingCaret >= 0 && Event.current.type == EventType.Repaint
                     && GUI.GetNameOfFocusedControl() == TextAreaControlName)
            {
                SetCaretPosition(_pendingCaret);
                _pendingCaret = -1;
                Repaint();
            }
        }

        private void DrawFileConflict()
        {
            EditorGUILayout.HelpBox("The file changed on disk, and this window has unsaved text. Nothing is saved until you choose.", MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Use the file"))
                {
                    TakeFile();
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("Keep my text"))
                {
                    KeepMine();
                    GUIUtility.ExitGUI();
                }
            }
        }

        // The nearest label above the caret, with the state the story has on reaching it.
        private void PlayFromHere()
        {
            SaveIfDirty();
            if (_fileConflict)
            {
                ShowFileConflictNotice();
                return;
            }
            string label = StartRequestBridge.NearestLabelAbove(_text, _lastCaret);
            if (label == null)
            {
                ShowNotification(new GUIContent("No label above the caret"));
                return;
            }
            var script = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(_assetPath);
            StoryStartRequest request = StartRequestBridge.Build(script, label, StartRequestBridge.LoadOverrides(script), out string warning);
            if (request == null)
            {
                ShowNotification(new GUIContent(warning));
                return;
            }
            if (warning != null)
                Debug.LogWarning($"NovelForge: {warning}");
            StartRequestBridge.Play(request);
        }

        private void ShowFileConflictNotice() => ShowNotification(new GUIContent("Not saved: choose a version above"));

        private void HandleKeyboardShortcuts()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown)
                return;

            if (e.keyCode == KeyCode.S && (e.control || e.command))
            {
                SaveIfDirty();
                if (_fileConflict)
                    ShowFileConflictNotice();
                e.Use();
                return;
            }

            if (e.keyCode == KeyCode.Tab && GUI.GetNameOfFocusedControl() == TextAreaControlName)
            {
                ShowAutocomplete();
                e.Use();
            }
        }

        // Two separate, single-purpose controls instead of a transparent EditorGUI.TextArea
        // layered over a rich-text GUI.Label at the same Rect: that overlay combination proved
        // unreliable in this environment (confirmed via the IMGUI Debugger — the draw
        // instructions registered correctly, valid non-empty Rect, valid style, but the content
        // never actually rendered on screen — root cause not conclusively identified). This
        // design instead uses only plain, single-purpose EditorGUILayout controls, matching the
        // ones already proven to render correctly elsewhere in this window (the path label, the
        // error HelpBox, the "Go to line" button).
        private void DrawEditableTextArea()
        {
            float gutterWidth = GutterWidth();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(gutterWidth);
                GUI.SetNextControlName(TextAreaControlName);
                bool mouseDown = Event.current.type == EventType.MouseDown;
                string newText = EditorGUILayout.TextArea(_text, GUILayout.ExpandHeight(true));
                // A first click puts the caret under the mouse, then Unity selects everything on mouse up, so typing
                // would replace the whole script. Without the field (a renamed internal) it only selects as before.
                if (mouseDown)
                    SelectAllOnMouseUpField?.SetValue(null, false);
                if (newText != _text)
                    EditText(newText, EditorApplication.timeSinceStartup);
            }
            // The last rect is the scope's: the text area fills it past the gutter. Marks draw over the finished area.
            if (Event.current.type == EventType.Repaint)
            {
                Rect area = GUILayoutUtility.GetLastRect();
                area.xMin += gutterWidth;
                _textAreaRect = area;
                DrawLineMarks(area, gutterWidth);
            }
        }

        private float GutterWidth()
        {
            int lines = _layout?.Count ?? 1000;
            return EditorStyles.miniLabel.CalcSize(new GUIContent(lines.ToString())).x + MarkWidth + 8f;
        }

        // The layout costs a pass over every line, so it waits for the typing pause; numbers lag a moment behind then.
        private void UpdateLayout(GUIStyle style, float width)
        {
            bool typing = _text != _checkedText;
            bool current = _layoutText == _text && _layoutWidth == width;
            if (_layout != null && (typing || current))
                return;
            var content = new GUIContent();
            _layout = ScriptLineLayout.Compute(_text, line =>
            {
                content.text = line;
                return style.CalcHeight(content, width) - style.padding.vertical;
            });
            _layoutText = _text;
            _layoutWidth = width;
        }

        private void DrawLineMarks(Rect area, float gutterWidth)
        {
            GUIStyle style = EditorStyles.textArea;
            UpdateLayout(style, area.width);
            IReadOnlyList<ScriptIssue> issues = Issues;
            float origin = area.y + style.padding.top;
            float viewTop = _scrollPosition.y;
            float viewBottom = viewTop + position.height;
            for (int i = 0; i < _layout.Count; i++)
            {
                (float top, float height) = _layout[i];
                float y = origin + top;
                if (y + height < viewTop)
                    continue;
                if (y > viewBottom)
                    break;
                int line = i + 1;
                ScriptLineMark mark = MarkForLine(issues, line);
                var gutter = new Rect(area.x - gutterWidth, y, gutterWidth, height);
                string tooltip = mark == ScriptLineMark.None ? null
                    : string.Join("\n", issues.Where(issue => issue.Line == line).Select(issue => issue.Message));
                GUI.Label(new Rect(gutter.x, y, gutter.width - MarkWidth, height), new GUIContent(line.ToString(), tooltip), EditorStyles.miniLabel);
                if (mark == ScriptLineMark.None)
                    continue;
                Color color = mark == ScriptLineMark.Error ? ErrorColor : WarningColor;
                EditorGUI.DrawRect(new Rect(gutter.xMax - MarkWidth, y, MarkWidth, height), color);
                EditorGUI.DrawRect(new Rect(area.x, y, area.width, height), new Color(color.r, color.g, color.b, 0.2f));
            }
        }

        private void DrawPreview()
        {
            var previewStyle = new GUIStyle(EditorStyles.textArea) { richText = true, wordWrap = true };
            EditorGUILayout.LabelField(DslSyntaxHighlighter.ToRichText(_text), previewStyle, GUILayout.ExpandHeight(true));
        }

        private void DrawIssuesPanel()
        {
            IReadOnlyList<ScriptIssue> issues = Issues;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(_branchIssues != null ? $"{Summary(issues)} (branches checked)" : Summary(issues), EditorStyles.boldLabel);
                if (GUILayout.Button("Check branches", GUILayout.Width(110)))
                    CheckBranches();
            }
            if (_profileFound && _profile == null)
                EditorGUILayout.LabelField("No Script Check Profile for this script: content ids are not checked.", EditorStyles.miniLabel);
            if (issues.Count == 0)
                return;

            float rowHeight = EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
            _issuesScroll = EditorGUILayout.BeginScrollView(_issuesScroll, GUILayout.Height(rowHeight * Mathf.Min(issues.Count, VisibleIssueRows) + 4f));
            foreach (ScriptIssue issue in issues)
                DrawIssueRow(issue);
            EditorGUILayout.EndScrollView();
        }

        private void DrawIssueRow(ScriptIssue issue)
        {
            Texture icon = EditorGUIUtility.IconContent(issue.IsError ? "console.erroricon.sml" : "console.warnicon.sml").image;
            var content = new GUIContent(issue.Line > 0 ? $"line {issue.Line}: {issue.Message}" : issue.Message, icon);
            if (issue.Line > 0)
            {
                if (GUILayout.Button(content, EditorStyles.label))
                    JumpToLine(issue.Line);
            }
            else
            {
                GUILayout.Label(content);
            }
        }

        // Checks the text as it stands, without saving it, so a running story does not reload for a check.
        private void CheckBranches() => ShowBranchIssues(ScriptChecker.Branches(_text, _profile));

        private void JumpToLine(int lineNumber)
        {
            // "Go to line" only makes sense against the editable control — switch out of
            // preview automatically so the user always lands somewhere they can actually see
            // and act on the caret position.
            _previewMode = false;

            // The text area does not scroll its enclosing view to the caret, so the view moves to the line itself.
            _scrollPosition.y = _layout != null && lineNumber >= 1 && lineNumber <= _layout.Count
                ? Mathf.Max(0f, _layout[lineNumber - 1].Top - position.height / 2f)
                : ScrollYForLine(lineNumber, EditorStyles.textArea.lineHeight, position.height);
            // The caret is set once the text area has taken focus: setting it in the same pass as the focus request
            // is undone when the area starts editing.
            _pendingCaret = CaretIndexOfLine(_text, lineNumber);
            EditorGUI.FocusTextInControl(TextAreaControlName);
            Repaint();
        }

        // Character index where a 1-based line starts in the text exactly as the text area holds it (CRLFs count).
        internal static int CaretIndexOfLine(string text, int lineNumber)
        {
            int index = 0, lastLineStart = 0;
            for (int line = 1; line < lineNumber; line++)
            {
                int newline = text.IndexOf('\n', index);
                if (newline < 0)
                    return lastLineStart;
                index = newline + 1;
                lastLineStart = index;
            }
            return index;
        }

        // Scroll offset that puts a 1-based line in the middle of a view of the given height.
        internal static float ScrollYForLine(int lineNumber, float lineHeight, float viewHeight) =>
            Mathf.Max(0f, (lineNumber - 1) * lineHeight - viewHeight / 2f);

        private void ShowAutocomplete()
        {
            int caret = GetCaretPosition();
            IEnumerable<string> commands = CommandRegistry.CreateDefault().RegisteredNames;
            List<string> characters = FindCharacterIds();
            IReadOnlyList<string> candidates = DslAutocompleteProvider.GetCandidates(_text, caret, commands, characters);

            if (candidates.Count == 0)
                return;

            var menu = new GenericMenu();
            foreach (string candidate in candidates)
            {
                string captured = candidate;
                menu.AddItem(new GUIContent(captured), false, () => InsertCandidate(captured, caret));
            }
            // Before the first repaint there is no rect yet; the mouse position is the only fallback then.
            // The rect is computed in window GUI space; DropDown wants screen space.
            if (_textAreaRect.width > 0f)
                menu.DropDown(GUIUtility.GUIToScreenRect(AutocompleteRectForCaret()));
            else
                menu.ShowAsContext();
        }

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
                : textAreaRect.y + line * lineHeight - scrollPosition.y;
            y = Mathf.Max(textAreaRect.y, y);
            return new Rect(textAreaRect.x, y, 150f, EditorGUIUtility.singleLineHeight);
        }

        private void InsertCandidate(string candidate, int caret)
        {
            int end = Mathf.Clamp(caret, 0, _text.Length);
            int start = end;
            while (start > 0 && (char.IsLetterOrDigit(_text[start - 1]) || _text[start - 1] == '_'))
                start--;

            EditText(_text.Substring(0, start) + candidate + _text.Substring(end), EditorApplication.timeSinceStartup);
            Repaint();
        }

        private static List<string> FindCharacterIds()
        {
            var ids = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:CharacterDefinition"))
            {
                var def = AssetDatabase.LoadAssetAtPath<CharacterDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (def != null && !string.IsNullOrEmpty(def.Id))
                    ids.Add(def.Id);
            }
            return ids;
        }

        // Reading/writing the live cursor position inside an IMGUI TextArea has no public API — this
        // uses UnityEditor's internal recycled TextEditor via reflection, the long-standing community
        // pattern for this. If the field name differs in this Unity version, GetValue returns null and
        // every caller falls back to a safe default (act as if the cursor were at the end of the text)
        // instead of throwing.
        private int GetCaretPosition()
        {
            if (GUI.GetNameOfFocusedControl() != TextAreaControlName)
                return _text.Length;

            if (TryGetRecycledEditor(out TextEditor editor))
                return Mathf.Clamp(editor.cursorIndex, 0, _text.Length);

            return _text.Length;
        }

        private void SetCaretPosition(int position)
        {
            if (!TryGetRecycledEditor(out TextEditor editor))
                return;

            int clamped = Mathf.Clamp(position, 0, _text.Length);
            editor.cursorIndex = clamped;
            editor.selectIndex = clamped;
        }

        private static bool TryGetRecycledEditor(out TextEditor editor)
        {
            editor = RecycledEditorField?.GetValue(null) as TextEditor;
            return editor != null;
        }

        internal static FieldInfo RecycledEditorField { get; } = FindRecycledEditorField();

        // The field is called s_RecycledEditorInternal in Unity 6.6 and s_RecycledEditor before it.
        private static FieldInfo FindRecycledEditorField()
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            return typeof(EditorGUI).GetField("s_RecycledEditorInternal", flags) ?? typeof(EditorGUI).GetField("s_RecycledEditor", flags);
        }

        internal static FieldInfo SelectAllOnMouseUpField { get; } =
            typeof(EditorGUI).GetField("s_SelectAllOnMouseUp", BindingFlags.NonPublic | BindingFlags.Static);

        internal void SaveIfDirty()
        {
            if (!_isDirty || string.IsNullOrEmpty(_assetPath))
                return;

            CheckFile();
            if (_fileConflict || !_isDirty)
                return;

            File.WriteAllText(_assetPath, _text);
            _fileText = _text;
            _checkedWriteTime = File.GetLastWriteTimeUtc(_assetPath);
            AssetDatabase.ImportAsset(_assetPath, ImportAssetOptions.ForceUpdate);
            _isDirty = false;
            UpdateTitle();
        }
    }
}

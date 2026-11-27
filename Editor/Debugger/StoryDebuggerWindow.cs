using System;
using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using NovelForge.UI;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // Outside Play Mode: starts the story from a chosen label with chosen variables. In Play Mode: the state of the
    // running story, with variables editable by hand.
    //
    // IMGUI needs the same controls in the Layout event and the event after it, while the story changes between any two
    // events. So everything that decides which controls exist is read on Layout only, into fields the other events
    // draw from.
    public class StoryDebuggerWindow : EditorWindow
    {
        private readonly VariableTableGUI _runningTable = new();
        private readonly VariableTableGUI _startTable = new();
        private Vector2 _scroll;
        private bool _playing;

        // In Play Mode, read on Layout.
        private NovelRunner[] _runners = Array.Empty<NovelRunner>();
        private int _runnerIndex;
        private NovelRunner _runner;
        private StoryDebugState _state;
        private StoryReloadResult? _reloadResult;
        private IReadOnlyList<(string Name, Type Type)> _runningKnown = Array.Empty<(string, Type)>();

        // Outside Play Mode, read on Layout.
        [SerializeField] private NovelScriptAsset _script;
        [SerializeField] private string _label;
        [NonSerialized] private string _labelFilter = string.Empty;
        [NonSerialized] private string _startMessage;
        private MessageType _startMessageType;
        private bool _showFilter;
        private string[] _labels = Array.Empty<string>();
        [NonSerialized] private readonly ScriptVariables.Cached _runningVariables = new();
        [NonSerialized] private string _compiledSource;
        [NonSerialized] private string _compileError;
        private string[] _allLabels = Array.Empty<string>();
        private IReadOnlyList<(string Name, Type Type)> _startKnown = Array.Empty<(string, Type)>();
        private Dictionary<string, object> _overrides = new();
        // The walk to the selected label, kept until the script or the label changes.
        [NonSerialized] private string _builtSource;
        [NonSerialized] private string _builtLabel;
        private StoryStartRequest _built;
        [NonSerialized] private string _builtWarning;
        private int? _builtChoices;

        [MenuItem("NovelForge/Story Debugger")]
        public static void Open() => GetWindow<StoryDebuggerWindow>("Story Debugger");

        // Runner state changes with no GUI event to repaint on.
        private void OnInspectorUpdate()
        {
            if (EditorApplication.isPlaying)
                Repaint();
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.Layout)
            {
                _playing = EditorApplication.isPlaying;
                if (_playing)
                    RefreshPlaying();
                else
                    RefreshStart();
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (_playing)
                DrawPlaying();
            else
                DrawStart();
            EditorGUILayout.EndScrollView();
        }

        private void RefreshStart()
        {
            _startMessage = null;
            _showFilter = false;
            _labels = Array.Empty<string>();
            if (_script == null)
            {
                NovelRunner runner = FindAnyObjectByType<NovelRunner>();
                if (runner != null)
                    _script = runner.script;
            }
            if (_script == null)
            {
                SetStartMessage("Choose a script to start from one of its labels.", MessageType.Info);
                return;
            }

            if (_compiledSource != _script.Source)
                CompileScript();
            if (_compileError != null)
            {
                SetStartMessage(_compileError, MessageType.Error);
                return;
            }
            if (_allLabels.Length == 0)
            {
                SetStartMessage("This script has no labels.", MessageType.Info);
                return;
            }

            // The filter stays when nothing matches, so the author can get out of that.
            _showFilter = true;
            _labels = FilterLabels(_allLabels, _labelFilter);
            if (_labels.Length == 0)
            {
                SetStartMessage("No label matches.", MessageType.Info);
                return;
            }
            if (Array.IndexOf(_labels, _label) < 0)
                _label = _labels[0];

            _overrides = StartRequestBridge.LoadOverrides(_script);
            if (_builtSource != _script.Source || _builtLabel != _label)
            {
                _built = StartRequestBridge.Build(_script, _label, null, out _builtWarning, out _builtChoices);
                _builtSource = _script.Source;
                _builtLabel = _label;
            }
        }

        private void SetStartMessage(string message, MessageType type)
        {
            _startMessage = message;
            _startMessageType = type;
        }

        private void CompileScript()
        {
            _compiledSource = _script.Source;
            _compileError = null;
            _allLabels = Array.Empty<string>();
            _startKnown = ScriptVariables.Find(_compiledSource);
            try
            {
                NovelScript compiled = Compile(_script, _compiledSource);
                _allLabels = compiled.Labels.OrderBy(p => p.Value).Select(p => p.Key).ToArray();
            }
            catch (ParseException e)
            {
                _compileError = e.Message;
            }
            catch (InvalidOperationException e)
            {
                // The asset seam found an include it does not carry: a stale asset needs a reimport.
                _compileError = e.Message;
            }
        }

        // The asset seam compiles the entry together with its includes. A bare source string (no asset
        // selected, or a source that no longer belongs to the asset) still compiles on its own: an
        // 'include' in it then fails with the seam's own "needs a file loader" message.
        private static NovelScript Compile(NovelScriptAsset asset, string source) =>
            asset != null && asset.Source == source
                ? asset.Compile()
                : new NovelForge.Runtime.ScriptCompiler().Compile(source);

        private void DrawStart()
        {
            _script = (NovelScriptAsset)EditorGUILayout.ObjectField("Script", _script, typeof(NovelScriptAsset), false);
            if (_showFilter)
                _labelFilter = EditorGUILayout.TextField("Find label", _labelFilter);
            if (_startMessage != null)
            {
                EditorGUILayout.HelpBox(_startMessage, _startMessageType);
                return;
            }

            int selected = Mathf.Max(0, Array.IndexOf(_labels, _label));
            _label = _labels[EditorGUILayout.Popup("Label", selected, _labels)];
            if (_built == null || _script == null)
                return;

            if (_builtWarning != null)
                EditorGUILayout.HelpBox(_builtWarning, MessageType.Warning);
            else if (_builtChoices.HasValue)
                EditorGUILayout.LabelField(PathText(_builtChoices.Value), EditorStyles.miniLabel);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Variables", EditorStyles.boldLabel);
            var values = new Dictionary<string, object>(_built.Variables);
            foreach (var pair in _overrides)
                values[pair.Key] = pair.Value;
            _startTable.Draw(_startKnown, values, (name, value) =>
            {
                _overrides[name] = value;
                StartRequestBridge.SaveOverrides(_script, _overrides);
            });
            using (new EditorGUI.DisabledScope(_overrides.Count == 0))
            {
                if (GUILayout.Button("Reset to the values on the way"))
                {
                    StartRequestBridge.SaveOverrides(_script, null);
                    GUI.FocusControl(null);
                }
            }

            EditorGUILayout.Space();
            if (GUILayout.Button("Play from label"))
                StartRequestBridge.Play(StartRequestBridge.Build(_script, _label, _overrides, out _));
        }

        internal static string PathText(int choices) => choices switch
        {
            0 => "Reached with no choices on the way.",
            1 => "Reached after 1 choice.",
            _ => $"Reached after {choices} choices.",
        };

        internal static string[] FilterLabels(IEnumerable<string> labels, string filter) =>
            labels.Where(l => string.IsNullOrEmpty(filter) || l.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();

        private void RefreshPlaying()
        {
            _runners = FindObjectsByType<NovelRunner>(FindObjectsInactive.Exclude);
            _runner = _runners.Length == 0 ? null : _runners[Mathf.Min(_runnerIndex, _runners.Length - 1)];
            _state = StoryDebugState.Capture(_runner);
            _reloadResult = LiveReload.LastResult;
            _runningKnown = _runningVariables.Find(_state.Script != null ? _state.Script.Source : null);
        }

        private void DrawPlaying()
        {
            if (_state == null || _runners.Length == 0)
            {
                EditorGUILayout.HelpBox("No NovelRunner in the running scene.", MessageType.Info);
                return;
            }
            if (_runners.Length > 1)
                _runnerIndex = EditorGUILayout.Popup("Runner", Mathf.Min(_runnerIndex, _runners.Length - 1), _runners.Select(r => r != null ? r.name : "(gone)").ToArray());

            EditorGUILayout.LabelField("State", StatusText(_state.Status));
            if (_state.Status == StoryDebugStatus.NotPrepared || _state.Status == StoryDebugStatus.NoRunner)
                return;

            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("Script", _state.Script, typeof(NovelScriptAsset), false);
            if (_state.Ending != null)
                EditorGUILayout.LabelField("Ending", _state.Ending);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Position", EditorStyles.boldLabel);
            DrawPlace(_state.Script, _state.Position);

            EditorGUILayout.LabelField("gosub stack", EditorStyles.boldLabel);
            if (_state.Stack.Count == 0)
                EditorGUILayout.LabelField("empty", EditorStyles.miniLabel);
            foreach (StoryPlace place in _state.Stack)
                DrawPlace(_state.Script, place);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Variables", EditorStyles.boldLabel);
            _runningTable.Draw(_runningKnown, _state.Variables, SetRunningVariable);

            EditorGUILayout.Space();
            LiveReload.Enabled = EditorGUILayout.Toggle("Live reload", LiveReload.Enabled);
            DrawReloadResult(_reloadResult, _state.Script);
        }

        // The runner may have gone since the Layout this edit was drawn from.
        private void SetRunningVariable(string name, object value)
        {
            if (_runner != null && _runner.Context != null)
                _runner.Context.Variables.Set(name, value);
        }

        private static void DrawReloadResult(StoryReloadResult? last, NovelScriptAsset script)
        {
            if (last is not StoryReloadResult result)
                return;
            bool applied = result.Status == StoryReloadStatus.Reloaded;
            EditorGUILayout.HelpBox(result.Message, applied ? MessageType.Info : MessageType.Error);
            string path = script != null ? AssetDatabase.GetAssetPath(script) : null;
            if (result.Line > 0 && !string.IsNullOrEmpty(path) && GUILayout.Button($"Go to line {result.Line}", GUILayout.Width(120)))
                NovelScriptEditorWindow.Open(path, result.Line);
        }

        private static string StatusText(StoryDebugStatus status) => status switch
        {
            StoryDebugStatus.NotPrepared => "Not prepared",
            StoryDebugStatus.WaitingForBegin => "Waiting for Begin",
            StoryDebugStatus.Running => "Running",
            StoryDebugStatus.Finished => "Finished",
            _ => "No runner",
        };

        internal static string PlaceText(StoryPlace place)
        {
            if (place.Line == 0)
                return "end of the story";
            string label = place.Label ?? "before the first label";
            return $"{label} +{place.Offset}, line {place.Line}";
        }

        private static void DrawPlace(NovelScriptAsset script, StoryPlace place)
        {
            string path = script != null ? AssetDatabase.GetAssetPath(script) : null;
            string text = PlaceText(place);
            if (place.Line > 0 && !string.IsNullOrEmpty(path))
            {
                if (GUILayout.Button(text, EditorStyles.linkLabel))
                    NovelScriptEditorWindow.Open(path, place.Line);
            }
            else
            {
                EditorGUILayout.LabelField(text);
            }
        }
    }
}

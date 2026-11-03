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
    public class StoryDebuggerWindow : EditorWindow
    {
        private readonly VariableTableGUI _runningTable = new();
        private Vector2 _scroll;
        private int _runnerIndex;
        private readonly VariableTableGUI _startTable = new();
        [SerializeField] private NovelScriptAsset _script;
        [SerializeField] private string _label;
        private string _labelFilter = string.Empty;
        // The walk to the selected label, kept until the script or the label changes.
        private string _builtSource;
        private string _builtLabel;
        private StoryStartRequest _built;
        private string _builtWarning;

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
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (EditorApplication.isPlaying)
                DrawPlaying();
            else
                DrawStart();
            EditorGUILayout.EndScrollView();
        }

        private void DrawStart()
        {
            if (_script == null)
            {
                NovelRunner runner = FindAnyObjectByType<NovelRunner>();
                if (runner != null)
                    _script = runner.script;
            }
            _script = (NovelScriptAsset)EditorGUILayout.ObjectField("Script", _script, typeof(NovelScriptAsset), false);
            if (_script == null)
            {
                EditorGUILayout.HelpBox("Choose a script to start from one of its labels.", MessageType.Info);
                return;
            }

            NovelScript compiled;
            try
            {
                compiled = new NovelForge.Runtime.ScriptCompiler().Compile(_script.Source);
            }
            catch (ParseException e)
            {
                EditorGUILayout.HelpBox(e.Message, MessageType.Error);
                return;
            }
            if (compiled.Labels.Count == 0)
            {
                EditorGUILayout.HelpBox("This script has no labels.", MessageType.Info);
                return;
            }

            _labelFilter = EditorGUILayout.TextField("Find label", _labelFilter);
            string[] labels = FilterLabels(compiled.Labels.OrderBy(p => p.Value).Select(p => p.Key), _labelFilter);
            if (labels.Length == 0)
            {
                EditorGUILayout.HelpBox("No label matches.", MessageType.Info);
                return;
            }
            int selected = Mathf.Max(0, Array.IndexOf(labels, _label));
            _label = labels[EditorGUILayout.Popup("Label", selected, labels)];

            Dictionary<string, object> overrides = StartRequestBridge.LoadOverrides(_script);
            if (_builtSource != _script.Source || _builtLabel != _label)
            {
                _built = StartRequestBridge.Build(_script, _label, null, out _builtWarning);
                _builtSource = _script.Source;
                _builtLabel = _label;
            }
            if (_built == null)
                return;

            if (_builtWarning != null)
                EditorGUILayout.HelpBox(_builtWarning, MessageType.Warning);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Variables", EditorStyles.boldLabel);
            var values = new Dictionary<string, object>(_built.Variables);
            foreach (var pair in overrides)
                values[pair.Key] = pair.Value;
            _startTable.Draw(ScriptVariables.Find(_script.Source), values, (name, value) =>
            {
                overrides[name] = value;
                StartRequestBridge.SaveOverrides(_script, overrides);
            });
            using (new EditorGUI.DisabledScope(overrides.Count == 0))
            {
                if (GUILayout.Button("Reset to the values on the way"))
                {
                    StartRequestBridge.SaveOverrides(_script, null);
                    GUI.FocusControl(null);
                }
            }

            EditorGUILayout.Space();
            if (GUILayout.Button("Play from label"))
                StartRequestBridge.Play(StartRequestBridge.Build(_script, _label, overrides, out _));
        }

        internal static string[] FilterLabels(IEnumerable<string> labels, string filter) =>
            labels.Where(l => string.IsNullOrEmpty(filter) || l.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();

        private void DrawPlaying()
        {
            NovelRunner[] runners = FindObjectsByType<NovelRunner>(FindObjectsSortMode.InstanceID);
            if (runners.Length == 0)
            {
                EditorGUILayout.HelpBox("No NovelRunner in the running scene.", MessageType.Info);
                return;
            }
            if (runners.Length > 1)
                _runnerIndex = EditorGUILayout.Popup("Runner", Mathf.Min(_runnerIndex, runners.Length - 1), runners.Select(r => r.name).ToArray());
            NovelRunner runner = runners[Mathf.Min(_runnerIndex, runners.Length - 1)];

            StoryDebugState state = StoryDebugState.Capture(runner);
            EditorGUILayout.LabelField("State", StatusText(state.Status));
            if (state.Status == StoryDebugStatus.NotPrepared)
                return;

            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("Script", state.Script, typeof(NovelScriptAsset), false);
            if (state.Ending != null)
                EditorGUILayout.LabelField("Ending", state.Ending);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Position", EditorStyles.boldLabel);
            DrawPlace(state.Script, state.Position);

            EditorGUILayout.LabelField("gosub stack", EditorStyles.boldLabel);
            if (state.Stack.Count == 0)
                EditorGUILayout.LabelField("empty", EditorStyles.miniLabel);
            foreach (StoryPlace place in state.Stack)
                DrawPlace(state.Script, place);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Variables", EditorStyles.boldLabel);
            _runningTable.Draw(ScriptVariables.Find(state.Script != null ? state.Script.Source : null), state.Variables,
                (name, value) => runner.Context.Variables.Set(name, value));

            EditorGUILayout.Space();
            LiveReload.Enabled = EditorGUILayout.Toggle("Live reload", LiveReload.Enabled);
            DrawReloadResult(state.Script);
        }

        private static void DrawReloadResult(NovelScriptAsset script)
        {
            if (LiveReload.LastResult is not StoryReloadResult result)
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

using System;
using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using NovelForge.UI;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // In Play Mode: the state of the running story, with variables editable by hand.
    public class StoryDebuggerWindow : EditorWindow
    {
        private readonly VariableTableGUI _runningTable = new();
        private Vector2 _scroll;
        private int _runnerIndex;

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
            EditorGUILayout.EndScrollView();
        }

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

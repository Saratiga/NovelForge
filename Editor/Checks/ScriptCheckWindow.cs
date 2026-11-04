using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // Runs the checks of a profile and lists what they found; a click on an issue opens the script at its line.
    public class ScriptCheckWindow : EditorWindow
    {
        private const string ProfileKey = "NovelForge.ScriptCheckWindow.Profile";

        private ScriptCheckProfile _profile;
        private ScriptCheckReport _report;
        private Vector2 _scroll;
        private readonly HashSet<ScriptIssueKind> _collapsed = new();

        [MenuItem("NovelForge/Check Script")]
        public static void Open() => GetWindow<ScriptCheckWindow>("Check Script");

        private void OnEnable()
        {
            string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(ProfileKey, string.Empty));
            if (!string.IsNullOrEmpty(path))
                _profile = AssetDatabase.LoadAssetAtPath<ScriptCheckProfile>(path);
        }

        internal static IReadOnlyList<(ScriptIssueKind Kind, IReadOnlyList<ScriptIssue> Issues)> Group(ScriptCheckReport report) =>
            ((ScriptIssueKind[])Enum.GetValues(typeof(ScriptIssueKind)))
                .Select(kind => (kind, (IReadOnlyList<ScriptIssue>)report.Issues.Where(i => i.Kind == kind).OrderBy(i => i.Line).ToList()))
                .Where(g => g.Item2.Count > 0)
                .ToList();

        internal static string Summary(ScriptCheckReport report)
        {
            string endings = report.Endings.Count == 0
                ? "none"
                : string.Join(", ", report.Endings.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => $"{e.Key} ({e.Value})"));
            return $"Endings: {endings}\n" +
                   $"Words per playthrough: min {report.MinWords}, avg {report.AverageWords}, max {report.MaxWords} " +
                   $"({report.CompletedRuns} random runs)\n" +
                   $"Reading time: about {report.ReadingMinutes} min";
        }

        private void OnGUI()
        {
            EditorGUI.BeginChangeCheck();
            _profile = (ScriptCheckProfile)EditorGUILayout.ObjectField("Profile", _profile, typeof(ScriptCheckProfile), false);
            if (EditorGUI.EndChangeCheck())
            {
                _report = null;
                EditorPrefs.SetString(ProfileKey, _profile == null ? string.Empty
                    : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_profile)));
            }

            using (new EditorGUI.DisabledScope(_profile == null))
            {
                if (GUILayout.Button("Check"))
                {
                    RunChecks();
                    // The report adds controls the layout pass of this event did not have; start a fresh pass.
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("Stamp Line Ids"))
                {
                    int count = _profile.Script != null ? LineIdStamper.StampAsset(_profile.Script) : 0;
                    Debug.Log($"NovelForge: stamped {count} line id(s).");
                    _report = null;
                    GUIUtility.ExitGUI();
                }
            }

            if (_report == null)
                return;

            EditorGUILayout.HelpBox(Summary(_report), MessageType.None);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            var groups = Group(_report);
            if (groups.Count == 0)
                EditorGUILayout.LabelField("No issues.");
            foreach (var (kind, issues) in groups)
            {
                bool open = EditorGUILayout.Foldout(!_collapsed.Contains(kind), $"{kind} ({issues.Count})", true);
                if (open) _collapsed.Remove(kind); else _collapsed.Add(kind);
                if (!open)
                    continue;
                foreach (ScriptIssue issue in issues)
                {
                    if (GUILayout.Button(issue.ToString(), EditorStyles.label) && _profile != null && _profile.Script != null)
                    {
                        AssetDatabase.OpenAsset(_profile.Script, issue.Line);
                        // Opening another window mid-OnGUI breaks this pass's layout; end it here.
                        GUIUtility.ExitGUI();
                    }
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private void RunChecks()
        {
            _report = null;
            try
            {
                EditorUtility.DisplayProgressBar("Check Script", "Walking every branch…", 0.5f);
                _report = ScriptChecker.Run(_profile);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }
    }
}

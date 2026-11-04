using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using NovelForge.UI;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // Applies an imported script to the stories running on it, in Play Mode.
    internal static class LiveReload
    {
        private const string EnabledKey = "NovelForge.LiveReload";

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(EnabledKey, true);
            set => EditorPrefs.SetBool(EnabledKey, value);
        }

        // With domain reload off, a result would otherwise carry over into the next Play.
        [InitializeOnLoadMethod]
        private static void ForgetOnLeavingPlayMode() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        internal static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode)
                LastResult = null;
        }

        // What the last applied edit did, for the Story Debugger; null until one was applied.
        public static StoryReloadResult? LastResult { get; set; }

        public static IReadOnlyList<NovelRunner> RunnersToReload(IEnumerable<NovelRunner> runners, NovelScriptAsset script, string source) =>
            runners.Where(r => r != null && r.CurrentScript == script && r.LoadedSource != source).ToList();

        // The runner logs what it refused; a success has only this line.
        public static void Apply(IEnumerable<NovelRunner> runners, NovelScriptAsset script)
        {
            foreach (NovelRunner runner in RunnersToReload(runners, script, script.Source))
            {
                StoryReloadResult result = runner.Reload(script.Source);
                if (result.Status == StoryReloadStatus.NotRunning)
                    continue;
                LastResult = result;
                if (result.Status == StoryReloadStatus.Reloaded)
                    Debug.Log($"NovelForge: {result.Message}");
            }
        }
    }

    internal sealed class LiveReloadPostprocessor : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!EditorApplication.isPlaying || !LiveReload.Enabled)
                return;
            foreach (string path in imported.Where(p => p.EndsWith(".nfscript", System.StringComparison.OrdinalIgnoreCase)))
            {
                // Importing is no place to start coroutines and touch the scene.
                string captured = path;
                EditorApplication.delayCall += () =>
                {
                    if (!EditorApplication.isPlaying)
                        return;
                    var script = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(captured);
                    if (script != null)
                        LiveReload.Apply(Object.FindObjectsByType<NovelRunner>(FindObjectsInactive.Exclude), script);
                };
            }
        }
    }
}

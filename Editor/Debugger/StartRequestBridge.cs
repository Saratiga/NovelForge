using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using NovelForge.Runtime;
using NovelForge.UI;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // Takes a start from a label across the entry into Play Mode: domain reload clears statics but not SessionState.
    // The request is erased on the way in, so a plain Play afterwards sees none.
    internal static class StartRequestBridge
    {
        private const string RequestKey = "NovelForge.StartRequest";
        private const string OverridesKeyPrefix = "NovelForge.StartOverrides.";
        // Play Mode that has not started by then never will (compile errors, a cancelled dialog): a later plain Play must
        // not pick the request up. Long enough for a domain reload on a big project.
        private static readonly TimeSpan MaxRequestAge = TimeSpan.FromMinutes(2);

        // The JSON form; numbers come back as long and double, as they do from a save.
        private sealed class Stored
        {
            public DateTime StoredAtUtc;
            public string ScriptGuid;
            public ScriptPosition Position;
            public ScriptPosition[] CallStack;
            public Dictionary<string, object> Variables;
            public SceneState Scene;
        }

        // The state a story has on reaching the label, with hand-set values on top. A label the walk cannot reach starts
        // with an empty scene and stack, and the warning says so. Null when the script does not compile.
        public static StoryStartRequest Build(NovelScriptAsset script, string label, IReadOnlyDictionary<string, object> overrides, out string warning) =>
            Build(script, label, overrides, out warning, out _);

        // choicesTaken: how many choices the walk passed on the way; null when it found no way.
        public static StoryStartRequest Build(NovelScriptAsset script, string label, IReadOnlyDictionary<string, object> overrides, out string warning, out int? choicesTaken)
        {
            warning = null;
            choicesTaken = null;
            NovelScript compiled;
            try
            {
                compiled = new NovelForge.Runtime.ScriptCompiler().Compile(script.Source);
            }
            catch (ParseException e)
            {
                warning = e.Message;
                return null;
            }

            StoryPath path = null;
            string walkFailure = null;
            try
            {
                path = StoryWalker.FindPath(compiled, label);
            }
            catch (Exception e)
            {
                walkFailure = e.Message;
            }
            choicesTaken = path?.ChoicesTaken;
            if (path == null)
                warning = $"Label '{label}' cannot be reached from the start{(walkFailure == null ? string.Empty : $" ({walkFailure})")}: the scene and the gosub stack will be empty.";

            var variables = new Dictionary<string, object>();
            if (path != null)
            {
                foreach (var pair in path.Variables)
                    variables[pair.Key] = pair.Value;
            }
            if (overrides != null)
            {
                foreach (var pair in overrides)
                    variables[pair.Key] = pair.Value;
            }

            return new StoryStartRequest
            {
                Script = script,
                Position = new ScriptPosition { Label = label, Offset = 0 },
                CallStack = path == null ? Array.Empty<ScriptPosition>() : Array.ConvertAll(path.Snapshot.CallStack, compiled.ToPosition),
                Variables = variables,
                Scene = path?.Scene ?? new SceneState(),
            };
        }

        // Only a warning: the runner may come with a scene the open one loads.
        internal static string MissingRunnerWarning() =>
            UnityEngine.Object.FindAnyObjectByType<NovelRunner>(FindObjectsInactive.Include) != null
                ? null
                : "No NovelRunner in the open scene, so a start from a label applies only if a later scene brings one.";

        public static bool Store(StoryStartRequest request) => Store(request, DateTime.UtcNow);

        // Only an asset can be found again after the domain reload on entering Play Mode.
        internal static bool Store(StoryStartRequest request, DateTime storedAtUtc)
        {
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(request.Script));
            if (string.IsNullOrEmpty(guid))
            {
                Debug.LogError($"NovelForge: script '{(request.Script != null ? request.Script.name : "none")}' is not an asset, so the story cannot start from a label.");
                return false;
            }
            SessionState.SetString(RequestKey, JsonConvert.SerializeObject(new Stored
            {
                StoredAtUtc = storedAtUtc,
                ScriptGuid = guid,
                Position = request.Position,
                CallStack = request.CallStack,
                Variables = request.Variables,
                Scene = request.Scene,
            }));
            return true;
        }

        public static StoryStartRequest Take()
        {
            string json = SessionState.GetString(RequestKey, string.Empty);
            SessionState.EraseString(RequestKey);
            if (json.Length == 0)
                return null;

            Stored stored;
            try
            {
                stored = JsonConvert.DeserializeObject<Stored>(json);
            }
            catch (JsonException e)
            {
                Debug.LogWarning($"NovelForge: ignoring a broken start request — {e.Message}");
                return null;
            }
            if (stored == null || DateTime.UtcNow - stored.StoredAtUtc > MaxRequestAge)
                return null;
            return new StoryStartRequest
            {
                Script = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(AssetDatabase.GUIDToAssetPath(stored.ScriptGuid)),
                Position = stored.Position,
                CallStack = stored.CallStack,
                Variables = stored.Variables,
                Scene = stored.Scene,
            };
        }

        public static void Play(StoryStartRequest request)
        {
            if (!Store(request))
                return;
            string warning = MissingRunnerWarning();
            if (warning != null)
                Debug.LogWarning($"NovelForge: {warning}");
            EditorApplication.isPlaying = true;
        }

        // Runs before any Awake, with or without a domain reload.
        [InitializeOnEnterPlayMode]
        private static void OnEnterPlayMode() => NovelRunner.PendingStart = Take();

        // With domain reload off, a request no Prepare took would otherwise outlive this Play.
        [InitializeOnLoadMethod]
        private static void ClearOnLeavingPlayMode() => EditorApplication.playModeStateChanged += change =>
        {
            if (change == PlayModeStateChange.EnteredEditMode)
                NovelRunner.PendingStart = null;
        };

        public static void SaveOverrides(NovelScriptAsset script, IReadOnlyDictionary<string, object> overrides)
        {
            string key = OverridesKey(script);
            if (overrides == null || overrides.Count == 0)
                SessionState.EraseString(key);
            else
                SessionState.SetString(key, JsonConvert.SerializeObject(overrides));
        }

        public static Dictionary<string, object> LoadOverrides(NovelScriptAsset script)
        {
            string json = SessionState.GetString(OverridesKey(script), string.Empty);
            return json.Length == 0 ? new Dictionary<string, object>() : JsonConvert.DeserializeObject<Dictionary<string, object>>(json);
        }

        private static string OverridesKey(NovelScriptAsset script) =>
            OverridesKeyPrefix + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script));

        // The last label at or above the caret's line; null before the first one.
        public static string NearestLabelAbove(string text, int caretIndex)
        {
            string found = null;
            int lineStart = 0;
            while (lineStart <= caretIndex && lineStart <= text.Length)
            {
                int newline = text.IndexOf('\n', lineStart);
                string line = newline < 0 ? text.Substring(lineStart) : text.Substring(lineStart, newline - lineStart);
                if (DslGrammar.TryParseLabel(line.Trim(), out string name))
                    found = name;
                if (newline < 0)
                    break;
                lineStart = newline + 1;
            }
            return found;
        }
    }
}

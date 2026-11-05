using NovelForge.Runtime;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // NovelForge → Export Script Text: chooses the script, the labels and the file.
    public class ScriptDraftWindow : EditorWindow
    {
        [SerializeField] private NovelScriptAsset _script;
        [SerializeField] private string _prefix = string.Empty;
        [SerializeField] private string _title = string.Empty;
        [SerializeField] private NovelLanguage _language = NovelLanguage.English;

        [MenuItem("NovelForge/Export Script Text")]
        private static void Open()
        {
            var window = GetWindow<ScriptDraftWindow>("Export Script Text");
            if (Selection.activeObject is NovelScriptAsset selected)
                window._script = selected;
        }

        private void OnGUI()
        {
            _script = (NovelScriptAsset)EditorGUILayout.ObjectField("Script", _script, typeof(NovelScriptAsset), false);
            _prefix = EditorGUILayout.TextField("Label prefix", _prefix);
            _title = EditorGUILayout.TextField("Title", _title);
            _language = (NovelLanguage)EditorGUILayout.EnumPopup("Marks", _language);
            EditorGUILayout.HelpBox("Names come from the character library of the script's check profile; without one, the ids stay.", MessageType.None);
            using (new EditorGUI.DisabledScope(_script == null))
            {
                if (GUILayout.Button("Export"))
                {
                    Export();
                    GUIUtility.ExitGUI();
                }
            }
        }

        private void Export()
        {
            string scriptPath = AssetDatabase.GetAssetPath(_script);
            string path = EditorUtility.SaveFilePanel("Export Script Text", "", ScriptDraftExporter.DefaultFileName(scriptPath, _prefix), "md");
            if (string.IsNullOrEmpty(path))
                return;
            string title = string.IsNullOrWhiteSpace(_title) ? _script.name : _title;
            ScriptCheckProfile profile = ScriptChecker.FindProfile(_script);
            string draft = ScriptDraftExporter.Export(_script.Source, profile != null ? profile.Characters : null, _prefix, title, _language);
            ScriptDraftExporter.WriteFile(path, draft);
            Debug.Log($"NovelForge: the text of '{_script.name}' is in {path}.");
        }
    }
}

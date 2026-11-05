using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NovelForge.Runtime;
using NovelForge.UI;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // A language file with every key a novel can show: title, captions, names, endings, then the script's lines in order.
    // A key the file already holds keeps its translation, a new one gets the source text.
    public static class TranslationTemplate
    {
        // How many keys of the last Build the script no longer has; they stay, at the end.
        internal static int StaleKeys;

        [MenuItem("NovelForge/Export Translation Template")]
        private static void ExportFromMenu()
        {
            NovelSetup[] all = AssetDatabase.FindAssets("t:NovelSetup")
                .Select(guid => AssetDatabase.LoadAssetAtPath<NovelSetup>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(setup => setup != null)
                .ToArray();
            NovelSetup setup = NovelSceneBuilder.FindSetup(all, Selection.activeObject as NovelSetup, out string error);
            if (setup == null)
            {
                Debug.LogError("NovelForge: " + error);
                return;
            }
            string path = EditorUtility.SaveFilePanelInProject("Export Translation Template", "ru", "json",
                "The language file. Translations it already holds stay.", setup.ContentRoot);
            if (!string.IsNullOrEmpty(path) && Write(setup, path))
                Debug.Log($"NovelForge: the translation template is in {path}. {StaleKeys} key(s) the script no longer has stay at its end.");
        }

        // Null, with one error logged, for a script that does not compile or an existing file that is not JSON.
        public static string Build(NovelSetup setup, string existingJson)
        {
            StaleKeys = 0;
            var lines = new List<LineIdEntry>();
            try
            {
                new NovelForge.Runtime.ScriptCompiler().Compile(setup.story.Source, lines);
            }
            catch (ParseException e)
            {
                Debug.LogError($"NovelForge: no translation template — the script does not compile: {e.Message}");
                return null;
            }

            JObject existing;
            try
            {
                existing = string.IsNullOrWhiteSpace(existingJson) ? new JObject() : JObject.Parse(existingJson);
            }
            catch (JsonException e)
            {
                Debug.LogError($"NovelForge: the existing translation file could not be read, so it is left as it is — {e.Message}");
                return null;
            }

            var template = new JObject();
            void Add(string key, string source)
            {
                JToken kept = existing[key];
                template[key] = kept ?? new JValue(source ?? string.Empty);
            }

            Add("title", setup.title);
            Add("subtitle", setup.subtitle);
            NovelCaptions captions = setup.theme.captions;
            foreach (FieldInfo field in typeof(NovelCaptions).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                // A choice writes its own text over the option placeholder.
                if (field.FieldType == typeof(string) && field.Name != nameof(NovelCaptions.option))
                    Add("ui." + field.Name, (string)field.GetValue(captions));
            }
            object saveLoad = captions.saveLoad;
            foreach (FieldInfo field in typeof(SaveLoadView.Texts).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (field.FieldType == typeof(string))
                    Add("ui.saveLoad." + field.Name, (string)field.GetValue(saveLoad));
            }
            if (setup.characters != null)
            {
                foreach (CharacterDefinition character in setup.characters.characters.Where(c => c != null))
                    Add("name." + character.Id, character.DisplayName);
            }
            foreach (EndingsView.Ending ending in setup.endings ?? new EndingsView.Ending[0])
                Add("ending." + ending.id, ending.title);
            foreach (LineIdEntry line in lines)
                Add(line.Id, line.Text);

            foreach (JProperty stale in existing.Properties().Where(p => template[p.Name] == null))
            {
                template[stale.Name] = stale.Value;
                StaleKeys++;
            }
            return template.ToString(Formatting.Indented).Replace("\r\n", "\n") + "\n";
        }

        // False, with the file left as it is, when no template could be built.
        internal static bool Write(NovelSetup setup, string path)
        {
            string existing = File.Exists(path) ? File.ReadAllText(path) : null;
            string template = Build(setup, existing);
            if (template == null)
                return false;
            File.WriteAllText(path, template, new UTF8Encoding(false));
            if (path.StartsWith("Assets/", System.StringComparison.Ordinal))
                AssetDatabase.ImportAsset(path);
            return true;
        }
    }
}

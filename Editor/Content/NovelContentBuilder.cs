using System.Collections.Generic;
using System.IO;
using System.Linq;
using NovelForge.Runtime;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // Fills a novel's libraries from file names under its content root, so swapping art or audio needs no manual
    // wiring. Existing assets are updated in place and keep their GUIDs.
    public static class NovelContentBuilder
    {
        internal static readonly string[] ImageExtensions = { ".png", ".jpg" };
        internal static readonly string[] AudioExtensions = { ".ogg", ".wav", ".mp3" };

        [MenuItem("NovelForge/Rebuild Content")]
        private static void RebuildFromMenu()
        {
            NovelSetup[] all = AssetDatabase.FindAssets("t:NovelSetup")
                .Select(guid => AssetDatabase.LoadAssetAtPath<NovelSetup>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(setup => setup != null)
                .ToArray();
            NovelSetup setup = NovelSceneBuilder.FindSetup(all, Selection.activeObject as NovelSetup, out string error);
            if (setup == null)
                Debug.LogError("NovelForge: " + error);
            else
                Rebuild(setup);
        }

        public static void Rebuild(NovelSetup setup)
        {
            string root = setup != null ? setup.ContentRoot : null;
            if (root == null)
            {
                Debug.LogError("NovelForge: the content was not rebuilt — the setup is not saved as an asset, so it has no content root.");
                return;
            }

            // Files dropped in since the last import become assets here, or they would look missing below.
            // Scoped to the novel's own root: a full AssetDatabase.Refresh() cost seconds on big projects.
            // An import of the root reimports everything under it, so it runs only when a file is new.
            if (HasUnimportedFile(root))
                AssetDatabase.ImportAsset(root, ImportAssetOptions.ImportRecursive);
            string art = root + "/Art";
            string audioRoot = root + "/Audio";
            EnsureMarker(root, art, audioRoot);
            string output = root + "/Content";
            EnsureFolder(output);

            setup.characters = setup.characters != null ? setup.characters : LoadOrCreate<CharacterLibrary>(output + "/CharacterLibrary.asset", out _);
            BuildCharacters(setup.characters, art + "/Characters", output + "/Characters");

            setup.backgrounds = setup.backgrounds != null ? setup.backgrounds : LoadOrCreate<BackgroundLibrary>(output + "/BackgroundLibrary.asset", out _);
            setup.backgrounds.backgrounds = Entries<Sprite, BackgroundLibrary.Entry>(art + "/Backgrounds", ImageExtensions, setup.backgrounds.backgrounds,
                (id, sprite) => new BackgroundLibrary.Entry { id = id, sprite = sprite });
            setup.backgrounds.cgs = Entries<Sprite, BackgroundLibrary.Entry>(art + "/CG", ImageExtensions, setup.backgrounds.cgs,
                (id, sprite) => new BackgroundLibrary.Entry { id = id, sprite = sprite });
            EditorUtility.SetDirty(setup.backgrounds);

            setup.audio = setup.audio != null ? setup.audio : LoadOrCreate<AudioLibrary>(output + "/AudioLibrary.asset", out _);
            setup.audio.musicTracks = Entries<AudioClip, AudioLibrary.Entry>(audioRoot + "/Music", AudioExtensions, setup.audio.musicTracks,
                (id, clip) => new AudioLibrary.Entry { id = id, clip = clip });
            setup.audio.sfxClips = Entries<AudioClip, AudioLibrary.Entry>(audioRoot + "/Sfx", AudioExtensions, setup.audio.sfxClips,
                (id, clip) => new AudioLibrary.Entry { id = id, clip = clip });
            string voiceRoot = audioRoot + "/Voice";
            if (Directory.Exists(voiceRoot))
            {
                setup.audio.voiceClips = Entries<AudioClip, AudioLibrary.Entry>(voiceRoot, AudioExtensions, setup.audio.voiceClips,
                    (id, clip) => new AudioLibrary.Entry { id = id, clip = clip });
            }
            BuildVoiceLibraries(setup, voiceRoot, output);
            EditorUtility.SetDirty(setup.audio);

            EditorUtility.SetDirty(setup);
            AssetDatabase.SaveAssets();
        }

        // Each subfolder of Voice is one language's voice: Content/VoiceLibrary_<code>.asset holding
        // voice clips only, wired into the matching language entry of the setup.
        private static void BuildVoiceLibraries(NovelSetup setup, string voiceRoot, string output)
        {
            if (!Directory.Exists(voiceRoot))
                return;
            foreach (string directory in Directory.GetDirectories(voiceRoot).OrderBy(d => d, System.StringComparer.Ordinal))
            {
                string code = Path.GetFileName(directory);
                string folder = directory.Replace('\\', '/');
                var library = LoadOrCreate<AudioLibrary>($"{output}/VoiceLibrary_{code}.asset", out _);
                library.voiceClips = Entries<AudioClip, AudioLibrary.Entry>(folder, AudioExtensions, library.voiceClips,
                    (id, clip) => new AudioLibrary.Entry { id = id, clip = clip });
                EditorUtility.SetDirty(library);

                LanguageEntry entry = (setup.languages ?? System.Array.Empty<LanguageEntry>())
                    .FirstOrDefault(e => e != null && e.code == code);
                if (entry == null)
                {
                    Debug.LogWarning($"NovelForge: the voice folder '{folder}' matches no language in the setup — add a language with code '{code}'.");
                    continue;
                }
                if (entry.voiceLibrary == null)
                    entry.voiceLibrary = library;
            }
        }

        // A file Unity has not imported yet has no asset at its path; one it ignores (a dot file, a .meta) never will.
        private static bool HasUnimportedFile(string root)
        {
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(file);
                if (name.StartsWith(".", System.StringComparison.Ordinal) || name.EndsWith(".meta", System.StringComparison.OrdinalIgnoreCase))
                    continue;
                if (AssetDatabase.AssetPathToGUID(file.Replace('\\', '/')).Length == 0)
                    return true;
            }
            return false;
        }

        // The import rules read the marker: files imported before it existed are imported again under the rules.
        private static void EnsureMarker(string root, params string[] contentFolders)
        {
            string marker = root + "/" + NovelContentImportRules.MarkerFileName;
            if (File.Exists(marker))
                return;
            File.WriteAllText(marker, string.Empty);
            foreach (string folder in contentFolders)
            {
                if (AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.ImportAsset(folder, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            }
        }

        private static void BuildCharacters(CharacterLibrary library, string spriteFolder, string outputFolder)
        {
            if (!FolderExists(spriteFolder))
                return;

            List<(string Name, Sprite Asset)> sprites = Find<Sprite>(spriteFolder, new[] { ".png" });
            if (sprites == null)
                return;
            var poses = new SortedDictionary<string, List<CharacterDefinition.Pose>>(System.StringComparer.Ordinal);
            foreach (var (name, sprite) in sprites)
            {
                if (!ContentNaming.TryParseCharacterSprite(name, out string id, out string emotion))
                {
                    Debug.LogWarning($"NovelForge: '{name}' is not named <character>_<emotion>, skipped.");
                    continue;
                }
                if (!poses.TryGetValue(id, out var list))
                    poses[id] = list = new List<CharacterDefinition.Pose>();
                list.Add(new CharacterDefinition.Pose { emotion = emotion, sprite = sprite });
            }

            // Definitions already in the library keep their place and, with no sprites, stay: a speaker may have none.
            var definitions = new List<CharacterDefinition>(library.characters.Where(d => d != null));
            DropCaseTwins(poses, definitions, spriteFolder);
            foreach (string id in poses.Keys)
            {
                if (definitions.Any(d => d.Id == id))
                    continue;
                EnsureFolder(outputFolder);
                CharacterDefinition definition = LoadOrCreate<CharacterDefinition>($"{outputFolder}/{id}.asset", out bool created);
                if (created)
                {
                    definition.id = id;
                    definition.displayName = id;
                    Debug.LogWarning($"NovelForge: new character '{id}' from its sprites. Set its name and colour in {AssetDatabase.GetAssetPath(definition)}.");
                }
                definitions.Add(definition);
            }

            foreach (CharacterDefinition definition in definitions)
            {
                definition.poses = poses.TryGetValue(definition.Id ?? string.Empty, out var list)
                    ? list.ToArray()
                    : new CharacterDefinition.Pose[0];
                EditorUtility.SetDirty(definition);
            }
            library.characters = definitions.ToArray();
            EditorUtility.SetDirty(library);
        }

        // On Windows ids differing only in case would be one asset. An id in the library wins, then a lower-case one, then
        // the first by name; the others lose their sprites, with a warning.
        private static void DropCaseTwins(SortedDictionary<string, List<CharacterDefinition.Pose>> poses, List<CharacterDefinition> definitions, string folder)
        {
            var kept = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (CharacterDefinition definition in definitions)
                kept.Add(definition.Id ?? string.Empty);
            foreach (string id in poses.Keys.OrderBy(id => id == id.ToLowerInvariant() ? 0 : 1).ThenBy(id => id, System.StringComparer.Ordinal).ToList())
            {
                if (kept.TryGetValue(id, out string winner) && winner != id)
                {
                    Debug.LogWarning($"NovelForge: '{id}' in '{folder}' differs from '{winner}' only in case: its sprites are skipped, as on Windows both would be one asset. Rename the files.");
                    poses.Remove(id);
                    continue;
                }
                kept.Add(id);
                string problem = ContentNaming.IdProblem(id) ?? (DslGrammar.IsIdentifier(id) ? null : "is not a name a dialogue line can use: use Latin letters, digits and '_'");
                if (problem != null)
                    Debug.LogWarning($"NovelForge: character '{id}' in '{folder}' {problem}.");
            }
        }

        // A missing folder is almost always a rename or a typo, so the list it fed is kept as it is.
        private static TEntry[] Entries<TAsset, TEntry>(string folder, string[] extensions, TEntry[] current, System.Func<string, TAsset, TEntry> make)
            where TAsset : Object
        {
            if (!FolderExists(folder))
                return current;
            List<(string Name, TAsset Asset)> found = Find<TAsset>(folder, extensions);
            return found == null ? current : OnePerId(found, folder).Select(item => make(item.Name, item.Asset)).ToArray();
        }

        // An id once, whatever its case or file format: the lower-case name wins, then the first. Warns about the rest
        // and about any id a script could not name.
        private static List<(string Name, T Asset)> OnePerId<T>(List<(string Name, T Asset)> found, string folder)
        {
            var kept = new List<(string Name, T Asset)>();
            foreach (var group in found.GroupBy(item => item.Name.ToLowerInvariant()))
            {
                var items = group.ToList();
                int chosen = System.Math.Max(0, items.FindIndex(item => item.Name == group.Key));
                for (int i = 0; i < items.Count; i++)
                {
                    if (i == chosen)
                        continue;
                    string name = items[i].Name;
                    Debug.LogWarning(name == items[chosen].Name
                        ? $"NovelForge: two files in '{folder}' are named '{name}': one is skipped. Keep one format."
                        : $"NovelForge: '{name}' in '{folder}' differs from '{items[chosen].Name}' only in case: it is skipped. Rename the file.");
                }
                kept.Add(items[chosen]);
                string problem = ContentNaming.IdProblem(items[chosen].Name);
                if (problem != null)
                    Debug.LogWarning($"NovelForge: '{items[chosen].Name}' in '{folder}' {problem}.");
            }
            return kept;
        }

        // Null, and a warning, when any file did not import as an asset of this type: such a list would lose entries
        // only because of how the files were imported, so the caller keeps what it has.
        private static List<(string Name, T Asset)> Find<T>(string folder, string[] extensions) where T : Object
        {
            var found = new List<(string, T)>();
            bool allImported = true;
            IEnumerable<string> files = Directory.GetFiles(folder)
                .Where(f => extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderBy(f => f, System.StringComparer.Ordinal);
            foreach (string file in files)
            {
                string path = file.Replace('\\', '/');
                var asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset == null)
                {
                    Debug.LogWarning($"NovelForge: '{path}' did not import as {typeof(T).Name}.");
                    allImported = false;
                    continue;
                }
                found.Add((Path.GetFileNameWithoutExtension(path), asset));
            }
            if (!allImported)
                Debug.LogWarning($"NovelForge: the library list from '{folder}' is left unchanged. Reimport the folder and rebuild.");
            return allImported ? found : null;
        }

        private static bool FolderExists(string folder)
        {
            if (Directory.Exists(folder))
                return true;
            Debug.LogWarning($"NovelForge: source folder '{folder}' is missing, its library list is left unchanged.");
            return false;
        }

        private static T LoadOrCreate<T>(string path, out bool created) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            created = asset == null;
            if (asset != null)
                return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        internal static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}

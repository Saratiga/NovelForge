using System;
using System.Collections.Generic;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class NovelScriptAsset : ScriptableObject
    {
        [TextArea(10, 40)]
        public string Source;

        // The entry asset path the importer saw ("Assets/.../story.nfscript"). It is the base of
        // relative include paths, so resolving an include at runtime needs no file system.
        [SerializeField] internal string EntryPath;

        // The resolved include paths and their texts, in merge order. The importer pre-resolves them
        // so a player build carries the included content and Compile() never reads a file.
        [SerializeField] internal List<string> IncludePaths;
        [SerializeField] internal List<string> IncludeTexts;

        // Compiles the entry together with every stored included file (spec §3.9). A script without
        // includes compiles exactly like ScriptCompiler.Compile(Source).
        public NovelScript Compile() => Compile(Source, null);

        // The editor tools that stamp localization ids need the ids list; included files keep their
        // own line numbers, so the ids of their lines come from the included text.
        internal NovelScript Compile(List<LineIdEntry> ids) => Compile(Source, ids);

        // An edited entry text (NovelRunner.Reload) compiled against the includes resolved at import.
        internal NovelScript Compile(string entrySource, List<LineIdEntry> ids)
        {
            var compiler = new ScriptCompiler();
            if (IncludePaths == null || IncludePaths.Count == 0)
                return compiler.Compile(entrySource, ids);

            return compiler.Compile(IncludeResolver.Resolve(entrySource, EntryPath, LoadIncludeText), ids);
        }

        // The entry and its stored includes resolved into one statement tree with per-file sources —
        // the same merge Compile() lowers. The script checker reuses it so an include script is
        // checked as one script rather than as a lone entry whose 'include' looks like a missing file.
        internal ResolvedScript Resolve() => Resolve(Source);

        internal ResolvedScript Resolve(string entrySource) =>
            IncludeResolver.Resolve(entrySource, EntryPath, LoadIncludeText);

        // The resolver asks for a path resolved against the including file; the importer stored exactly
        // those paths, so a miss means the asset is stale and must be reimported.
        private string LoadIncludeText(string path)
        {
            int index = IndexOfInclude(path);
            if (index >= 0)
                return IncludeTexts[index];

            throw new InvalidOperationException(
                $"Included file '{path}' is not stored on script '{name}'; reimport the asset.");
        }

        private int IndexOfInclude(string path)
        {
            if (IncludePaths == null || IncludeTexts == null)
                return -1;
            for (int i = 0; i < IncludePaths.Count && i < IncludeTexts.Count; i++)
            {
                if (string.Equals(IncludePaths[i], path, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }
    }
}

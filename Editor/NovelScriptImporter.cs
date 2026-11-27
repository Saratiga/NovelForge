using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;
using NovelForge.Runtime;

namespace NovelForge.Editor
{
    // Version 4: the asset carries the resolved include paths and their texts, so the runtime compiles
    // the merged script without the file system (Ruling 18). Version 3 resolved and compiled includes
    // but stored only the entry text.
    [ScriptedImporter(4, "nfscript")]
    public class NovelScriptImporter : ScriptedImporter
    {
        internal static int ImportCountForTesting;

        public override void OnImportAsset(AssetImportContext ctx)
        {
            ImportCountForTesting++;
            ctx.DependsOnCustomDependency(NovelCommandDependency.Name);
            string source = File.ReadAllText(ctx.assetPath);

            // Every file the resolver read, including those of a script that failed to compile: the
            // dependencies are registered even on error, so fixing any included file reimports this
            // asset and clears its error by itself.
            var included = new List<string>();
            var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string LoadInclude(string path)
            {
                string text = File.ReadAllText(path);
                texts[path] = text;
                return text;
            }

            ResolvedScript resolved = null;
            try
            {
                resolved = IncludeResolver.Resolve(source, ctx.assetPath, LoadInclude, included);
                new ScriptCompiler().Compile(resolved);
            }
            catch (ParseException e)
            {
                ctx.LogImportError($"NovelForge: {e.Message}");
            }

            foreach (string file in included)
            {
                if (file == null || string.Equals(file, ctx.assetPath, StringComparison.OrdinalIgnoreCase))
                    continue;
                // A dependency is declared on source assets only; a file outside the project is read
                // at import time but cannot be tracked by the Asset Database.
                if (file.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                    ctx.DependsOnSourceAsset(file);
            }

            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.Source = source;
            asset.EntryPath = ctx.assetPath;
            // A resolve that failed leaves the lists empty: the asset still imports (and shows the
            // error), it just cannot compile until the included files are fixed and it reimports.
            if (resolved != null)
            {
                asset.IncludePaths = new List<string>(resolved.IncludedFiles);
                asset.IncludeTexts = new List<string>(resolved.IncludedFiles.Count);
                foreach (string file in resolved.IncludedFiles)
                    asset.IncludeTexts.Add(texts[file]);
            }

            ctx.AddObjectToAsset("main", asset);
            ctx.SetMainObject(asset);
        }
    }
}

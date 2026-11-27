using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;
using NovelForge.Runtime;

namespace NovelForge.Editor
{
    // Version 3: 'include' now compiles the entry together with every included file and registers
    // those files as dependencies, so changing an included file reimports the scripts that use it.
    [ScriptedImporter(3, "nfscript")]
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
            try
            {
                new ScriptCompiler().Compile(
                    IncludeResolver.Resolve(source, ctx.assetPath, File.ReadAllText, included));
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
            ctx.AddObjectToAsset("main", asset);
            ctx.SetMainObject(asset);
        }
    }
}

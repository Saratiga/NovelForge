using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NovelForge.Runtime;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // Writes each line's current localization id into the script, so inserting a line later moves no translation
    // or read mark. The ids themselves do not change.
    public static class LineIdStamper
    {
        private const string MenuPath = "NovelForge/Stamp Line Ids";

        // Throws ParseException for a script that does not compile.
        public static string Stamp(string source) => Stamp(source, out _);

        private static string Stamp(string source, out int stamped) => Stamp(Unstamped(source), source, out stamped);

        // Stamping an asset goes through the asset seam, so an entry script with 'include' compiles;
        // only the entry file's own lines are stamped (see Unstamped(NovelScriptAsset, string)).
        internal static string Stamp(NovelScriptAsset asset, string source, out int stamped) =>
            Stamp(asset == null ? Unstamped(source) : Unstamped(asset, source), source, out stamped);

        private static string Stamp(IReadOnlyList<LineIdEntry> missing, string source, out int stamped)
        {
            stamped = missing.Count;
            // Split on \n alone: a line keeps its \r, and the compiler counts lines the same way.
            string[] lines = source.Split('\n');
            // Checked first: a label may be any text, but a tag must be an identifier. Written as is, such a tag would
            // show in the line or read as another id.
            foreach (LineIdEntry entry in missing)
            {
                if (!DslGrammar.IsIdentifier(entry.Id))
                    throw new ParseException(entry.Line, $"automatic id '{entry.Id}' cannot be written as an @id: rename its label to Latin letters, digits and '_', or give the line an @id by hand.");
            }
            foreach (LineIdEntry entry in missing)
                lines[entry.Line - 1] = WithTag(lines[entry.Line - 1], entry.Id);
            return string.Join("\n", lines);
        }

        // Lines of text with no @id; throws ParseException for a script that does not compile.
        internal static IReadOnlyList<LineIdEntry> Unstamped(string source)
        {
            var ids = new List<LineIdEntry>();
            new NovelForge.Runtime.ScriptCompiler().Compile(source, ids);
            return ids.Where(e => !e.IsExplicit).ToList();
        }

        // The same lines for an asset. Its seam resolves the includes, which a bare source cannot; the
        // included files' ids are lines of those files, so they are dropped: writing them here would
        // put a tag on the wrong line of the entry file.
        private static IReadOnlyList<LineIdEntry> Unstamped(NovelScriptAsset asset, string source)
        {
            if (asset.IncludePaths == null || asset.IncludePaths.Count == 0)
                return Unstamped(source);

            var ids = new List<LineIdEntry>();
            asset.Compile(source, ids);
            return ids
                .Where(e => !e.IsExplicit && (e.File == null
                    || string.Equals(e.File, asset.EntryPath, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        // Stamps the script's file and reimports it; returns how many lines got an id. A script that does not compile
        // is left alone, with one error logged.
        public static int StampAsset(NovelScriptAsset script)
        {
            string path = AssetDatabase.GetAssetPath(script);
            try
            {
                bool byteOrderMark = StartsWithByteOrderMark(path);
                string stamped = Stamp(script, File.ReadAllText(path), out int count);
                if (count > 0)
                {
                    File.WriteAllText(path, stamped, new UTF8Encoding(byteOrderMark));
                    AssetDatabase.ImportAsset(path);
                }
                return count;
            }
            catch (Exception e) when (e is ParseException or IOException or UnauthorizedAccessException)
            {
                Debug.LogError($"NovelForge: line ids were not stamped into '{path}' — {e.Message}");
                return 0;
            }
        }

        private static bool StartsWithByteOrderMark(string path)
        {
            byte[] mark = new UTF8Encoding(true).GetPreamble();
            using FileStream file = File.OpenRead(path);
            foreach (byte expected in mark)
            {
                if (file.ReadByte() != expected)
                    return false;
            }
            return true;
        }

        [MenuItem(MenuPath, true)]
        private static bool CanStampSelection() => Selection.activeObject is NovelScriptAsset;

        [MenuItem(MenuPath)]
        private static void StampSelection()
        {
            var script = (NovelScriptAsset)Selection.activeObject;
            int count = StampAsset(script);
            Debug.Log($"NovelForge: stamped {count} line id(s) into '{script.name}'.");
        }

        private static string WithTag(string line, string id)
        {
            string lineEnd = line.EndsWith("\r") ? "\r" : string.Empty;
            string body = line.TrimEnd();
            string tag = " @" + id;
            string text = body.TrimStart();

            if (DslLinePatterns.ChoiceOptionLine.IsMatch(text))
            {
                int arrow = body.LastIndexOf("->", System.StringComparison.Ordinal);
                return body.Substring(0, arrow).TrimEnd() + tag + " " + body.Substring(arrow) + lineEnd;
            }

            // Narration has no position: a trailing "left" is its text. A word glued to what precedes it ("#left",
            // "turn-left") takes the tag after it. Otherwise the tag goes before the spaces ahead of the position,
            // which stay as they are: the segment hash reads them.
            if (!DslLinePatterns.NarrationLine.IsMatch(text))
            {
                var position = DslGrammar.TrailingPosition.Match(body);
                if (position.Success && position.Index > 0 && char.IsWhiteSpace(body[position.Index - 1]))
                {
                    int spaces = position.Index;
                    while (char.IsWhiteSpace(body[spaces - 1]))
                        spaces--;
                    return body.Insert(spaces, tag) + lineEnd;
                }
            }
            return body + tag + lineEnd;
        }
    }
}

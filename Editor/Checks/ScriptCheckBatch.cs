using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // The script checks with no editor window:
    //   unity run <project> -- -executeMethod NovelForge.Editor.ScriptCheckBatch.Run [-nf-profile <asset path>] [-nf-report <file>]
    // Exit code 0: no errors (warnings are listed). 2: the checks found errors. 3: nothing could be checked. Without
    // -nf-profile every ScriptCheckProfile under Assets is checked. Without -nf-report the report goes to the log only.
    public static class ScriptCheckBatch
    {
        public const int Clean = 0;
        public const int ErrorsFound = 2;
        public const int CouldNotCheck = 3;

        // The report's last line, which the git hook reads: a run that never got this far leaves no report.
        internal const string CleanLine = "NovelForge check: clean";
        internal const string StoppedLine = "NovelForge check: stopped";

        private const string ProfileFlag = "-nf-profile";
        private const string ReportFlag = "-nf-report";

        public static void Run() => EditorApplication.Exit(Execute(Environment.GetCommandLineArgs()));

        internal static int Execute(string[] args)
        {
            var report = new StringBuilder();
            int code;
            try
            {
                code = Check(args, report);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                report.AppendLine($"the checks failed: {e.Message}");
                code = CouldNotCheck;
            }
            report.AppendLine(code == Clean ? CleanLine : StoppedLine);
            Debug.Log(report.ToString());
            try
            {
                Write(ArgumentAfter(args, ReportFlag), report.ToString());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogException(e);
                return CouldNotCheck;
            }
            return code;
        }

        internal static string ArgumentAfter(string[] args, string flag)
        {
            int at = Array.IndexOf(args, flag);
            return at >= 0 && at + 1 < args.Length && !args[at + 1].StartsWith("-", StringComparison.Ordinal) ? args[at + 1] : null;
        }

        private static int Check(string[] args, StringBuilder report)
        {
            string named = ArgumentAfter(args, ProfileFlag);
            List<(string Path, ScriptCheckProfile Profile)> profiles = named != null ? One(named) : Every();
            if (profiles.Count == 0 || profiles.Any(p => p.Profile == null))
            {
                string what = named != null ? $"at '{named}'" : "under Assets";
                string problem = $"there is no script check profile {what}.";
                Debug.LogError("NovelForge: " + problem);
                report.AppendLine(problem);
                return CouldNotCheck;
            }

            bool errors = false;
            foreach (var (path, profile) in profiles)
            {
                ScriptCheckReport result = ScriptChecker.Run(profile);
                report.AppendLine(path);
                foreach (ScriptIssue issue in result.Issues)
                {
                    errors |= issue.IsError;
                    report.AppendLine($"  {(issue.IsError ? "error" : "warning")} {issue.Kind} {issue}");
                }
                report.AppendLine(ScriptCheckWindow.Summary(result));
            }
            return errors ? ErrorsFound : Clean;
        }

        private static List<(string, ScriptCheckProfile)> One(string path) =>
            new() { (path, AssetDatabase.LoadAssetAtPath<ScriptCheckProfile>(path)) };

        private static List<(string, ScriptCheckProfile)> Every() =>
            AssetDatabase.FindAssets("t:ScriptCheckProfile", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(path => (path, AssetDatabase.LoadAssetAtPath<ScriptCheckProfile>(path)))
                .ToList();

        private static void Write(string path, string text)
        {
            if (path == null)
                return;
            string folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }
    }
}

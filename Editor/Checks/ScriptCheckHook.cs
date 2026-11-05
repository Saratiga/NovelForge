using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace NovelForge.Editor
{
    // NovelForge → Install Script Check Hook: a local git hook that runs ScriptCheckBatch when a commit has a .nfscript.
    // It reads the report, not the exit code: no report means Unity never reached the checks (the project is open in an
    // editor, it has compile errors, or there is no 'unity' command), and that does not stop a commit.
    public static class ScriptCheckHook
    {
        private const string Marker = "# NovelForge script checks";
        private const string ReportPath = "Logs/novelforge-check.txt";

        [MenuItem("NovelForge/Install Script Check Hook")]
        private static void InstallFromMenu()
        {
            string path = Install(Directory.GetParent(Application.dataPath).FullName);
            if (path != null)
                Debug.Log($"NovelForge: the script check hook is in {path}. Delete that file to turn it off.");
        }

        // The hook's path, or null with one error logged.
        public static string Install(string projectFolder)
        {
            string root = FindRepositoryRoot(projectFolder, out string gitPath);
            if (root == null)
            {
                Debug.LogError($"NovelForge: '{projectFolder}' is not in a git repository, so it has no place for a hook.");
                return null;
            }
            string hooks = Path.Combine(CommonGitFolder(gitPath), "hooks");
            string hook = Path.Combine(hooks, "pre-commit");
            if (File.Exists(hook) && !File.ReadAllText(hook).Contains(Marker))
            {
                Debug.LogError($"NovelForge: this repository already has a pre-commit hook, left as it is: {hook}. Call the checks from it: unity run <project> -- -executeMethod NovelForge.Editor.ScriptCheckBatch.Run");
                return null;
            }
            Directory.CreateDirectory(hooks);
            File.WriteAllText(hook, Text(RelativePath(root, projectFolder)), new UTF8Encoding(false));
            MakeExecutable(hook);
            return hook;
        }

        internal static string Text(string projectInRepository)
        {
            string project = projectInRepository.Length == 0
                ? "project=\"$root\"\n"
                : $"project=\"$root\"/{Quoted(projectInRepository)}\n";
            return "#!/bin/sh\n" +
                   Marker + ", made by NovelForge > Install Script Check Hook. Delete this file to turn them off.\n" +
                   "git -c core.quotepath=off diff --cached --name-only --diff-filter=ACMR | grep -q '\\.nfscript$' || exit 0\n" +
                   "root=\"$(git rev-parse --show-toplevel)\"\n" +
                   project +
                   $"report=\"$project/{ReportPath}\"\n" +
                   "rm -f \"$report\"\n" +
                   "echo 'NovelForge: checking the script...'\n" +
                   "unity run \"$project\" --non-interactive --no-banner --timeout 900 -- " +
                   "-executeMethod NovelForge.Editor.ScriptCheckBatch.Run -nf-report \"$report\" >/dev/null 2>&1\n" +
                   "if [ ! -f \"$report\" ]; then\n" +
                   "  echo 'NovelForge: the checks did not run (is the project open in Unity, or does it have compile errors?). Committing anyway; use NovelForge > Check Script.'\n" +
                   "  exit 0\n" +
                   "fi\n" +
                   $"if tail -n 1 \"$report\" | grep -q '^{ScriptCheckBatch.CleanLine}'; then\n" +
                   "  exit 0\n" +
                   "fi\n" +
                   "cat \"$report\"\n" +
                   "echo 'NovelForge: the commit stopped. Fix the errors above, or commit with --no-verify.'\n" +
                   "exit 1\n";
        }

        private static string Quoted(string text) => "'" + text.Replace("'", "'\\''") + "'";

        // The folder holding .git, walking up from the project; gitPath is that .git, a folder or a worktree's file.
        private static string FindRepositoryRoot(string folder, out string gitPath)
        {
            for (DirectoryInfo at = new(folder); at != null; at = at.Parent)
            {
                gitPath = Path.Combine(at.FullName, ".git");
                if (Directory.Exists(gitPath) || File.Exists(gitPath))
                    return at.FullName;
            }
            gitPath = null;
            return null;
        }

        // A worktree's .git is a file pointing into the main repository, whose hooks all worktrees share.
        private static string CommonGitFolder(string gitPath)
        {
            if (Directory.Exists(gitPath))
                return gitPath;
            string line = File.ReadAllText(gitPath).Trim();
            const string prefix = "gitdir:";
            string gitDir = line.StartsWith(prefix, StringComparison.Ordinal) ? line.Substring(prefix.Length).Trim() : line;
            gitDir = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(gitPath), gitDir));
            string common = Path.Combine(gitDir, "commondir");
            return File.Exists(common) ? Path.GetFullPath(Path.Combine(gitDir, File.ReadAllText(common).Trim())) : gitDir;
        }

        private static string RelativePath(string root, string folder)
        {
            string full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, '/');
            string start = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, '/');
            return full.Length <= start.Length ? string.Empty : full.Substring(start.Length + 1).Replace('\\', '/');
        }

        private static void MakeExecutable(string path)
        {
            if (Application.platform == RuntimePlatform.WindowsEditor)
                return;
            using Process chmod = Process.Start("chmod", $"+x \"{path}\"");
            chmod?.WaitForExit();
        }
    }
}

using System.IO;
using System.Text.RegularExpressions;
using NovelForge.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Editor.Tests
{
    public class ScriptCheckBatchTests
    {
        private const string GoodStory = "label start\n> One\nend first\n";
        private const string DeadEndStory = "label start\n> One\n";
        private const string WarnedStory = "label start\nset unused = 1\n> One\nend first\n";

        private string _root;
        private string _report;

        [SetUp]
        public void SetUp()
        {
            _root = "Assets/NovelForgeBatchTest" + System.Guid.NewGuid().ToString("N").Substring(0, 8);
            Directory.CreateDirectory(_root);
            AssetDatabase.Refresh();
            _report = Path.Combine(Path.GetTempPath(), "nf-report-" + System.Guid.NewGuid().ToString("N"), "report.txt");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(_root);
            string folder = Path.GetDirectoryName(_report);
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }

        private string Profile(string story, string name = "Profile")
        {
            string scriptPath = $"{_root}/{name}.nfscript";
            File.WriteAllText(scriptPath, story);
            AssetDatabase.ImportAsset(scriptPath);
            var profile = ScriptableObject.CreateInstance<ScriptCheckProfile>();
            profile.script = AssetDatabase.LoadAssetAtPath<NovelScriptAsset>(scriptPath);
            string path = $"{_root}/{name}.asset";
            AssetDatabase.CreateAsset(profile, path);
            return path;
        }

        private int Execute(string profilePath) =>
            ScriptCheckBatch.Execute(new[] { "Unity.exe", "-nf-report", _report, "-nf-profile", profilePath });

        [Test]
        public void CleanScript_IsZero_AndSaysSo()
        {
            Assert.That(Execute(Profile(GoodStory)), Is.EqualTo(ScriptCheckBatch.Clean));

            Assert.That(File.ReadAllText(_report), Does.Contain(ScriptCheckBatch.CleanLine));
        }

        [Test]
        public void ScriptWithAnError_IsTwo_AndNamesTheLine()
        {
            Assert.That(Execute(Profile(DeadEndStory)), Is.EqualTo(ScriptCheckBatch.ErrorsFound));

            string report = File.ReadAllText(_report);
            Assert.That(report, Does.Contain("DeadEnd"));
            Assert.That(report, Does.Contain("line "));
            Assert.That(report, Does.Contain(ScriptCheckBatch.StoppedLine));
        }

        [Test]
        public void ScriptThatDoesNotCompile_IsTwo()
        {
            LogAssert.Expect(LogType.Error, new Regex("Undefined label 'nowhere'"));

            Assert.That(Execute(Profile("jump nowhere\n")), Is.EqualTo(ScriptCheckBatch.ErrorsFound));

            Assert.That(File.ReadAllText(_report), Does.Contain("CompileError"));
        }

        [Test]
        public void Warnings_AreListedAndDoNotFail()
        {
            Assert.That(Execute(Profile(WarnedStory)), Is.EqualTo(ScriptCheckBatch.Clean));

            string report = File.ReadAllText(_report);
            Assert.That(report, Does.Contain("SetNeverRead"));
            Assert.That(report, Does.Contain("warning"));
        }

        [Test]
        public void ProfileThatIsNotThere_IsThree()
        {
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*no script check profile"));

            Assert.That(Execute(_root + "/Nothing.asset"), Is.EqualTo(ScriptCheckBatch.CouldNotCheck));

            Assert.That(File.ReadAllText(_report), Does.Contain(ScriptCheckBatch.StoppedLine));
        }

        [Test]
        public void NoProfileArgument_ChecksEveryProfileInTheProject()
        {
            Profile(GoodStory, "First");
            Profile(DeadEndStory, "Second");

            int code = ScriptCheckBatch.Execute(new[] { "Unity.exe", "-nf-report", _report });

            Assert.That(code, Is.EqualTo(ScriptCheckBatch.ErrorsFound));
            string report = File.ReadAllText(_report);
            Assert.That(report, Does.Contain("First"));
            Assert.That(report, Does.Contain("Second"));
        }

        [Test]
        public void NoReportArgument_StillGivesTheCode()
        {
            string profile = Profile(GoodStory);

            Assert.That(ScriptCheckBatch.Execute(new[] { "Unity.exe", "-nf-profile", profile }), Is.EqualTo(ScriptCheckBatch.Clean));
        }

        [Test]
        public void ReportThatCannotBeWritten_IsThree()
        {
            string profile = Profile(GoodStory);
            string file = Path.Combine(Path.GetTempPath(), "nf-report-file-" + System.Guid.NewGuid().ToString("N"));
            File.WriteAllText(file, "a file where a folder should be");
            LogAssert.Expect(LogType.Exception, new Regex("IOException|UnauthorizedAccess|DirectoryNotFound"));
            try
            {
                int code = ScriptCheckBatch.Execute(new[] { "Unity.exe", "-nf-report", Path.Combine(file, "report.txt"), "-nf-profile", profile });

                Assert.That(code, Is.EqualTo(ScriptCheckBatch.CouldNotCheck));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public void ArgumentAfter_ReadsTheValue()
        {
            var args = new[] { "a", "-x", "1", "-y" };

            Assert.That(ScriptCheckBatch.ArgumentAfter(args, "-x"), Is.EqualTo("1"));
            Assert.That(ScriptCheckBatch.ArgumentAfter(args, "-y"), Is.Null);
            Assert.That(ScriptCheckBatch.ArgumentAfter(args, "-z"), Is.Null);
        }
    }

    public class ScriptCheckHookTests
    {
        private string _repo;

        [SetUp]
        public void SetUp() => _repo = Path.Combine(Path.GetTempPath(), "nf-hook-" + System.Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_repo))
                Directory.Delete(_repo, true);
        }

        private string Repo(string projectInside = "")
        {
            Directory.CreateDirectory(Path.Combine(_repo, ".git", "hooks"));
            string project = Path.Combine(_repo, projectInside);
            Directory.CreateDirectory(project);
            return project;
        }

        private string HookPath => Path.Combine(_repo, ".git", "hooks", "pre-commit");

        [Test]
        public void Install_WritesAHookThatNamesTheProject()
        {
            string project = Repo("Game/Unity");

            Assert.That(ScriptCheckHook.Install(project), Is.EqualTo(HookPath));

            string hook = File.ReadAllText(HookPath);
            Assert.That(hook, Does.StartWith("#!/bin/sh\n"));
            Assert.That(hook, Does.Contain("'Game/Unity'"));
            Assert.That(hook, Does.Contain(".nfscript"));
            Assert.That(hook, Does.Contain("git -c core.quotepath=off diff"), "git quotes a Cyrillic path, and the quote hides the extension");
            Assert.That(hook, Does.Contain("NovelForge.Editor.ScriptCheckBatch.Run"));
            Assert.That(hook, Does.Not.Contain("\r"));
            Assert.That(hook, Does.Contain("compile errors"), "a broken project also leaves no report");
        }

        [Test]
        public void Install_ProjectAtTheRepositoryRoot_NeedsNoSubfolder()
        {
            string project = Repo();

            ScriptCheckHook.Install(project);

            Assert.That(File.ReadAllText(HookPath), Does.Contain("project=\"$root\"\n"));
        }

        [Test]
        public void Install_TwiceOverItsOwnHook_IsFine()
        {
            string project = Repo();

            ScriptCheckHook.Install(project);

            Assert.That(ScriptCheckHook.Install(project), Is.EqualTo(HookPath));
        }

        [Test]
        public void Install_OverSomeoneElsesHook_LeavesItAndSaysSo()
        {
            string project = Repo();
            File.WriteAllText(HookPath, "#!/bin/sh\necho mine\n");
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*already has a pre-commit hook"));

            Assert.That(ScriptCheckHook.Install(project), Is.Null);

            Assert.That(File.ReadAllText(HookPath), Does.Contain("echo mine"));
        }

        [Test]
        public void Install_OutsideARepository_SaysSo()
        {
            Directory.CreateDirectory(_repo);
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*not in a git repository"));

            Assert.That(ScriptCheckHook.Install(_repo), Is.Null);
        }

        [Test]
        public void Install_InAWorktree_UsesTheMainRepositorysHooks()
        {
            Repo();
            string worktreeGit = Path.Combine(_repo, ".git", "worktrees", "side");
            Directory.CreateDirectory(worktreeGit);
            File.WriteAllText(Path.Combine(worktreeGit, "commondir"), "../..\n");
            string worktree = Path.Combine(_repo, "wt");
            Directory.CreateDirectory(worktree);
            File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: " + worktreeGit + "\n");

            Assert.That(Path.GetFullPath(ScriptCheckHook.Install(worktree)), Is.EqualTo(Path.GetFullPath(HookPath)));
        }
    }
}

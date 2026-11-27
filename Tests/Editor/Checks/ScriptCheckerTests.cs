using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor.Tests
{
    public class ScriptCheckerTests
    {
        private readonly List<Object> _created = new();
        private string _profileFolder;

        [SetUp]
        public void SetUp() => ScriptChecker.InvalidateProfileCache();

        [TearDown]
        public void TearDown()
        {
            foreach (Object obj in _created)
                Object.DestroyImmediate(obj);
            _created.Clear();
            ScriptChecker.InvalidateProfileCache();
            if (_profileFolder != null && AssetDatabase.IsValidFolder(_profileFolder))
                AssetDatabase.DeleteAsset(_profileFolder);
            _profileFolder = null;
        }

        private ScriptCheckProfile Profile(string source, int randomRuns = 50)
        {
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.Source = source;
            var profile = ScriptableObject.CreateInstance<ScriptCheckProfile>();
            profile.script = asset;
            profile.randomRuns = randomRuns;
            _created.Add(asset);
            _created.Add(profile);
            return profile;
        }

        // A profile whose script was imported with stored includes (as NovelScriptImporter leaves it).
        private ScriptCheckProfile ProfileWithInclude(string source, string entryPath,
            params (string path, string text)[] includes)
        {
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.Source = source;
            asset.EntryPath = entryPath;
            asset.IncludePaths = new List<string>();
            asset.IncludeTexts = new List<string>();
            foreach ((string path, string text) in includes)
            {
                asset.IncludePaths.Add(path);
                asset.IncludeTexts.Add(text);
            }
            var profile = ScriptableObject.CreateInstance<ScriptCheckProfile>();
            profile.script = asset;
            profile.randomRuns = 10;
            _created.Add(asset);
            _created.Add(profile);
            return profile;
        }

        [Test]
        public void UnstampedLine_NotReportedByDefault()
        {
            ScriptCheckReport report = ScriptChecker.Run(Profile("label a\n> one\nend good\n"));

            Assert.That(report.Issues.Any(i => i.Kind == ScriptIssueKind.UnstampedLine), Is.False);
        }

        [Test]
        public void UnstampedLine_OneForEachLineWithoutAnId_WhenRequired()
        {
            ScriptCheckProfile profile = Profile("label a\n> one\n> two @mine\nchoice\n\"Yes\" -> b\nlabel b\nend good\n");
            profile.requireLineIds = true;

            List<ScriptIssue> found = ScriptChecker.Run(profile).Issues.Where(i => i.Kind == ScriptIssueKind.UnstampedLine).ToList();

            Assert.That(found.Select(i => i.Line), Is.EqualTo(new[] { 2, 5 }));
            Assert.That(found.All(i => !i.IsError), Is.True);
        }

        [Test]
        public void NullProfile_OneCompileErrorAtLineZero()
        {
            ScriptCheckReport report = ScriptChecker.Run(null);

            Assert.That(report.Issues.Single().Kind, Is.EqualTo(ScriptIssueKind.CompileError));
            Assert.That(report.Issues.Single().Line, Is.EqualTo(0));
        }

        [Test]
        public void ProfileWithoutScript_Same()
        {
            var profile = ScriptableObject.CreateInstance<ScriptCheckProfile>();
            _created.Add(profile);

            ScriptCheckReport report = ScriptChecker.Run(profile);

            Assert.That(report.Issues.Single().Kind, Is.EqualTo(ScriptIssueKind.CompileError));
            Assert.That(report.Endings, Is.Empty);
        }

        [Test]
        public void CompileError_IsTheOnlyIssue()
        {
            ScriptCheckReport report = ScriptChecker.Run(Profile("label start\nbg nowhere\nend good bad\n"));

            ScriptIssue issue = report.Issues.Single();
            Assert.That(issue.Kind, Is.EqualTo(ScriptIssueKind.CompileError));
            Assert.That(issue.Line, Is.EqualTo(3));
            Assert.That(report.Endings, Is.Empty);
        }

        [Test]
        public void BrokenReferenceAndUnreachableLabel_AtTheLabelLine()
        {
            // The compiler rejects a jump to a missing label, so the graph check sees a broken gosub inside a
            // choice-free block only when the compiler accepts it; an unreachable label is the case here.
            ScriptCheckReport report = ScriptChecker.Run(Profile(
                "label start\n" +   // 1
                "> A\n" +           // 2
                "end a\n" +         // 3
                "\n" +              // 4
                "// orphan\n" +     // 5
                "label orphan\n" +  // 6
                "> B\n" +           // 7
                "end b\n"));        // 8

            ScriptIssue unreachable = report.Issues.Single(i => i.Kind == ScriptIssueKind.UnreachableLabel);
            Assert.That(unreachable.Line, Is.EqualTo(6));
            StringAssert.Contains("orphan", unreachable.Message);
        }

        [Test]
        public void CleanScript_EndingsAndWords()
        {
            ScriptCheckProfile profile = Profile(
                "label start\n" +
                "> Раз два.\n" +
                "choice\n" +
                "\"Влево\" -> a\n" +
                "\"Вправо\" -> b\n" +
                "label a\n" +
                "> Три.\n" +
                "end a\n" +
                "label b\n" +
                "> Три четыре пять.\n" +
                "end b\n", randomRuns: 40);
            profile.wordsPerMinute = 1;

            ScriptCheckReport report = ScriptChecker.Run(profile);

            Assert.That(report.Issues, Is.Empty, string.Join("\n", report.Issues));
            Assert.That(report.Endings.Keys, Is.EquivalentTo(new[] { "a", "b" }));
            Assert.That(report.Endings.Values.Sum(), Is.EqualTo(report.CompletedRuns));
            Assert.That(report.CompletedRuns, Is.EqualTo(40));
            Assert.That(report.MinWords, Is.EqualTo(3));
            Assert.That(report.MaxWords, Is.EqualTo(5));
            Assert.That(report.ReadingMinutes, Is.EqualTo(report.AverageWords));
        }

        [Test]
        public void EndingFoundByWalkButNeverByRandomRuns_StillListedWithZero()
        {
            ScriptCheckReport report = ScriptChecker.Run(Profile(
                "label start\nchoice\n\"A\" -> a\n\"B\" -> b\nlabel a\nend a\nlabel b\nend b\n", randomRuns: 0));

            Assert.That(report.Endings.Keys, Is.EquivalentTo(new[] { "a", "b" }));
            Assert.That(report.Endings.Values, Is.All.EqualTo(0));
        }

        [Test]
        public void SameDeadEndOnManyPaths_ReportedOnce()
        {
            // Every choice combination falls off the end at the same line, with different variables each time.
            ScriptCheckReport report = ScriptChecker.Run(Profile(
                "label start\n" +
                "set x = 0\nset y = 0\n" +
                "choice\n\"A\" -> a1\n\"B\" -> b1\n" +
                "label a1\nset x += 1\nlabel b1\n" +
                "choice\n\"A\" -> a2\n\"B\" -> b2\n" +
                "label a2\nset y += 1\nlabel b2\n" +
                "if x > 5\nend never\nendif\n" +
                "if y > 5\nend never\nendif\n" +
                "> Обрыв.\n"));

            Assert.That(report.Issues.Count(i => i.Kind == ScriptIssueKind.DeadEnd), Is.EqualTo(1));
        }

        [Test]
        public void IssuesAreOrderedByLine()
        {
            // The graph's unreachable label (line 4) sorts before the walker's dead end (line 8).
            ScriptCheckReport report = ScriptChecker.Run(Profile(
                "label start\n" +    // 1
                "> x\n" +            // 2
                "jump fin\n" +       // 3
                "label orphan\n" +   // 4
                "> y\n" +            // 5
                "end a\n" +          // 6
                "label fin\n" +      // 7
                "> z\n"));           // 8

            Assert.That(report.Issues.Select(i => i.Kind),
                Is.EqualTo(new[] { ScriptIssueKind.UnreachableLabel, ScriptIssueKind.DeadEnd }));
            Assert.That(report.Issues.Select(i => i.Line), Is.EqualTo(new[] { 4, 8 }));
        }

        [TestCase(2, 3)]   // 5 words at 2 per minute: 2.5 rounds half up
        [TestCase(5, 1)]
        [TestCase(0, 0)]   // no speed set: no estimate
        public void ReadingMinutes_RoundHalfUp(int wordsPerMinute, int expected)
        {
            ScriptCheckProfile profile = Profile("label start\n> Раз два три четыре пять.\nend a\n", randomRuns: 1);
            profile.wordsPerMinute = wordsPerMinute;

            Assert.That(ScriptChecker.Run(profile).ReadingMinutes, Is.EqualTo(expected));
        }

        [Test]
        public void CompileError_MessageDoesNotRepeatTheLine()
        {
            ScriptIssue issue = ScriptChecker.Run(Profile("label start\nend\n")).Issues.Single();

            Assert.That(issue.ToString(), Does.Not.Contain("Line 2"));
            StringAssert.StartsWith("line 2: ", issue.ToString());
        }

        // An include script compiles through the asset's seam: a label defined only in an included
        // file must not read as a bogus "Undefined label" compile error (spec §5).
        [Test]
        public void Run_WithAnInclude_DoesNotReportABogusCompileError()
        {
            ScriptCheckProfile profile = ProfileWithInclude(
                "include \"chapter2.nfscript\"\nlabel start\njump chapter2\n",
                "Assets/Story/main.nfscript",
                ("Assets/Story/chapter2.nfscript", "label chapter2\n> Second\nend good\n"));

            ScriptCheckReport report = ScriptChecker.Run(profile);

            Assert.That(report.Issues, Has.None.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.CompileError));
        }

        // A line issue found in an included file points at that file, with the within-file line.
        [Test]
        public void Run_WithAnInclude_AttributesIssuesToTheirFile()
        {
            ScriptCheckProfile profile = ProfileWithInclude(
                "include \"chapter2.nfscript\"\nlabel start\njump chapter2\n",
                "Assets/Story/main.nfscript",
                ("Assets/Story/chapter2.nfscript", "label chapter2\nset orphan = 1\n> Second\nend good\n"));

            ScriptIssue issue = ScriptChecker.Run(profile).Issues
                .Single(i => i.Kind == ScriptIssueKind.SetNeverRead);

            Assert.That(issue.Line, Is.EqualTo(2));
            Assert.That(issue.File, Is.EqualTo("Assets/Story/chapter2.nfscript"));
        }

        // The quick checks resolve the edited entry against the profile's stored includes too.
        [Test]
        public void Quick_WithAnInclude_ChecksTheMergedScript()
        {
            ScriptCheckProfile profile = ProfileWithInclude(
                "include \"chapter2.nfscript\"\nlabel start\njump chapter2\n",
                "Assets/Story/main.nfscript",
                ("Assets/Story/chapter2.nfscript", "label chapter2\n> Second\nend good\n"));

            var issues = ScriptChecker.Quick("include \"chapter2.nfscript\"\nlabel start\njump chapter2\n", profile);

            Assert.That(issues, Has.None.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.CompileError));
        }

        [Test]
        public void Defaults()
        {
            var profile = ScriptableObject.CreateInstance<ScriptCheckProfile>();
            _created.Add(profile);

            Assert.That(profile.MaxLineLength, Is.EqualTo(180));
            Assert.That(profile.MaxChoiceLength, Is.EqualTo(60));
            Assert.That(profile.WordsPerMinute, Is.EqualTo(150));
            Assert.That(profile.RandomRuns, Is.EqualTo(500));
            Assert.That(profile.Seed, Is.EqualTo(1));
        }

        [Test]
        public void Quick_ACompileError_IsTheOnlyIssue()
        {
            var issues = ScriptChecker.Quick("> ok\njump nowhere\nset unused = 1\n", null);

            Assert.AreEqual(1, issues.Count);
            Assert.AreEqual(ScriptIssueKind.CompileError, issues[0].Kind);
            Assert.AreEqual(2, issues[0].Line);
        }

        [Test]
        public void Quick_WithoutAProfile_FindsGraphAndLineIssuesInLineOrder()
        {
            var issues = ScriptChecker.Quick("set unused = 1\nend good\nlabel lost\n> never\nend bad\n", null);

            CollectionAssert.AreEqual(new[] { ScriptIssueKind.SetNeverRead, ScriptIssueKind.UnreachableLabel }, issues.Select(i => i.Kind));
            CollectionAssert.AreEqual(new[] { 1, 3 }, issues.Select(i => i.Line));
        }

        [Test]
        public void Quick_WithoutAProfile_UsesTheDefaultLineLimit()
        {
            var issues = ScriptChecker.Quick("> " + new string('a', 181) + "\nend good\n", null);

            Assert.AreEqual(ScriptIssueKind.LongLine, issues.Single().Kind);
        }

        [Test]
        public void Quick_DoesNotWalkTheBranches()
        {
            var issues = ScriptChecker.Quick("> runs off the end\n", null);

            Assert.IsEmpty(issues);
        }

        [TestCase(ScriptIssueKind.CompileError, true)]
        [TestCase(ScriptIssueKind.BrokenReference, true)]
        [TestCase(ScriptIssueKind.MissingContent, true)]
        [TestCase(ScriptIssueKind.DeadEnd, true)]
        [TestCase(ScriptIssueKind.Loop, true)]
        [TestCase(ScriptIssueKind.UnreachableLabel, false)]
        [TestCase(ScriptIssueKind.ReadNeverSet, false)]
        [TestCase(ScriptIssueKind.SetNeverRead, false)]
        [TestCase(ScriptIssueKind.LongLine, false)]
        [TestCase(ScriptIssueKind.LongChoice, false)]
        public void IsError_FollowsTheKind(ScriptIssueKind kind, bool expected)
        {
            Assert.AreEqual(expected, new ScriptIssue(1, kind, "m").IsError);
        }

        [Test]
        public void Branches_AddsTheWalkToTheQuickChecks()
        {
            var issues = ScriptChecker.Branches("set unused = 1\n> runs off the end\n", null);

            CollectionAssert.AreEquivalent(new[] { ScriptIssueKind.SetNeverRead, ScriptIssueKind.DeadEnd }, issues.Select(i => i.Kind));
        }

        [Test]
        public void Branches_AnEndlessLoopWithoutChoices_IsFoundWithoutRandomRuns()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();

            var issues = ScriptChecker.Branches("label a\n> again\njump a\n", null);

            Assert.IsTrue(issues.Any(i => i.Kind == ScriptIssueKind.Loop));
            Assert.Less(watch.Elapsed.TotalSeconds, 10.0);
        }

        [Test]
        public void Branches_ACompileError_IsTheOnlyIssue()
        {
            var issues = ScriptChecker.Branches("jump nowhere\n", null);

            Assert.AreEqual(ScriptIssueKind.CompileError, issues.Single().Kind);
        }

        [Test]
        public void FindProfile_ReturnsNullWithoutOne()
        {
            var script = ScriptableObject.CreateInstance<NovelScriptAsset>();

            Assert.IsNull(ScriptChecker.FindProfile(script));
        }

        // A folder of real assets per test: FindProfile looks profiles up by the script's asset GUID.
        private string ProfileFolder
        {
            get
            {
                if (_profileFolder == null)
                {
                    _profileFolder = "Assets/Temp_ScriptCheckerProfiles" + System.Guid.NewGuid().ToString("N").Substring(0, 8);
                    AssetDatabase.CreateFolder("Assets", System.IO.Path.GetFileName(_profileFolder));
                }
                return _profileFolder;
            }
        }

        private NovelScriptAsset SavedScript(string name)
        {
            var script = ScriptableObject.CreateInstance<NovelScriptAsset>();
            AssetDatabase.CreateAsset(script, ProfileFolder + "/" + name + ".asset");
            return script;
        }

        private ScriptCheckProfile SavedProfile(string name, NovelScriptAsset script)
        {
            var profile = ScriptableObject.CreateInstance<ScriptCheckProfile>();
            profile.script = script;
            AssetDatabase.CreateAsset(profile, ProfileFolder + "/" + name + ".asset");
            return profile;
        }

        [Test]
        public void FindProfile_WithSeveralProfiles_ReturnsTheOneForTheScript()
        {
            NovelScriptAsset scriptA = SavedScript("ScriptA");
            NovelScriptAsset scriptB = SavedScript("ScriptB");
            ScriptCheckProfile profileA = SavedProfile("ProfileA", scriptA);
            ScriptCheckProfile profileB = SavedProfile("ProfileB", scriptB);

            Assert.That(ScriptChecker.FindProfile(scriptA), Is.SameAs(profileA));
            Assert.That(ScriptChecker.FindProfile(scriptB), Is.SameAs(profileB));
        }

        [Test]
        public void FindProfile_AfterTheProfileAssetIsDeleted_DoesNotReturnTheStaleOne()
        {
            NovelScriptAsset script = SavedScript("Script");
            ScriptCheckProfile profile = SavedProfile("Profile", script);
            Assert.That(ScriptChecker.FindProfile(script), Is.SameAs(profile));

            AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(profile));

            Assert.That(ScriptChecker.FindProfile(script), Is.Null);
        }

        [Test]
        public void FindProfile_AfterRepointing_RespectsTheNewScript()
        {
            NovelScriptAsset scriptA = SavedScript("ScriptA");
            NovelScriptAsset scriptB = SavedScript("ScriptB");
            ScriptCheckProfile profile = SavedProfile("Profile", scriptA);
            Assert.That(ScriptChecker.FindProfile(scriptA), Is.SameAs(profile));

            profile.script = scriptB;

            Assert.That(ScriptChecker.FindProfile(scriptA), Is.Null);
            Assert.That(ScriptChecker.FindProfile(scriptB), Is.SameAs(profile));
        }

        // The walk runs the story's commands; the player's endings and CGs must stay what the player reached.
        [Test]
        public void Run_DoesNotWriteThePlayersProgress()
        {
            string path = System.IO.Path.Combine(Application.persistentDataPath, JsonProgressStorage.FileName);
            bool existed = System.IO.File.Exists(path);
            string before = existed ? System.IO.File.ReadAllText(path) : null;

            ScriptChecker.Run(Profile("label start\ncg sea\nhide cg\nend walkthrough_only_ending\n", randomRuns: 3));

            Assert.That(System.IO.File.Exists(path), Is.EqualTo(existed));
            if (existed)
                Assert.That(System.IO.File.ReadAllText(path), Is.EqualTo(before));
        }
    }
}

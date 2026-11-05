using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace NovelForge.Editor.Tests
{
    public class NewNovelWizardTests
    {
        private string _name;
        private string Root => "Assets/" + _name;

        [SetUp]
        public void SetUp() => _name = "WizardTest" + System.Guid.NewGuid().ToString("N").Substring(0, 8);

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(Root);
            if (Directory.Exists(Root))
                Directory.Delete(Root, true);
        }

        private NewNovelOptions Options(NovelLanguage language = NovelLanguage.English) =>
            new() { name = _name, title = "The Title", language = language };

        [TestCase("")]
        [TestCase("My Novel")]
        [TestCase("Новелла")]
        [TestCase("1st")]
        [TestCase("a/b")]
        [TestCase("StreamingAssets")]
        [TestCase("streamingassets")]
        [TestCase("Resources")]
        [TestCase("Editor")]
        [TestCase("Plugins")]
        [TestCase("Gizmos")]
        [TestCase("Novel-")]
        [TestCase("Novel_")]
        public void Validate_RefusesABadName(string name)
        {
            Assert.That(NewNovelWizard.Validate(new NewNovelOptions { name = name, title = "T" }), Is.Not.Null);
        }

        [TestCase("Novel-")]
        [TestCase("Novel_")]
        public void Validate_SaysAboutTheLastCharacter(string name)
        {
            Assert.That(NewNovelWizard.Validate(new NewNovelOptions { name = name, title = "T" }), Does.Contain("end"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void Validate_RefusesAnEmptyTitle(string title)
        {
            Assert.That(NewNovelWizard.Validate(new NewNovelOptions { name = _name, title = title }), Does.Contain("title"));
        }

        [Test]
        public void Create_FailingMidWay_LeavesNothingAndCanBeRepeated()
        {
            NewNovelWizard.Maker = options =>
            {
                NewNovelWizard.CreateAssets(options);
                Assert.That(Directory.Exists(Root), Is.True);
                throw new IOException("disk full");
            };
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: the novel was not created.*disk full"));
            try
            {
                Assert.That(NewNovelWizard.Create(Options()), Is.Null);
            }
            finally
            {
                NewNovelWizard.Maker = NewNovelWizard.MakeEverything;
            }

            Assert.That(Directory.Exists(Root), Is.False);
            Assert.That(File.Exists(Root + ".meta"), Is.False);
            Assert.That(NewNovelWizard.Validate(Options()), Is.Null);
        }

        [Test]
        public void Create_RefusedToLeaveTheOpenScene_MakesNothing()
        {
            NovelSceneBuilder.AskToSaveScenes = () => false;
            try
            {
                Assert.That(NewNovelWizard.Create(Options()), Is.Null);
            }
            finally
            {
                NovelSceneBuilder.AskToSaveScenes = NovelSceneBuilder.AskUser;
            }

            Assert.That(Directory.Exists(Root), Is.False);
        }

        [Test]
        public void Build_RefusedToLeaveTheOpenScene_LeavesItOpen()
        {
            NovelSetup setup = NewNovelWizard.CreateAssets(Options());
            Scene before = SceneManager.GetActiveScene();
            NovelSceneBuilder.AskToSaveScenes = () => false;
            try
            {
                Assert.That(NovelSceneBuilder.Build(setup), Is.Null);
            }
            finally
            {
                NovelSceneBuilder.AskToSaveScenes = NovelSceneBuilder.AskUser;
            }

            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(before));
            Assert.That(File.Exists(Root + "/Scenes/Main.unity"), Is.False);
        }

        [Test]
        public void BoldFont_EqualToTheRegular_NeedsNoAssetOfItsOwn()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            Assert.That(NewNovelWizard.NeedsBoldAsset(font, font), Is.False);
            Assert.That(NewNovelWizard.NeedsBoldAsset(font, null), Is.False);
        }

        [Test]
        public void WindowFields_SurviveARecompile()
        {
            var window = ScriptableObject.CreateInstance<NewNovelWizard>();
            try
            {
                var serialized = new SerializedObject(window);

                Assert.That(serialized.FindProperty("_options.name").stringValue, Is.EqualTo("MyNovel"));
                Assert.That(serialized.FindProperty("_options.title"), Is.Not.Null);
                Assert.That(serialized.FindProperty("_options.language"), Is.Not.Null);
                Assert.That(serialized.FindProperty("_options.regular"), Is.Not.Null);
                Assert.That(serialized.FindProperty("_options.bold"), Is.Not.Null);
            }
            finally
            {
                Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void Validate_RefusesAnExistingFolder()
        {
            Directory.CreateDirectory(Root);

            Assert.That(NewNovelWizard.Validate(Options()), Does.Contain(Root));
        }

        [Test]
        public void Validate_RefusesNoOptions()
        {
            Assert.That(NewNovelWizard.Validate(null), Is.Not.Null);
        }

        [Test]
        public void Validate_AcceptsAGoodName()
        {
            Assert.That(NewNovelWizard.Validate(Options()), Is.Null);
        }

        [Test]
        public void Create_WithABadName_MakesNothing()
        {
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: the novel was not created"));

            Assert.That(NewNovelWizard.Create(new NewNovelOptions { name = "My Novel", title = "T" }), Is.Null);

            Assert.That(Directory.Exists("Assets/My Novel"), Is.False);
        }

        [Test]
        public void Warning_ForRussianWithNoFont()
        {
            Assert.That(NewNovelWizard.Warning(Options(NovelLanguage.Russian)), Does.Contain("Cyrillic"));
            Assert.That(NewNovelWizard.Warning(Options(NovelLanguage.English)), Is.Null);
        }

        [TestCase("BlueRiver", "blue-river")]
        [TestCase("blue_river", "blue-river")]
        [TestCase("Story2", "story2")]
        [TestCase("MyHTMLGame", "my-htmlgame")]
        public void ScriptId_IsLowerCaseWithHyphens(string name, string expected)
        {
            Assert.That(NewNovelWizard.ScriptIdFor(name), Is.EqualTo(expected));
        }

        [TestCase(NovelLanguage.English)]
        [TestCase(NovelLanguage.Russian)]
        public void StarterScript_ReachesTwoEndings(NovelLanguage language)
        {
            NovelScript script = new NovelForge.Runtime.ScriptCompiler().Compile(NewNovelWizard.StarterScript(language));

            WalkResult result = StoryWalker.Explore(script);

            Assert.That(result.Endings, Is.EquivalentTo(new[] { "first", "second" }));
            Assert.That(result.Issues, Is.Empty);
        }

        [Test]
        public void CreateAssets_MakesTheNovelsFolders()
        {
            NewNovelWizard.CreateAssets(Options());

            foreach (string folder in new[] { "Art/Characters", "Art/Backgrounds", "Art/CG", "Audio/Music", "Audio/Sfx", "Story", "Content" })
                Assert.That(AssetDatabase.IsValidFolder(Root + "/" + folder), Is.True, folder);
            Assert.That(File.Exists(Root + "/" + NovelContentImportRules.MarkerFileName), Is.True);
        }

        [Test]
        public void CreateAssets_FillsTheSetup()
        {
            NovelSetup setup = NewNovelWizard.CreateAssets(Options());

            Assert.That(AssetDatabase.GetAssetPath(setup), Is.EqualTo(Root + "/Novel Setup.asset"));
            Assert.That(setup.title, Is.EqualTo("The Title"));
            Assert.That(setup.scriptId, Is.EqualTo(NewNovelWizard.ScriptIdFor(_name)));
            Assert.That(setup.story, Is.Not.Null);
            Assert.That(setup.theme, Is.Not.Null);
            Assert.That(setup.characters, Is.Not.Null);
            Assert.That(setup.backgrounds, Is.Not.Null);
            Assert.That(setup.audio, Is.Not.Null);
            Assert.That(setup.endings.Select(e => e.id), Is.EqualTo(new[] { "first", "second" }));
            Assert.That(NovelSceneBuilder.MissingEndings(setup), Is.Empty);
            Assert.That(setup.ContentRoot, Is.EqualTo(Root));
        }

        [Test]
        public void CreateAssets_TakesTheLanguage()
        {
            NovelSetup setup = NewNovelWizard.CreateAssets(Options(NovelLanguage.Russian));

            Assert.That(setup.theme.captions.newGame, Is.EqualTo("Новая игра"));
            Assert.That(setup.story.Source, Does.Contain("Здесь"));
        }

        [Test]
        public void CreateAssets_MakesACheckProfileWithNoErrors()
        {
            NovelSetup setup = NewNovelWizard.CreateAssets(Options());

            ScriptCheckProfile profile = ScriptChecker.FindProfile(setup.story);

            Assert.That(profile, Is.Not.Null);
            Assert.That(profile.Characters, Is.EqualTo(setup.characters));
            Assert.That(profile.RequireLineIds, Is.False);
            ScriptCheckReport report = ScriptChecker.Run(profile);
            Assert.That(report.Issues.Where(i => i.IsError), Is.Empty);
        }

        [Test]
        public void CreateAssets_ThenTheBuilder_WiresAWholeScene()
        {
            NovelSetup setup = NewNovelWizard.CreateAssets(Options());
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuiltScene built = NovelSceneBuilder.BuildIntoActiveScene(setup);

            Assert.That(built.Flow.story, Is.EqualTo(setup.story));
            Assert.That(built.Flow.endingsView.endings.Length, Is.EqualTo(2));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void Portrait_SetsTheOrientationAndStage()
        {
            NewNovelOptions options = Options();
            options.orientation = NovelOrientation.Portrait;

            NovelSetup setup = NewNovelWizard.CreateAssets(options);

            Assert.That(setup.orientation, Is.EqualTo(NovelOrientation.Portrait));
            Assert.That(setup.stageHeightUnits, Is.EqualTo(19.2f));
            Assert.That(setup.backgroundWidthUnits, Is.EqualTo(10.8f));
        }

        [Test]
        public void Landscape_KeepsTheStageDefaults()
        {
            NovelSetup setup = NewNovelWizard.CreateAssets(Options());

            Assert.That(setup.orientation, Is.EqualTo(NovelOrientation.Landscape));
            Assert.That(setup.stageHeightUnits, Is.EqualTo(10.8f));
            Assert.That(setup.backgroundWidthUnits, Is.EqualTo(19.2f));
        }

        [Test]
        public void WizardWindow_KeepsOrientationOverARecompile()
        {
            var window = ScriptableObject.CreateInstance<NewNovelWizard>();
            try
            {
                Assert.That(new SerializedObject(window).FindProperty("_options.orientation"), Is.Not.Null);
            }
            finally
            {
                Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void FontAssets_NoSourceFont_NoAsset()
        {
            Assert.That(NovelFontAssets.GetOrCreate(null, Root + "/Fonts/None SDF.asset"), Is.Null);
        }
    }
}

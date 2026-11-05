using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NovelForge.Runtime;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    // The demo scene is generated in a project that resolves uGUI and copied into Samples~, where Unity never opens
    // it: these read its text.
    public class DemoSceneTests
    {
        private static string Package => UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(NovelSceneBuilder).Assembly).resolvedPath;
        private static string Demo => Path.Combine(Package, "Samples~", "GettingStarted");

        private static string Scene => File.ReadAllText(Path.Combine(Demo, "GettingStarted.unity"));

        private static string GuidOf(string metaPath) =>
            Regex.Match(File.ReadAllText(metaPath), @"guid: (\w+)").Groups[1].Value;

        [Test]
        public void HasNoMonoScriptStubs()
        {
            // A scene saved where uGUI classes do not resolve holds these instead of its references.
            Assert.That(Scene, Does.Not.Contain("--- !u!115"));
        }

        [Test]
        public void IsBuiltOnTheFlow()
        {
            string flow = GuidOf(Path.Combine(Package, "UI", "Flow", "NovelFlow.cs.meta"));

            Assert.That(Scene, Does.Contain(flow));
        }

        [Test]
        public void DemoFlowIsGone()
        {
            Assert.That(File.Exists(Path.Combine(Demo, "DemoFlow.cs")), Is.False);
        }

        [Test]
        public void SetupAndThemeShipWithTheScene()
        {
            Assert.That(File.Exists(Path.Combine(Demo, "Demo Setup.asset")), Is.True);
            Assert.That(File.Exists(Path.Combine(Demo, "Demo Theme.asset")), Is.True);
        }

        private JObject Russian => JObject.Parse(File.ReadAllText(Path.Combine(Demo, "Localization", "ru.json")));

        private static string Text(string name) => File.ReadAllText(Path.Combine(Demo, name));

        [Test]
        public void EveryLineId_IsInRuJson()
        {
            var ids = new List<LineIdEntry>();
            new NovelForge.Runtime.ScriptCompiler().Compile(File.ReadAllText(Path.Combine(Demo, "Story.nfscript")), ids);
            JObject russian = Russian;

            Assert.That(ids, Is.Not.Empty);
            Assert.That(ids.Where(e => russian[e.Id] == null).Select(e => e.Id), Is.Empty);
            Assert.That(ids.Where(e => (string)russian[e.Id] == e.Text).Select(e => e.Id), Is.Empty, "still in English");
        }

        [Test]
        public void RuJson_HasEveryCaptionKey()
        {
            JObject russian = Russian;
            var missing = typeof(NovelCaptions).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(string) && f.Name != nameof(NovelCaptions.option))
                .Select(f => "ui." + f.Name)
                .Concat(typeof(NovelForge.UI.SaveLoadView.Texts).GetFields(BindingFlags.Public | BindingFlags.Instance)
                    .Where(f => f.FieldType == typeof(string))
                    .Select(f => "ui.saveLoad." + f.Name))
                .Where(key => russian[key] == null);

            Assert.That(missing, Is.Empty);
            Assert.That((string)russian["ui.newGame"], Is.EqualTo("Новая игра"));
        }

        [Test]
        public void RuJson_HasNamesAndEnding()
        {
            JObject russian = Russian;

            Assert.That((string)russian["name.alice"], Is.EqualTo("Алиса"));
            Assert.That((string)russian["name.bob"], Is.EqualTo("Боб"));
            Assert.That((string)russian["ending.demo"], Is.Not.Empty);
            Assert.That((string)russian["title"], Is.Not.Empty);
        }

        [Test]
        public void Setup_ListsRussian()
        {
            string setup = Text("Demo Setup.asset");

            Assert.That(setup, Does.Contain("sourceLanguageCode: en"));
            Assert.That(setup, Does.Contain("code: ru"));
            Assert.That(setup, Does.Contain(GuidOf(Path.Combine(Demo, "Localization", "ru.json.meta"))));
        }

        [Test]
        public void Theme_HasFontsThatShipWithTheDemo()
        {
            string theme = Text("Demo Theme.asset");

            Assert.That(theme, Does.Contain(GuidOf(Path.Combine(Demo, "Fonts", "PTSerif-Regular SDF.asset.meta"))));
            Assert.That(theme, Does.Contain(GuidOf(Path.Combine(Demo, "Fonts", "PTSerif-Bold SDF.asset.meta"))));
            Assert.That(File.Exists(Path.Combine(Demo, "Fonts", "OFL-PTSerif.txt")), Is.True);
        }

        [Test]
        public void Scene_RunnerHasTheEntry()
        {
            Assert.That(Scene, Does.Contain("sourceLanguageCode: en"));
            Assert.That(Scene, Does.Contain("code: ru"));
            Assert.That(Scene, Does.Contain("LanguageRow"));
        }

        [Test]
        public void ReferencesTheDemosStory()
        {
            string story = GuidOf(Path.Combine(Demo, "Story.nfscript.meta"));

            Assert.That(Scene, Does.Contain(story));
        }
    }
}

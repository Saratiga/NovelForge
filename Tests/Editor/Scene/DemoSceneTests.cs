using System.IO;
using System.Text.RegularExpressions;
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

        [Test]
        public void ReferencesTheDemosStory()
        {
            string story = GuidOf(Path.Combine(Demo, "Story.nfscript.meta"));

            Assert.That(Scene, Does.Contain(story));
        }
    }
}

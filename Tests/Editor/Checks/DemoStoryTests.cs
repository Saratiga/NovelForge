using System.IO;
using System.Linq;
using NovelForge.Runtime;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    // The sample is not imported (Samples~), so its story is read straight from the package folder.
    public class DemoStoryTests
    {
        [Test]
        public void DemoStory_CompilesAndEveryBranchEnds()
        {
            string root = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(StoryWalker).Assembly).resolvedPath;
            string source = File.ReadAllText(Path.Combine(root, "Samples~", "GettingStarted", "Story.nfscript"));

            WalkResult result = StoryWalker.Explore(new ScriptCompiler().Compile(source));

            Assert.That(result.Issues, Is.Empty, string.Join("\n", result.Issues));
            Assert.That(result.Endings, Is.Not.Empty);
        }
    }
}

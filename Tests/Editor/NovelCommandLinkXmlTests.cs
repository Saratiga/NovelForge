using System.IO;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class NovelCommandLinkXmlTests
    {
        [Test]
        public void GeneratedLinkXml_PreservesEveryNovelCommandTypeWholesale()
        {
            string path = new NovelCommandLinkXml().GenerateAdditionalLinkXmlFile(null, null);
            string xml = File.ReadAllText(path);

            // Editor-only and test assemblies never reach the player; the linker must skip them.
            StringAssert.Contains("<assembly fullname=\"NovelForge.Editor.Tests\" ignoreIfMissing=\"1\">", xml);
            StringAssert.Contains("<assembly fullname=\"NovelForge.Runtime.Tests\" ignoreIfMissing=\"1\">", xml);
            StringAssert.Contains("<type fullname=\"NovelForge.Editor.Tests.TestEditorCommand\" preserve=\"all\" />", xml);
            StringAssert.Contains("<type fullname=\"NovelForge.Runtime.Tests.TestPingCommand\" preserve=\"all\" />", xml);
        }

        // A build may run with another current folder; Temp belongs to the project.
        [Test]
        public void TheFileGoesUnderTheProject_WhateverTheCurrentFolder()
        {
            string project = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
            string current = System.Environment.CurrentDirectory;
            try
            {
                System.Environment.CurrentDirectory = Path.GetTempPath();

                string path = new NovelCommandLinkXml().GenerateAdditionalLinkXmlFile(null, null);

                StringAssert.StartsWith(project, Path.GetFullPath(path));
            }
            finally
            {
                System.Environment.CurrentDirectory = current;
            }
        }

        [Test]
        public void XmlName_EscapesWhatXmlReserves()
        {
            Assert.AreEqual("A&lt;B&gt;&amp;C", NovelCommandLinkXml.XmlName("A<B>&C"));
        }
    }
}

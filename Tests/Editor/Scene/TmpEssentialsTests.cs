using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace NovelForge.Editor.Tests
{
    public class TmpEssentialsTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "NovelForgeTmpEssentials_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_root, true);

        private static void TarEntry(Stream tar, string name, byte[] body)
        {
            var header = new byte[512];
            Encoding.ASCII.GetBytes(name).CopyTo(header, 0);
            Encoding.ASCII.GetBytes(System.Convert.ToString(body.Length, 8).PadLeft(11, '0')).CopyTo(header, 124);
            header[156] = (byte)'0';
            tar.Write(header, 0, 512);
            tar.Write(body, 0, body.Length);
            tar.Write(new byte[(512 - body.Length % 512) % 512], 0, (512 - body.Length % 512) % 512);
        }

        private string Package(params (string Guid, string Path, string Asset, string Meta)[] items)
        {
            string file = System.IO.Path.Combine(_root, "test.unitypackage");
            using FileStream stream = File.Create(file);
            using var gzip = new GZipStream(stream, CompressionMode.Compress);
            foreach (var (guid, path, asset, meta) in items)
            {
                TarEntry(gzip, guid + "/pathname", Encoding.UTF8.GetBytes(path + "\n00"));
                if (asset != null)
                    TarEntry(gzip, guid + "/asset", Encoding.UTF8.GetBytes(asset));
                TarEntry(gzip, guid + "/asset.meta", Encoding.UTF8.GetBytes(meta));
            }
            gzip.Write(new byte[1024], 0, 1024);
            return file;
        }

        [Test]
        public void Extract_WritesAssetsAndMetasAtTheirPaths()
        {
            string package = Package(
                ("aaa", "Assets/Pack", null, "folder meta"),
                ("bbb", "Assets/Pack/Sub/file.txt", new string('x', 700), "file meta"));
            string target = Path.Combine(_root, "project");

            TmpEssentials.Extract(package, target);

            Assert.That(File.ReadAllText(Path.Combine(target, "Assets/Pack/Sub/file.txt")), Has.Length.EqualTo(700));
            Assert.That(File.ReadAllText(Path.Combine(target, "Assets/Pack/Sub/file.txt.meta")), Is.EqualTo("file meta"));
            Assert.That(File.ReadAllText(Path.Combine(target, "Assets/Pack.meta")), Is.EqualTo("folder meta"));
            Assert.That(Directory.Exists(Path.Combine(target, "Assets/Pack")), Is.True);
        }

        [Test]
        public void Extract_ThePathInsideThePackageCannotLeaveTheProject()
        {
            string package = Package(("ccc", "../outside.txt", "x", "m"), ("ddd", "Assets/in.txt", "y", "n"));
            string target = Path.Combine(_root, "project");

            TmpEssentials.Extract(package, target);

            Assert.That(File.Exists(Path.Combine(_root, "outside.txt")), Is.False);
            Assert.That(File.Exists(Path.Combine(target, "Assets/in.txt")), Is.True);
        }

        [Test]
        public void TheRealPackage_HoldsTheSettingsAndShaders()
        {
            string target = Path.Combine(_root, "project");

            TmpEssentials.Extract(Path.GetFullPath(TmpEssentials.PackagePath), target);

            Assert.That(File.Exists(Path.Combine(target, "Assets/TextMesh Pro/Resources/TMP Settings.asset")), Is.True);
            Assert.That(File.Exists(Path.Combine(target, "Assets/TextMesh Pro/Resources/TMP Settings.asset.meta")), Is.True);
            Assert.That(Directory.GetFiles(target, "*.shader", SearchOption.AllDirectories).Any(), Is.True);
        }
    }
}

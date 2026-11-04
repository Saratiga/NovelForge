using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEditor;

namespace NovelForge.Editor
{
    // TextMesh Pro's settings and shaders, which font assets and text need. AssetDatabase.ImportPackage only queues
    // the import, too late for the wizard's next line and never in a batch run, so the package is unpacked directly:
    // a .unitypackage is a gzipped tar of <guid>/pathname, <guid>/asset and <guid>/asset.meta.
    internal static class TmpEssentials
    {
        internal const string PackagePath = "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";

        public static void EnsureImported()
        {
            if (AssetDatabase.FindAssets("t:TMP_Settings").Length > 0)
                return;
            Extract(Path.GetFullPath(PackagePath), Path.GetFullPath("."));
            AssetDatabase.Refresh();
        }

        internal static void Extract(string packageFile, string projectRoot)
        {
            var items = new Dictionary<string, Dictionary<string, byte[]>>();
            using (FileStream file = File.OpenRead(packageFile))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            {
                foreach (var (name, body) in ReadTar(gzip))
                {
                    int slash = name.IndexOf('/');
                    if (slash <= 0)
                        continue;
                    string guid = name.Substring(0, slash);
                    if (!items.TryGetValue(guid, out var parts))
                        items[guid] = parts = new Dictionary<string, byte[]>();
                    parts[name.Substring(slash + 1)] = body;
                }
            }

            string root = Path.GetFullPath(projectRoot) + Path.DirectorySeparatorChar;
            foreach (var parts in items.Values)
            {
                if (!parts.TryGetValue("pathname", out byte[] pathBytes))
                    continue;
                string relative = Encoding.UTF8.GetString(pathBytes).Split('\n')[0].Trim();
                string path = Path.GetFullPath(Path.Combine(root, relative));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    continue;

                Directory.CreateDirectory(parts.ContainsKey("asset") ? Path.GetDirectoryName(path) : path);
                if (parts.TryGetValue("asset", out byte[] asset))
                    File.WriteAllBytes(path, asset);
                if (parts.TryGetValue("asset.meta", out byte[] meta))
                    File.WriteAllBytes(path + ".meta", meta);
            }
        }

        private static IEnumerable<(string Name, byte[] Body)> ReadTar(Stream tar)
        {
            var header = new byte[512];
            while (ReadExactly(tar, header, 512) && header[0] != 0)
            {
                string name = Encoding.ASCII.GetString(header, 0, 100).TrimEnd('\0').Replace('\\', '/');
                if (name.StartsWith("./", StringComparison.Ordinal))
                    name = name.Substring(2);
                int size = Convert.ToInt32(Encoding.ASCII.GetString(header, 124, 12).Trim('\0', ' '), 8);
                var body = new byte[size];
                ReadExactly(tar, body, size);
                int padding = (512 - size % 512) % 512;
                if (padding > 0)
                    ReadExactly(tar, new byte[padding], padding);
                // '0' or NUL is a plain file; directories and pax headers carry nothing needed here.
                if (header[156] == (byte)'0' || header[156] == 0)
                    yield return (name, body);
            }
        }

        private static bool ReadExactly(Stream stream, byte[] buffer, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, total, count - total);
                if (read == 0)
                    return false;
                total += read;
            }
            return true;
        }
    }
}

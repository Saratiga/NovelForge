using System;
using System.IO;

namespace NovelForge.Runtime
{
    // Writes a file beside its target and swaps it in whole: a write that fails or is killed midway (an autosave on
    // quit, a full disk) leaves the previous file as it was. Failures reach the caller.
    internal static class AtomicFile
    {
        public static void Write(string path, string text, Action<string, string> writeText = null, Action<string, string> replaceFile = null)
        {
            string temporary = path + ".tmp";
            try
            {
                (writeText ?? File.WriteAllText)(temporary, text);
                if (File.Exists(path))
                    Swap(temporary, path, replaceFile ?? ReplaceInPlace);
                else
                    File.Move(temporary, path);
            }
            catch (Exception)
            {
                DeleteQuietly(temporary);
                throw;
            }
        }

        private static void ReplaceInPlace(string temporary, string path) => File.Replace(temporary, path, null);

        // File.Replace is not available everywhere (some Android file systems under IL2CPP); copying over the target
        // is not atomic, but the whole new file is already on disk, so the copy is short.
        private static void Swap(string temporary, string path, Action<string, string> replaceFile)
        {
            try
            {
                replaceFile(temporary, path);
            }
            catch (Exception e) when (e is PlatformNotSupportedException || e is IOException || e is NotImplementedException)
            {
                File.Copy(temporary, path, overwrite: true);
                File.Delete(temporary);
            }
        }

        private static void DeleteQuietly(string temporary)
        {
            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch (Exception)
            {
                // Only a leftover .tmp file; the target itself is untouched.
            }
        }
    }
}

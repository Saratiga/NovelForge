using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace NovelForge.Runtime
{
    // Endings reached and CGs seen in any playthrough, as JSON in progress.json.
    public class JsonProgressStorage : IProgressStorage
    {
        public const string FileName = "progress.json";

        private readonly string _directory;
        private bool _writeErrorLogged;

        public JsonProgressStorage() : this(Application.persistentDataPath)
        {
        }

        internal JsonProgressStorage(string directory)
        {
            _directory = directory;
        }

        private string FilePath => _directory + Path.DirectorySeparatorChar + FileName;

        public ProgressData Load()
        {
            try
            {
                if (!File.Exists(FilePath))
                    return null;
                return JsonConvert.DeserializeObject<ProgressData>(File.ReadAllText(FilePath));
            }
            // Any failure at this file boundary only costs the progress, which starts empty.
            catch (Exception e)
            {
                Debug.LogWarning($"NovelForge: could not read '{FilePath}', starting with no endings or CGs — {e.Message}");
                return null;
            }
        }

        public void Save(ProgressData data)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                File.WriteAllText(FilePath, JsonConvert.SerializeObject(data));
            }
            catch (Exception e)
            {
                if (_writeErrorLogged)
                    return;
                _writeErrorLogged = true;
                Debug.LogError($"NovelForge: could not write '{FilePath}' — {e.Message}");
            }
        }
    }
}

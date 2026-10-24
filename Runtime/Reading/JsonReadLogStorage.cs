using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace NovelForge.Runtime
{
    // The read log as a JSON array of keys in read_lines.json.
    public class JsonReadLogStorage : IReadLogStorage
    {
        public const string FileName = "read_lines.json";

        private readonly string _directory;
        private bool _writeErrorLogged;

        public JsonReadLogStorage() : this(Application.persistentDataPath)
        {
        }

        internal JsonReadLogStorage(string directory)
        {
            _directory = directory;
        }

        private string FilePath => Path.Combine(_directory, FileName);

        public IEnumerable<string> Load()
        {
            if (!File.Exists(FilePath))
                return Array.Empty<string>();
            try
            {
                return JsonConvert.DeserializeObject<string[]>(File.ReadAllText(FilePath)) ?? Array.Empty<string>();
            }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"NovelForge: could not read '{FilePath}', starting with no lines read — {e.Message}");
                return Array.Empty<string>();
            }
        }

        public void Save(IReadOnlyCollection<string> keys)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                File.WriteAllText(FilePath, JsonConvert.SerializeObject(keys));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                if (_writeErrorLogged)
                    return;
                _writeErrorLogged = true;
                Debug.LogError($"NovelForge: could not write '{FilePath}' — {e.Message}");
            }
        }
    }
}

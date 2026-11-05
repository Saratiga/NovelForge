using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class LocalizationTable
    {
        private readonly Dictionary<string, string> _entries;
        private readonly HashSet<string> _warned = new();

        private LocalizationTable(Dictionary<string, string> entries)
        {
            _entries = entries;
        }

        // A key with no text in it ("key": null) counts as missing: nobody translated it.
        public bool TryGetText(string lineId, out string text) => _entries.TryGetValue(lineId, out text) && text != null;

        // Once per key: a missing line would otherwise repeat on every showing.
        public void WarnMissingOnce(string key)
        {
            if (_warned.Add(key))
                Debug.LogWarning($"NovelForge: no translation for '{key}' — falling back to source text.");
        }

        public static LocalizationTable FromJson(string json)
        {
            if (string.IsNullOrEmpty(json))
                return new LocalizationTable(new Dictionary<string, string>());

            var entries = JsonConvert.DeserializeObject<Dictionary<string, string>>(json) ?? new Dictionary<string, string>();
            return new LocalizationTable(entries);
        }
    }
}

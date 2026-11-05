using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace NovelForge.Runtime
{
    // The source language and the translations of one novel, and which of them shows now. Tables load on first use.
    public class NovelLanguages
    {
        private readonly List<LanguageOption> _available = new();
        private readonly IReadOnlyList<LanguageEntry> _entries;
        private readonly Dictionary<LanguageEntry, LocalizationTable> _tables = new();
        private readonly string _sourceCode;

        public NovelLanguages(string sourceCode, string sourceName, IReadOnlyList<LanguageEntry> entries)
        {
            _sourceCode = sourceCode;
            _entries = entries ?? Array.Empty<LanguageEntry>();
            CurrentCode = sourceCode;
            _available.Add(new LanguageOption(sourceCode, sourceName));
            foreach (LanguageEntry entry in _entries)
                _available.Add(new LanguageOption(entry.code, entry.name));
        }

        public event Action Changed;

        public IReadOnlyList<LanguageOption> Available => _available;
        public string CurrentCode { get; private set; }

        // Null for the source language, whose text is in the script, and for a translation that cannot be read.
        public LocalizationTable CurrentTable { get; private set; }

        public bool Has(string code) => Find(code) != null;

        // An unknown code changes nothing.
        public void Select(string code)
        {
            string found = Find(code);
            if (found == null || found == CurrentCode)
                return;
            CurrentCode = found;
            CurrentTable = TableOf(found);
            Changed?.Invoke();
        }

        // What to show when the player's stored pick and the system's language are these.
        public string Resolve(string stored, string system) => Find(stored) ?? Find(system) ?? _sourceCode;

        public string Text(string key, string sourceText)
        {
            if (CurrentTable == null)
                return sourceText;
            if (CurrentTable.TryGetText(key, out string translated))
                return translated;
            CurrentTable.WarnMissingOnce(key);
            return sourceText;
        }

        // The exact code first, so "pt-BR" can be chosen beside "pt"; then the same language in another form.
        private string Find(string code)
        {
            foreach (LanguageOption option in _available)
            {
                if (code != null && string.Equals(option.Code, code, StringComparison.OrdinalIgnoreCase))
                    return option.Code;
            }
            foreach (LanguageOption option in _available)
            {
                if (LanguageCodes.Same(option.Code, code))
                    return option.Code;
            }
            return null;
        }

        private LocalizationTable TableOf(string code)
        {
            foreach (LanguageEntry entry in _entries)
            {
                if (entry.code != code)
                    continue;
                if (!_tables.TryGetValue(entry, out LocalizationTable table))
                    _tables[entry] = table = Load(entry);
                return table;
            }
            return null;
        }

        // Null shows the source: an unreadable file costs that language's translation, not the game.
        private static LocalizationTable Load(LanguageEntry entry)
        {
            if (entry.file == null)
            {
                Debug.LogWarning($"NovelForge: the language '{entry.code}' has no file, showing the source text.");
                return null;
            }
            try
            {
                return LocalizationTable.FromJson(entry.file.text);
            }
            catch (JsonException e)
            {
                Debug.LogWarning($"NovelForge: the translation for '{entry.code}' could not be read, showing the source text — {e.Message}");
                return null;
            }
        }
    }
}

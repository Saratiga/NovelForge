using System;
using System.Collections.Generic;
using System.Linq;

namespace NovelForge.Runtime
{
    // What the player has read and how the story advances in this run: the mode (changed by the UI, read by
    // commands and the dialogue box), the history of shown lines and picked choices, and the read log shared
    // by every playthrough.
    public class ReadingState
    {
        private readonly string _scriptName;
        private readonly List<HistoryEntry> _history = new();
        private ReadingMode _mode;
        private int _historyLimit = 100;

        public ReadingState(string scriptName, ReadLog readLog)
        {
            _scriptName = scriptName;
            ReadLog = readLog;
        }

        public event Action<ReadingMode> ModeChanged;

        public ReadingMode Mode
        {
            get => _mode;
            set
            {
                if (_mode == value)
                    return;
                _mode = value;
                ModeChanged?.Invoke(value);
            }
        }

        public bool SkipUnread { get; set; }

        public int HistoryLimit
        {
            get => _historyLimit;
            set
            {
                _historyLimit = Math.Max(0, value);
                TrimHistory();
            }
        }

        public IReadOnlyList<HistoryEntry> History => _history;

        public ReadLog ReadLog { get; }

        public void AddHistory(HistoryEntry entry)
        {
            if (entry == null)
                return;
            _history.Add(entry);
            TrimHistory();
        }

        public void RestoreHistory(IEnumerable<HistoryEntry> entries)
        {
            // Copied first: the argument may be this very list. Nulls come from hand-edited saves.
            var kept = entries == null ? new List<HistoryEntry>() : entries.Where(e => e != null).ToList();
            _history.Clear();
            _history.AddRange(kept);
            TrimHistory();
        }

        public bool IsLineRead(string lineId) => ReadLog != null && ReadLog.IsRead(Key(lineId));

        public void MarkLineRead(string lineId) => ReadLog?.MarkRead(Key(lineId));

        private string Key(string lineId) => _scriptName + ":" + lineId;

        private void TrimHistory()
        {
            if (_history.Count > _historyLimit)
                _history.RemoveRange(0, _history.Count - _historyLimit);
        }
    }
}

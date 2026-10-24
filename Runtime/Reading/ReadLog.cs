using System.Collections.Generic;

namespace NovelForge.Runtime
{
    // Lines read in any playthrough, shared by every save. Writes are batched: Flush writes only after a change,
    // and every AutoFlushEvery new marks flush on their own, so a game killed in the background loses little.
    public class ReadLog
    {
        public const int AutoFlushEvery = 20;

        private readonly IReadLogStorage _storage;
        private readonly HashSet<string> _keys;
        private bool _dirty;
        private int _marksSinceFlush;

        public ReadLog(IReadLogStorage storage)
        {
            _storage = storage;
            _keys = new HashSet<string>(storage.Load() ?? new string[0]);
        }

        public bool IsRead(string key) => _keys.Contains(key);

        public void MarkRead(string key)
        {
            if (!_keys.Add(key))
                return;
            _dirty = true;
            if (++_marksSinceFlush >= AutoFlushEvery)
                Flush();
        }

        public void Flush()
        {
            if (!_dirty)
                return;
            _storage.Save(_keys);
            _dirty = false;
            _marksSinceFlush = 0;
        }
    }
}

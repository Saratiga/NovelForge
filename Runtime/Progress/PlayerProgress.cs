using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    // Endings reached and CGs seen in any playthrough, for galleries and endings screens. Marks are rare, so each
    // new one is written at once; a repeated mark changes nothing.
    public class PlayerProgress
    {
        private readonly IProgressStorage _storage;
        private readonly List<string> _endings = new();
        private readonly List<string> _cgs = new();

        public PlayerProgress(IProgressStorage storage)
        {
            _storage = storage;
            ProgressData stored = storage?.Load();
            AddAll(_endings, stored?.Endings);
            AddAll(_cgs, stored?.Cgs);
        }

        public event Action Changed;

        public IReadOnlyCollection<string> Endings => _endings;
        public IReadOnlyCollection<string> SeenCgs => _cgs;

        public bool HasEnding(string name) => _endings.Contains(name);
        public bool HasSeenCg(string id) => _cgs.Contains(id);

        public void MarkEnding(string name) => Mark(_endings, name);
        public void MarkCg(string id) => Mark(_cgs, id);

        private void Mark(List<string> list, string name)
        {
            if (string.IsNullOrEmpty(name) || list.Contains(name))
                return;
            list.Add(name);
            _storage?.Save(new ProgressData { Endings = new List<string>(_endings), Cgs = new List<string>(_cgs) });
            Changed?.Invoke();
        }

        private static void AddAll(List<string> target, List<string> source)
        {
            if (source == null)
                return;
            foreach (string name in source)
            {
                if (!string.IsNullOrEmpty(name) && !target.Contains(name))
                    target.Add(name);
            }
        }
    }
}

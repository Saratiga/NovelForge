using System;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    // One rollback step: everything the run needs to re-show this rest point — the pointer, the
    // call stack with gosub frames, the variables, the scene, the ending and the history.
    // In-memory only; saves keep their own format.
    public struct RollbackEntry
    {
        public int PointerIndex;
        public int[] CallStack;
        public CallFrameSnapshot[] CallFrames;
        public Dictionary<string, object> Variables;
        public SceneState Scene;
        public string Ending;
        public List<HistoryEntry> History;
    }

    // The ring of rest points the story has rested at, most recent last.
    public class RollbackBuffer
    {
        private readonly List<RollbackEntry> _entries = new();
        private int _capacity = 100;

        public int Capacity
        {
            get => _capacity;
            set
            {
                _capacity = Math.Max(0, value);
                Trim();
            }
        }

        public int Count => _entries.Count;

        // For tests.
        internal IReadOnlyList<RollbackEntry> Entries => _entries;

        public void Clear() => _entries.Clear();

        public void Capture(PlaybackSnapshot snapshot, StoryContext context)
        {
            RollbackEntry entry = Build(snapshot, context);
            // The same line re-shown after a rollback, or the same command in a loop: replace the
            // top rather than record every iteration.
            if (_entries.Count > 0 && _entries[_entries.Count - 1].PointerIndex == entry.PointerIndex)
                _entries[_entries.Count - 1] = entry;
            else
                _entries.Add(entry);
            Trim();
        }

        public bool CanRollback(int currentPointerIndex)
        {
            if (_entries.Count == 0)
                return false;
            // A single record the pointer still rests on is where the story began; nothing is before it.
            return _entries.Count > 1 || _entries[0].PointerIndex != currentPointerIndex;
        }

        public bool TryRollback(int currentPointerIndex, out RollbackEntry entry)
        {
            entry = default;
            // A no-op back — empty, or resting on the story's first line — leaves the anchor record in place.
            if (!CanRollback(currentPointerIndex))
                return false;
            RollbackEntry top = _entries[_entries.Count - 1];
            _entries.RemoveAt(_entries.Count - 1);
            // Resting on the top: the previous record is the answer and stays, so the next back goes further.
            if (top.PointerIndex == currentPointerIndex)
            {
                entry = Copy(_entries[_entries.Count - 1]);
                return true;
            }
            // Moved past the top: re-show the last point seen, and drop it so the next back goes further.
            entry = Copy(top);
            return true;
        }

        private void Trim()
        {
            if (_entries.Count > _capacity)
                _entries.RemoveRange(0, _entries.Count - _capacity);
        }

        private static RollbackEntry Build(PlaybackSnapshot snapshot, StoryContext context) => new()
        {
            PointerIndex = snapshot.PointerIndex,
            CallStack = snapshot.CallStack == null ? null : (int[])snapshot.CallStack.Clone(),
            CallFrames = CopyFrames(snapshot.CallFrames),
            Variables = ValueOps.DeepCopy(context.Variables.Export()),
            Scene = CopyScene(context.Scene),
            Ending = context.Ending,
            History = context.Reading == null ? new List<HistoryEntry>() : new List<HistoryEntry>(context.Reading.History),
        };

        // The run mutates whatever a rollback restores, so the record leaves the buffer detached.
        private static RollbackEntry Copy(RollbackEntry source) => new()
        {
            PointerIndex = source.PointerIndex,
            CallStack = source.CallStack == null ? null : (int[])source.CallStack.Clone(),
            CallFrames = CopyFrames(source.CallFrames),
            Variables = ValueOps.DeepCopy(source.Variables),
            Scene = CopyScene(source.Scene),
            Ending = source.Ending,
            History = source.History == null ? null : new List<HistoryEntry>(source.History),
        };

        private static CallFrameSnapshot[] CopyFrames(CallFrameSnapshot[] frames)
        {
            if (frames == null)
                return null;
            var copy = new CallFrameSnapshot[frames.Length];
            for (int i = 0; i < frames.Length; i++)
                copy[i] = new CallFrameSnapshot { Depth = frames[i].Depth, Variables = ValueOps.DeepCopy(frames[i].Variables) };
            return copy;
        }

        private static SceneState CopyScene(SceneState scene)
        {
            var copy = new SceneState();
            copy.CopyFrom(scene);
            return copy;
        }
    }
}

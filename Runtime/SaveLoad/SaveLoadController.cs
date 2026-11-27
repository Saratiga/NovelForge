using System;
using System.Collections.Generic;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class SaveLoadController
    {
        private readonly PlaybackController _playback;
        private readonly StoryContext _context;
        private readonly string _scriptId;
        private readonly ISaveStorage _storage;
        private readonly ISaveThumbnailSource _thumbnails;

        public SaveLoadController(PlaybackController playback, StoryContext context, string scriptId, ISaveStorage storage,
            ISaveThumbnailSource thumbnails = null)
        {
            _playback = playback;
            _context = context;
            _scriptId = scriptId;
            _storage = storage;
            _thumbnails = thumbnails;
        }

        public bool SaveTo(string slotId)
        {
            NovelScript script = _playback.Script;
            PlaybackSnapshot snapshot = _playback.CreateSnapshot();
            ScriptPosition position = script.ToPosition(snapshot.PointerIndex);
            List<CallFrameSave> callStack = SaveCallStack(script, snapshot);
            var data = new SaveData
            {
                ScriptId = _scriptId,
                Position = position,
                CallStack = callStack,
                Variables = new Dictionary<string, object>(_context.Variables.Export()),
                Scene = new SceneState(),
                Ending = _context.Ending,
                History = _context.Reading == null ? null : new List<HistoryEntry>(_context.Reading.History),
                SavedAtUtc = DateTime.UtcNow,
                PositionHash = script.SegmentHash(position),
                CallStackHashes = callStack.ConvertAll(frame => script.SegmentHash(frame.Position)).ToArray(),
                Thumbnail = CaptureThumbnail(),
            };
            data.Scene.CopyFrom(_context.Scene);
            bool saved = _storage.Save(slotId, data);
            _context.Reading?.ReadLog?.Flush();
            return saved;
        }

        // Every check LoadInto makes, the script hash included, without touching the running story.
        public SaveLoadResult Inspect(string slotId) => Check(slotId, ignoreScriptChanges: false, out _, out _, out _);

        // Any status other than Success leaves the passed-in playback/context completely
        // untouched — a corrupt or missing save must never partially clobber a running
        // session, the same "no exception, no silent partial state" principle used
        // throughout this project's error handling.
        public SaveLoadResult LoadInto(string slotId, bool ignoreScriptChanges = false)
        {
            SaveLoadResult result = Check(slotId, ignoreScriptChanges, out int pointerIndex, out int[] callStack,
                out CallFrameSnapshot[] callFrames);
            if (result.Status != SaveLoadStatus.Success)
                return result;

            SaveData data = result.Data;
            _context.Variables.Import(data.Variables);
            _context.Scene.CopyFrom(data.Scene);
            _context.Ending = data.Ending;
            _context.Reading?.RestoreHistory(data.History);
            _playback.RestoreSnapshot(new PlaybackSnapshot
            {
                PointerIndex = pointerIndex,
                CallStack = callStack,
                CallFrames = callFrames,
            });
            return result;
        }

        public bool SlotExists(string slotId) => _storage.SlotExists(slotId);

        // One saved frame per call stack entry, innermost first, carrying the locals and the caller
        // depth so a save taken inside a gosub comes back with its scope intact.
        private static List<CallFrameSave> SaveCallStack(NovelScript script, PlaybackSnapshot snapshot)
        {
            var saved = new List<CallFrameSave>(snapshot.CallStack.Length);
            for (int i = 0; i < snapshot.CallStack.Length; i++)
            {
                CallFrameSnapshot frame = snapshot.CallFrames != null && i < snapshot.CallFrames.Length
                    ? snapshot.CallFrames[i]
                    : default;
                saved.Add(new CallFrameSave
                {
                    Position = script.ToPosition(snapshot.CallStack[i]),
                    Variables = frame.Variables == null
                        ? new Dictionary<string, object>()
                        : new Dictionary<string, object>(frame.Variables),
                    Depth = frame.Depth,
                });
            }
            return saved;
        }

        private SaveLoadResult Check(string slotId, bool ignoreScriptChanges, out int pointerIndex,
            out int[] callStack, out CallFrameSnapshot[] callFrames)
        {
            pointerIndex = 0;
            callStack = Array.Empty<int>();
            callFrames = Array.Empty<CallFrameSnapshot>();
            SaveLoadResult result = _storage.Load(slotId);
            if (result.Status != SaveLoadStatus.Success)
                return result;

            SaveData data = result.Data;
            if (data.ScriptId != _scriptId)
                return new SaveLoadResult { Status = SaveLoadStatus.ScriptMismatch, Data = data, FoundSchemaVersion = data.SchemaVersion };

            NovelScript script = _playback.Script;
            List<CallFrameSave> savedStack = data.CallStack ?? new List<CallFrameSave>();
            callStack = new int[savedStack.Count];
            callFrames = new CallFrameSnapshot[savedStack.Count];
            bool resolved = script.TryResolve(data.Position, out pointerIndex);
            for (int i = 0; resolved && i < savedStack.Count; i++)
            {
                CallFrameSave frame = savedStack[i];
                // A hand-edited save can hold a null entry; it cannot be loaded, same as a bad position.
                resolved = frame != null && script.TryResolve(frame.Position, out callStack[i]);
                if (resolved)
                    callFrames[i] = new CallFrameSnapshot { Depth = frame.Depth, Variables = frame.Variables };
            }
            if (!resolved)
                return new SaveLoadResult { Status = SaveLoadStatus.Incompatible, FoundSchemaVersion = data.SchemaVersion };
            // Checked after resolving: a save whose label is gone cannot be loaded at all, not even "anyway".
            if (!ignoreScriptChanges && ScriptChangedSince(script, data))
                return new SaveLoadResult { Status = SaveLoadStatus.ScriptChanged, Data = data, FoundSchemaVersion = data.SchemaVersion };
            return result;
        }

        // Only hashes the save has are compared; a saved hash whose position no longer hashes counts as changed.
        private static bool ScriptChangedSince(NovelScript script, SaveData data)
        {
            if (data.PositionHash != null && script.SegmentHash(data.Position) != data.PositionHash)
                return true;
            if (data.CallStackHashes == null || data.CallStack == null)
                return false;
            for (int i = 0; i < data.CallStackHashes.Length && i < data.CallStack.Count; i++)
            {
                string saved = data.CallStackHashes[i];
                CallFrameSave frame = data.CallStack[i];
                if (saved != null && (frame == null || script.SegmentHash(frame.Position) != saved))
                    return true;
            }
            return false;
        }

        private byte[] CaptureThumbnail()
        {
            if (_thumbnails == null)
                return null;
            try
            {
                return _thumbnails.Capture();
            }
            catch (Exception e)
            {
                Debug.LogError($"NovelForge: could not capture a save thumbnail — {e.Message}");
                return null;
            }
        }
    }
}

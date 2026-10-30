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
            ScriptPosition[] callStack = Array.ConvertAll(snapshot.CallStack, script.ToPosition);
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
                CallStackHashes = Array.ConvertAll(callStack, script.SegmentHash),
                Thumbnail = CaptureThumbnail(),
            };
            data.Scene.CopyFrom(_context.Scene);
            bool saved = _storage.Save(slotId, data);
            _context.Reading?.ReadLog?.Flush();
            return saved;
        }

        // Every check LoadInto makes, the script hash included, without touching the running story.
        public SaveLoadResult Inspect(string slotId) => Check(slotId, ignoreScriptChanges: false, out _, out _);

        // Any status other than Success leaves the passed-in playback/context completely
        // untouched — a corrupt or missing save must never partially clobber a running
        // session, the same "no exception, no silent partial state" principle used
        // throughout this project's error handling.
        public SaveLoadResult LoadInto(string slotId, bool ignoreScriptChanges = false)
        {
            SaveLoadResult result = Check(slotId, ignoreScriptChanges, out int pointerIndex, out int[] callStack);
            if (result.Status != SaveLoadStatus.Success)
                return result;

            SaveData data = result.Data;
            _context.Variables.Import(data.Variables);
            _context.Scene.CopyFrom(data.Scene);
            _context.Ending = data.Ending;
            _context.Reading?.RestoreHistory(data.History);
            _playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = pointerIndex, CallStack = callStack });
            return result;
        }

        public bool SlotExists(string slotId) => _storage.SlotExists(slotId);

        private SaveLoadResult Check(string slotId, bool ignoreScriptChanges, out int pointerIndex, out int[] callStack)
        {
            pointerIndex = 0;
            callStack = Array.Empty<int>();
            SaveLoadResult result = _storage.Load(slotId);
            if (result.Status != SaveLoadStatus.Success)
                return result;

            SaveData data = result.Data;
            if (data.ScriptId != _scriptId)
                return new SaveLoadResult { Status = SaveLoadStatus.ScriptMismatch, Data = data, FoundSchemaVersion = data.SchemaVersion };

            NovelScript script = _playback.Script;
            ScriptPosition[] savedStack = data.CallStack ?? Array.Empty<ScriptPosition>();
            callStack = new int[savedStack.Length];
            bool resolved = script.TryResolve(data.Position, out pointerIndex);
            for (int i = 0; resolved && i < savedStack.Length; i++)
                resolved = script.TryResolve(savedStack[i], out callStack[i]);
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
            for (int i = 0; i < data.CallStackHashes.Length && i < data.CallStack.Length; i++)
            {
                string saved = data.CallStackHashes[i];
                if (saved != null && script.SegmentHash(data.CallStack[i]) != saved)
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

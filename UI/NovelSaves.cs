using System;
using System.Collections.Generic;
using NovelForge.Runtime;
using UnityEngine;

namespace NovelForge.UI
{
    /// <summary>
    /// Saving and loading for a game, created once. A <see cref="SaveLoadController"/> belongs to one run; this class
    /// builds one for whatever run the <see cref="NovelRunner"/> holds, checks a slot on its own copy of the script
    /// before touching the runner, and only then prepares a new run and restores it. A failed load from inside the
    /// game therefore leaves the running story alone. Loads do not call <see cref="NovelRunner.Begin"/>: the game
    /// switches screens first.
    /// </summary>
    public class NovelSaves
    {
        private readonly NovelRunner _runner;
        private readonly NovelScriptAsset _story;
        private readonly ISaveStorage _storage;
        private readonly string _scriptId;
        private readonly ISaveThumbnailSource _thumbnails;

        private string _compiledSource;
        private NovelScript _compiled;

        public NovelSaves(NovelRunner runner, NovelScriptAsset story, ISaveStorage storage, string scriptId,
            ISaveThumbnailSource thumbnails = null)
        {
            _runner = runner;
            _story = story;
            _storage = storage;
            _scriptId = scriptId;
            _thumbnails = thumbnails;
        }

        /// <summary>Raised after a slot was written.</summary>
        public event Action Saved;

        internal int CompileCount { get; private set; }

        public bool SlotExists(string slotId) => _storage.SlotExists(slotId);

        /// <summary>Saves the current run, with a thumbnail when a source was given. False when nothing was written.</summary>
        public bool Save(string slotId)
        {
            if (_runner == null || _runner.Playback == null || _runner.Context == null)
            {
                Debug.LogError($"NovelForge: there is no story run to save into slot '{slotId}' — call NovelRunner.Prepare first.");
                return false;
            }
            bool saved = new SaveLoadController(_runner.Playback, _runner.Context, _scriptId, _storage, _thumbnails).SaveTo(slotId);
            if (saved)
                Saved?.Invoke();
            return saved;
        }

        /// <summary>The slot's status and data (date, thumbnail) as a load would see them; changes nothing.</summary>
        public SaveLoadResult Peek(string slotId)
        {
            SaveLoadController scratch = ScratchController();
            return scratch == null
                ? new SaveLoadResult { Status = SaveLoadStatus.Incompatible, FoundSchemaVersion = -1 }
                : scratch.Inspect(slotId);
        }

        /// <summary>
        /// Checks the slot, then prepares a fresh run of the story and restores the save into it. On any status other
        /// than Success the runner keeps the run it had.
        /// </summary>
        public SaveLoadResult Load(string slotId, bool ignoreScriptChanges = false)
        {
            SaveLoadController scratch = ScratchController();
            if (scratch == null)
                return new SaveLoadResult { Status = SaveLoadStatus.Incompatible, FoundSchemaVersion = -1 };
            // Restored into a throwaway run first: the same checks as the real load, the runner untouched.
            SaveLoadResult check = scratch.LoadInto(slotId, ignoreScriptChanges);
            if (check.Status != SaveLoadStatus.Success)
                return check;

            _runner.Prepare(_story);
            if (_runner.Playback == null)
                return new SaveLoadResult { Status = SaveLoadStatus.Incompatible, FoundSchemaVersion = -1 };
            return new SaveLoadController(_runner.Playback, _runner.Context, _scriptId, _storage, _thumbnails)
                .LoadInto(slotId, ignoreScriptChanges);
        }

        /// <summary>
        /// The slot of this story saved last; slots without a date (saved before 0.4.0) come after dated ones, and
        /// slots that do not read, belong to another story or point at a place the story no longer has are skipped.
        /// A save made before a script edit counts: a load reports <see cref="SaveLoadStatus.ScriptChanged"/>.
        /// Null when there is none.
        /// </summary>
        public string LatestSlot(IEnumerable<string> slotIds)
        {
            string latest = null;
            DateTime? latestDate = null;
            foreach (string slotId in slotIds)
            {
                if (!_storage.SlotExists(slotId))
                    continue;
                SaveLoadResult stored = Peek(slotId);
                bool loadable = stored.Status == SaveLoadStatus.Success || stored.Status == SaveLoadStatus.ScriptChanged;
                if (!loadable || stored.Data == null)
                    continue;
                DateTime? date = stored.Data.SavedAtUtc;
                bool newer = latest == null || (date != null && (latestDate == null || date > latestDate));
                if (newer)
                {
                    latest = slotId;
                    latestDate = date;
                }
            }
            return latest;
        }

        private SaveLoadController ScratchController()
        {
            NovelScript script = Compiled();
            if (script == null)
                return null;
            var context = new StoryContext();
            return new SaveLoadController(new PlaybackController(script, context), context, _scriptId, _storage);
        }

        // Compiled again only when the story's text changes, so a slot screen can peek every slot cheaply.
        private NovelScript Compiled()
        {
            if (_story == null)
            {
                Debug.LogError("NovelForge: NovelSaves has no story asset.");
                return null;
            }
            if (_compiled != null && ReferenceEquals(_compiledSource, _story.Source))
                return _compiled;
            try
            {
                CompileCount++;
                _compiled = new ScriptCompiler().Compile(_story.Source);
                _compiledSource = _story.Source;
                return _compiled;
            }
            catch (ParseException e)
            {
                Debug.LogError($"NovelForge: could not compile script '{_story.name}' — {e.Message}");
                _compiled = null;
                return null;
            }
        }
    }
}

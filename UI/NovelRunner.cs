using System;
using System.Collections;
using NovelForge.Runtime;
using UnityEngine;

namespace NovelForge.UI
{
    public class NovelRunner : MonoBehaviour
    {
        [SerializeField] internal NovelScriptAsset script;
        [SerializeField] internal DialoguePresenter dialogue;
        // Optional: without it the actor commands and a line's actor tags do nothing, as in the script checks.
        [SerializeField] internal ActorPresenter actors;
        [SerializeField] internal ChoiceView choices;
        [SerializeField] internal AudioPresenter audio;
        [SerializeField] internal BackgroundPresenter backgrounds;
        // Optional: without it 'fade', 'flash' and 'shake' do nothing.
        [SerializeField] internal ScreenEffectsPresenter effects;
        [SerializeField] internal TextAsset localizationJson;
        [SerializeField] internal string sourceLanguageCode;
        [SerializeField] internal string sourceLanguageName;
        [SerializeField] internal LanguageEntry[] languages = new LanguageEntry[0];
        [SerializeField] internal ReadingControlsView readingControls;
        [SerializeField] internal HistoryView history;
        [SerializeField] internal ReadingKeyboardInput readingKeyboard;
        // How many rest points 'back' can step through; the oldest records drop first.
        [SerializeField] internal int rollbackCapacity = 100;

        /// <summary>
        /// The novel's languages, set from the player's pick, or from the system's language until there is one. A
        /// change of <see cref="NovelSettings.Language"/> selects at once, and a running story repeats its current
        /// command in the new language. Change the language through the settings: they are what the next change of any
        /// setting selects from.
        /// </summary>
        public NovelLanguages Languages
        {
            get
            {
                if (_languages == null)
                {
                    // Assigned first: the settings' first load applies them, which selects through this property.
                    _languages = new NovelLanguages(sourceLanguageCode, sourceLanguageName, languages);
                    _languages.Changed += OnLanguageChanged;
                    SelectStoredLanguage();
                }
                return _languages;
            }
        }

        // A seam for tests: the language a first launch looks for.
        internal Func<string> SystemLanguageCode = () => LanguageCodes.FromSystem(Application.systemLanguage);

        public StoryContext Context { get; private set; }
        public PlaybackController Playback { get; private set; }
        /// <summary>The script the last successful <see cref="Prepare"/> compiled; null before one.</summary>
        public NovelScriptAsset CurrentScript { get; private set; }
        // The text the current run compiled, so a reimport that changed nothing can be told apart.
        internal string LoadedSource { get; private set; }
        internal bool FadesAreInstant => _fadeTime.Instant;
        /// <summary>
        /// True when the editor asked to start from a label in this runner's script. A game checks it where it would
        /// show its title and goes straight to its new-game path; without that check the request applies on the
        /// player's own "New game". A runner with no script yet answers true: its script comes with Prepare.
        /// </summary>
        public bool HasStartRequest
        {
            get
            {
                if (PendingStart == null)
                    return false;
                NovelScriptAsset mine = CurrentScript != null ? CurrentScript : script;
                return mine == null || PendingStart.Script == mine;
            }
        }
        // One-shot, taken by the next Prepare of the requested script that compiles. Static: the editor sets it before any runner wakes.
        internal static StoryStartRequest PendingStart;
        public ReadingState Reading => Context?.Reading;
        // The ending the story reached through 'end'; null before that or when it ended without one.
        public string Ending => Context?.Ending;
        /// <summary>
        /// Where lines read in any playthrough are kept; null means read_lines.json under persistentDataPath.
        /// Read once, on the first <see cref="Prepare"/>.
        /// </summary>
        public IReadLogStorage ReadLogStorage { get; set; }
        /// <summary>
        /// Where player settings are kept; null means settings.json under persistentDataPath. Read on the next access
        /// to <see cref="Settings"/>: setting it drops settings loaded from the previous storage (views bound to them
        /// need binding again).
        /// </summary>
        public ISettingsStorage SettingsStorage
        {
            get => _settingsStorage;
            set
            {
                if (ReferenceEquals(_settingsStorage, value))
                    return;
                _settingsStorage = value;
                if (_settings == null)
                    return;
                _settings.Changed -= ApplySettings;
                _settings = null;
                _ = Settings;
            }
        }
        /// <summary>
        /// Where endings reached and CGs seen are kept; null means progress.json under persistentDataPath. Read on the
        /// next access to <see cref="Progress"/>; a run already prepared keeps recording into the previous one.
        /// </summary>
        public IProgressStorage ProgressStorage
        {
            get => _progressStorage;
            set
            {
                _progressStorage = value;
                _progress = null;
            }
        }

        /// <summary>
        /// Endings reached and CGs seen in any playthrough, loaded on first access so an endings screen works before
        /// any Prepare. Every run records into it.
        /// </summary>
        public PlayerProgress Progress => _progress ??= new PlayerProgress(ProgressStorage ?? new JsonProgressStorage());

        /// <summary>
        /// The player's settings, loaded on first access (a title screen may show them before any Prepare).
        /// Every change applies at once to the dialogue box, audio and reading state; every Prepare applies them again.
        /// Full screen is left to the game and <see cref="SettingsView"/>.
        /// </summary>
        public NovelSettings Settings
        {
            get
            {
                if (_settings == null)
                {
                    _settings = NovelSettings.Load(SettingsStorage ?? new JsonSettingsStorage(), ScreenModeSetting.IsFullScreen);
                    _settings.Changed += ApplySettings;
                    ApplySettings();
                }
                return _settings;
            }
        }
        /// <summary>
        /// Timing presenter handed to the next <see cref="Prepare"/>; set it before calling Prepare.
        /// Null makes every <c>wait</c> command log an error and continue without waiting.
        /// </summary>
        public ITimingPresenter Timing { get; set; } = new UnityTimingPresenter();
        public event Action OnFinished;
        /// <summary>
        /// Raised when the story reaches a choice, before the options show; the place an autosave belongs.
        /// </summary>
        public event Action BeforeChoice;
        /// <summary>
        /// True from <see cref="Begin"/> until the run ends, <see cref="Stop"/>, the next Prepare or until the runner
        /// is disabled: a disabled runner has ended its run and does not resume when enabled again.
        /// </summary>
        public bool IsRunning { get; private set; }

        // True once this Prepare's run has started; a run that ended or stopped cannot take edited text.
        private bool _begun;
        private ReadLog _readLog;
        private NovelLanguages _languages;
        private LocalizationTable _fixedTable;
        private TextAsset _fixedTableFile;
        private NovelSettings _settings;
        private ISettingsStorage _settingsStorage;
        private IProgressStorage _progressStorage;
        private PlayerProgress _progress;
        private readonly ReadingDeltaTimeSource _fadeTime = new(new UnityDeltaTimeSource());
        private RollbackBuffer _rollback;

        public void Prepare(NovelScriptAsset scriptToPlay = null)
        {
            // A run still in progress (restart or load mid-story) must not keep drawing over
            // the new one or waiting on its choice buttons.
            StopAllCoroutines();
            _fadeTime.Instant = false;
            IsRunning = false;
            _begun = false;
            Context = null;
            Playback = null;

            // A new run (new game or a load) starts from an empty screen; the load path then
            // replays the saved scene on top of it.
            ResetStage();
            if (audio != null) audio.ResetView();
            if (history != null) history.Close();

            NovelScriptAsset target = scriptToPlay != null ? scriptToPlay : script;
            if (target == null)
            {
                Debug.LogError("NovelForge: NovelRunner has no script assigned — call Prepare with a NovelScriptAsset.");
                return;
            }

            NovelScript compiled;
            try
            {
                compiled = target.Compile();
            }
            catch (ParseException e)
            {
                Debug.LogError($"NovelForge: could not compile script '{target.name}' — {e.Message}");
                return;
            }

            // One read log for the runner's life, a fresh reading state (mode, history) for every run.
            _readLog ??= new ReadLog(ReadLogStorage ?? new JsonReadLogStorage());
            var reading = new ReadingState(target.name, _readLog);
            _fadeTime.State = reading;
            ShareFadeTime();

            // The records 'back' returns to: the story's rest points fill it through OnRestPoint.
            _rollback = new RollbackBuffer { Capacity = rollbackCapacity };

            Context = new StoryContext
            {
                Dialogue = dialogue,
                // The explicit checks: an unassigned field is a fake null, which an interface would read as a presenter.
                Actors = actors != null ? actors : null,
                Choices = choices,
                Audio = audio,
                Backgrounds = backgrounds,
                Effects = effects != null ? effects : null,
                Timing = Timing,
                Localization = CurrentLocalization(),
                Reading = reading,
                Progress = Progress,
                Functions = compiled.Functions,
                OnBeforeChoice = RaiseBeforeChoice,
                OnRestPoint = CaptureRestPoint,
            };
            if (dialogue != null)
            {
                dialogue.Reading = reading;
                dialogue.Languages = Languages;
            }
            if (history != null)
            {
                history.Bind(reading);
                history.Languages = Languages;
                history.TextOf = HistoryText;
            }
            if (readingControls != null)
            {
                readingControls.Bind(reading);
                readingControls.BindRollback(Rollback);
            }
            if (readingKeyboard != null) readingKeyboard.Bind(reading);
            Playback = new PlaybackController(compiled, Context);
            CurrentScript = target;
            LoadedSource = target.Source;
            ApplyStartRequest(target, compiled);
            // Settings exist before this run's reading state, which starts with the player's skip choice.
            if (_settings == null)
                _ = Settings;
            else
                ApplySettings();
            ApplyVoiceLibrary();
        }

        private void ResetStage()
        {
            if (choices != null) choices.ResetView();
            if (dialogue != null) dialogue.ResetView();
            if (backgrounds != null) backgrounds.ResetView();
            if (effects != null) effects.ResetView();
            if (actors != null) actors.ResetView();
        }

        /// <summary>
        /// Puts edited script text under the running story and continues at the same label and offset; the current
        /// command runs again. Variables, scene, ending, reading history and reading mode stay. Anything but
        /// <see cref="StoryReloadStatus.Reloaded"/> leaves the running story untouched. A run prepared but not begun
        /// takes the new text in the same way and still waits for <see cref="Begin"/>.
        /// </summary>
        public StoryReloadResult Reload(string source)
        {
            if (Playback == null || (_begun && !IsRunning))
                return new StoryReloadResult(StoryReloadStatus.NotRunning, null, 0);

            NovelScript compiled;
            try
            {
                // The edited entry text is compiled against the includes the script's asset resolved
                // at import time, so a reload of an include story keeps the included labels.
                NovelScriptAsset scriptAsset = CurrentScript;
                compiled = scriptAsset != null
                    ? scriptAsset.Compile(source, null)
                    : new ScriptCompiler().Compile(source);
            }
            catch (ParseException e)
            {
                Debug.LogError($"NovelForge: the edited script was not applied — {e.Message}");
                return new StoryReloadResult(StoryReloadStatus.CompileError, e.Message, e.LineNumber);
            }

            NovelScript current = Playback.Script;
            PlaybackSnapshot snapshot = Playback.CreateSnapshot();
            ScriptPosition position = current.ToPosition(snapshot.PointerIndex);
            var stack = new int[snapshot.CallStack.Length];
            // A run still waiting at the very top has no place to lose, even if the first label got another name.
            bool atTheTop = !IsRunning && snapshot.PointerIndex == 0 && stack.Length == 0;
            int index = 0;
            bool resolved = atTheTop || compiled.TryResolveExact(position, out index);
            ScriptPosition lost = position;
            for (int i = 0; resolved && i < stack.Length; i++)
            {
                lost = current.ToPosition(snapshot.CallStack[i]);
                resolved = compiled.TryResolveExact(lost, out stack[i]);
            }
            if (!resolved)
            {
                string place = lost.Label == null ? "the part before the first label" : $"label '{lost.Label}'";
                string message = $"the story is at {place} +{lost.Offset}, which the edited script no longer has";
                Debug.LogError($"NovelForge: the edited script was not applied — {message}.");
                return new StoryReloadResult(StoryReloadStatus.PositionLost, message, 0);
            }

            LoadedSource = source;
            // The records point at the old compilation, so they cannot be replayed in the new one.
            _rollback?.Clear();
            RestartAt(compiled, index, stack);

            int line = compiled.LineOf(index);
            string where = position.Label == null ? "before the first label" : $"'{position.Label}'";
            return new StoryReloadResult(StoryReloadStatus.Reloaded, $"script reloaded, continuing at {where} +{position.Offset} (line {line}).", line);
        }

        // The run goes on from this command, which runs again. Variables, scene and reading state stay, the scene shows
        // again at once, and a track already playing goes on. A run not begun takes the place and goes on waiting.
        private void RestartAt(NovelScript compiled, int index, int[] stack)
        {
            bool running = IsRunning;
            bool keepMusic = false;
            if (running)
            {
                StopAllCoroutines();
                keepMusic = audio != null && audio.IsSteadyOn(Context.Scene.Music);
                ResetStage();
                if (keepMusic)
                {
                    audio.StopSfx();
                    audio.StopVoice();
                }
                else if (audio != null)
                    audio.ResetView();
            }

            // The context follows the script now running, including its functions (Ruling 20): a
            // reload may have replaced or removed them.
            Context.Functions = compiled.Functions;
            Playback = new PlaybackController(compiled, Context);
            Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = index, CallStack = stack });
            if (running)
                StartCoroutine(RunAndNotify(instantReplay: true, includeMusic: !keepMusic));
        }

        // With translations the current one, null for the source; without any, the one fixed file, if there is one.
        private LocalizationTable CurrentLocalization()
        {
            if (languages != null && languages.Length > 0)
                return Languages.CurrentTable;
            if (localizationJson == null)
                return null;
            if (_fixedTableFile != localizationJson)
            {
                _fixedTableFile = localizationJson;
                _fixedTable = LocalizationTable.FromJson(localizationJson.text);
            }
            return _fixedTable;
        }

        // The entry in the current language; its own text when it has no id, as in a save from before 0.8.0, or when the
        // script no longer holds the line.
        private string HistoryText(HistoryEntry entry)
        {
            if (entry.LineId == null)
                return entry.Text;
            if (Context?.Localization != null && Context.Localization.TryGetText(entry.LineId, out string translated))
                return translated;
            return Playback?.Script.SourceTextOf(entry.LineId) ?? entry.Text;
        }

        private void SelectStoredLanguage()
        {
            NovelSettings settings = Settings;
            _languages.Select(_languages.Resolve(settings.Language, SystemLanguageCode()));
        }

        private void OnLanguageChanged()
        {
            if (audio != null)
                audio.StopVoice();
            ApplyVoiceLibrary();
            if (Context == null)
                return;
            Context.Localization = CurrentLocalization();
            if (IsRunning)
            {
                PlaybackSnapshot snapshot = Playback.CreateSnapshot();
                RestartAt(Playback.Script, snapshot.PointerIndex, snapshot.CallStack);
            }
        }

        // The voice follows the language: the source language uses the presenter's own library, a
        // translation its entry's; an entry without one is silence. With no languages configured
        // the presenter is never touched.
        private void ApplyVoiceLibrary()
        {
            if (audio == null || _languages == null || languages == null || languages.Length == 0)
                return;
            if (_languages.CurrentCode == sourceLanguageCode)
            {
                audio.ClearVoiceLibraryOverride();
                return;
            }
            foreach (LanguageEntry entry in languages)
            {
                if (entry != null && entry.code == _languages.CurrentCode)
                {
                    audio.SetVoiceLibraryOverride(entry.voiceLibrary);
                    return;
                }
            }
        }

        // Like a load: nothing is applied until everything resolves, and a request that does not fit starts from the top.
        private void ApplyStartRequest(NovelScriptAsset target, NovelScript compiled)
        {
            StoryStartRequest request = PendingStart;
            if (request == null)
                return;

            // Left in place: a runner on the requested script may still prepare.
            if (request.Script != target)
            {
                Debug.LogWarning($"NovelForge: the start request is for another script than '{target.name}' — this run starts from the beginning.");
                return;
            }
            PendingStart = null;

            ScriptPosition[] stack = request.CallStack ?? Array.Empty<ScriptPosition>();
            var stackIndices = new int[stack.Length];
            bool resolved = compiled.TryResolve(request.Position, out int index);
            ScriptPosition lost = request.Position;
            for (int i = 0; resolved && i < stack.Length; i++)
            {
                lost = stack[i];
                resolved = compiled.TryResolve(stack[i], out stackIndices[i]);
            }
            if (!resolved)
            {
                string place = lost.Label == null ? $"place before the first label (offset {lost.Offset})" : $"label '{lost.Label}'";
                Debug.LogError($"NovelForge: the start request's {place} is not in script '{target.name}' — starting from the beginning.");
                return;
            }

            Context.Variables.Import(request.Variables);
            Context.Scene.CopyFrom(request.Scene);
            Playback.RestoreSnapshot(new PlaybackSnapshot { PointerIndex = index, CallStack = stackIndices });
        }

        // A failing subscriber (an autosave on a full disk) must not leave the player stuck before the options.
        private void RaiseBeforeChoice()
        {
            try
            {
                BeforeChoice?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogError($"NovelForge: a BeforeChoice handler failed — {e.Message}");
            }
        }

        private void ApplySettings()
        {
            NovelSettings settings = _settings;
            if (dialogue != null && dialogue.dialogueBox != null)
                dialogue.dialogueBox.ApplySpeeds(settings.SecondsPerCharacter, settings.AutoDelaySeconds, settings.AutoSecondsPerCharacter);
            if (audio != null)
            {
                audio.MusicVolume = settings.MusicVolume;
                audio.SfxVolume = settings.SfxVolume;
                audio.VoiceVolume = settings.VoiceVolume;
            }
            if (Context?.Reading != null)
                Context.Reading.SkipUnread = settings.SkipUnread;
            if (_languages != null)
                SelectStoredLanguage();
        }

        public void Begin()
        {
            if (Playback == null)
            {
                Debug.LogError("NovelForge: NovelRunner.Begin() called before a successful Prepare().");
                return;
            }
            if (IsRunning)
            {
                Debug.LogError("NovelForge: NovelRunner.Begin() called while the story is already running — ignored.");
                return;
            }
            StartCoroutine(RunAndNotify());
        }

        public void Play(NovelScriptAsset scriptToPlay = null)
        {
            Prepare(scriptToPlay);
            if (Playback != null)
                Begin();
        }

        public void Stop()
        {
            StopAllCoroutines();
            _fadeTime.Instant = false;
            IsRunning = false;
            // A shake cut off here would leave the camera where it was thrown.
            if (effects != null) effects.StopTransient();
            _rollback?.Clear();
        }

        /// <summary>True while <see cref="Rollback"/> would move the story: running and with a record to go back to.</summary>
        public bool CanRollback => IsRunning && _rollback != null && _rollback.CanRollback(Playback.CurrentIndex);

        /// <summary>
        /// Steps the story back to the previous rest point (a line or a choice) and re-shows it:
        /// variables, the scene, the gosub frames and the history return to the record; the read log,
        /// the player progress and the settings do not. False when the story is not running or there is
        /// nothing to go back to.
        /// </summary>
        public bool Rollback()
        {
            if (!IsRunning || _rollback == null)
                return false;
            if (!_rollback.TryRollback(Playback.CurrentIndex, out RollbackEntry entry))
                return false;

            StopAllCoroutines();
            _fadeTime.Instant = false;
            if (effects != null) effects.StopTransient();
            if (Context.Reading != null && Context.Reading.Mode != ReadingMode.Normal)
                Context.Reading.Mode = ReadingMode.Normal;

            Context.Variables.Import(entry.Variables);
            Context.Scene.CopyFrom(entry.Scene);
            Context.Ending = entry.Ending;
            Context.Reading?.RestoreHistory(entry.History);

            // A track the record already has playing goes on; a different scene starts its audio afresh.
            bool keepMusic = audio != null && audio.IsSteadyOn(entry.Scene.Music);
            ResetStage();
            if (audio != null)
            {
                if (keepMusic)
                {
                    audio.StopSfx();
                    audio.StopVoice();
                }
                else
                {
                    audio.ResetView();
                }
            }
            Playback.RestoreSnapshot(new PlaybackSnapshot
            {
                PointerIndex = entry.PointerIndex,
                CallStack = entry.CallStack,
                CallFrames = entry.CallFrames,
            });
            StartCoroutine(RunAndNotify(instantReplay: true, includeMusic: !keepMusic));
            return true;
        }

        // The rest-point hook: the story is resting on the current command, so a record taken now is
        // what a rollback needs to re-show this place.
        private void CaptureRestPoint() => _rollback?.Capture(Playback.CreateSnapshot(), Context);

        // Android may kill a backgrounded game without another callback, so the read log is written on pause.
        internal void OnApplicationPause(bool paused)
        {
            if (paused)
                _readLog?.Flush();
        }

        internal void OnDestroy()
        {
            _readLog?.Flush();
            if (_settings != null)
                _settings.Changed -= ApplySettings;
        }

        // Unity ends the coroutines of an inactive object without telling anyone; a plain disable ends them here too.
        internal void OnDisable() => Stop();

        // Fades skip with the reading mode; the dialogue box keeps its own clock so skipped lines still flash.
        private void ShareFadeTime()
        {
            if (audio != null) audio.TimeSource = _fadeTime;
            if (backgrounds != null) backgrounds.TimeSource = _fadeTime;
            if (effects != null) effects.TimeSource = _fadeTime;
            if (actors != null) actors.TimeSource = _fadeTime;
        }

        internal IEnumerator RunAndNotify(bool instantReplay = false, bool includeMusic = true)
        {
            IsRunning = true;
            _begun = true;
            _fadeTime.Instant = instantReplay;
            yield return Context.Scene.Replay(Context, routine => StartCoroutine(routine), includeMusic);
            _fadeTime.Instant = false;
            yield return Playback.RunAll();
            // Skip ends with the story, so a toggle does not stay lit over the ending or the title.
            if (Context.Reading != null && Context.Reading.Mode == ReadingMode.Skip)
                Context.Reading.Mode = ReadingMode.Normal;
            IsRunning = false;
            OnFinished?.Invoke();
        }
    }
}

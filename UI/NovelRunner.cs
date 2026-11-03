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
        [SerializeField] internal ChoiceView choices;
        [SerializeField] internal AudioPresenter audio;
        [SerializeField] internal BackgroundPresenter backgrounds;
        [SerializeField] internal TextAsset localizationJson;
        [SerializeField] internal ReadingControlsView readingControls;
        [SerializeField] internal HistoryView history;
        [SerializeField] internal ReadingKeyboardInput readingKeyboard;

        public StoryContext Context { get; private set; }
        public PlaybackController Playback { get; private set; }
        /// <summary>The script the last successful <see cref="Prepare"/> compiled; null before one.</summary>
        public NovelScriptAsset CurrentScript { get; private set; }
        /// <summary>
        /// True when the editor asked to start from a label. A game checks it where it would show its title and goes
        /// straight to its new-game path; without that check the request applies on the player's own "New game".
        /// </summary>
        public bool HasStartRequest => PendingStart != null;
        // One-shot, taken by the next Prepare that compiles. Static: the editor sets it before any runner wakes.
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
                    _settings = NovelSettings.Load(SettingsStorage ?? new JsonSettingsStorage());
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
        /// <summary>True from <see cref="Begin"/> until the run ends, <see cref="Stop"/> or the next Prepare.</summary>
        public bool IsRunning { get; private set; }

        private ReadLog _readLog;
        private NovelSettings _settings;
        private ISettingsStorage _settingsStorage;
        private IProgressStorage _progressStorage;
        private PlayerProgress _progress;
        private readonly ReadingDeltaTimeSource _fadeTime = new(new UnityDeltaTimeSource());

        public void Prepare(NovelScriptAsset scriptToPlay = null)
        {
            // A run still in progress (restart or load mid-story) must not keep drawing over
            // the new one or waiting on its choice buttons.
            StopAllCoroutines();
            IsRunning = false;
            Context = null;
            Playback = null;

            // A new run (new game or a load) starts from an empty screen; the load path then
            // replays the saved scene on top of it.
            if (choices != null) choices.ResetView();
            if (dialogue != null) dialogue.ResetView();
            if (backgrounds != null) backgrounds.ResetView();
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
                compiled = new ScriptCompiler().Compile(target.Source);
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

            Context = new StoryContext
            {
                Dialogue = dialogue,
                Choices = choices,
                Audio = audio,
                Backgrounds = backgrounds,
                Timing = Timing,
                Localization = localizationJson != null ? LocalizationTable.FromJson(localizationJson.text) : null,
                Reading = reading,
                Progress = Progress,
                OnBeforeChoice = RaiseBeforeChoice,
            };
            if (dialogue != null)
                dialogue.Reading = reading;
            if (history != null) history.Bind(reading);
            if (readingControls != null) readingControls.Bind(reading);
            if (readingKeyboard != null) readingKeyboard.Bind(reading);
            Playback = new PlaybackController(compiled, Context);
            CurrentScript = target;
            ApplyStartRequest(target, compiled);
            // Settings exist before this run's reading state, which starts with the player's skip choice.
            if (_settings == null)
                _ = Settings;
            else
                ApplySettings();
        }

        // Like a load: nothing is applied until everything resolves, and a request that does not fit starts from the top.
        private void ApplyStartRequest(NovelScriptAsset target, NovelScript compiled)
        {
            StoryStartRequest request = PendingStart;
            if (request == null)
                return;
            PendingStart = null;

            if (request.Script != target)
            {
                Debug.LogError($"NovelForge: the start request is for another script than '{target.name}' — starting from the beginning.");
                return;
            }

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
                Debug.LogError($"NovelForge: the start request's label '{lost.Label}' is not in script '{target.name}' — starting from the beginning.");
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
            }
            if (Context?.Reading != null)
                Context.Reading.SkipUnread = settings.SkipUnread;
        }

        public void Begin()
        {
            if (Playback == null)
            {
                Debug.LogError("NovelForge: NovelRunner.Begin() called before a successful Prepare().");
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
            IsRunning = false;
        }

        // Android may kill a backgrounded game without another callback, so the read log is written on pause.
        internal void OnApplicationPause(bool paused)
        {
            if (paused)
                _readLog?.Flush();
        }

        internal void OnDestroy() => _readLog?.Flush();

        // Fades skip with the reading mode; the dialogue box keeps its own clock so skipped lines still flash.
        private void ShareFadeTime()
        {
            if (audio != null) audio.TimeSource = _fadeTime;
            if (backgrounds != null) backgrounds.TimeSource = _fadeTime;
            if (dialogue == null)
                return;
            foreach (var slot in dialogue.positionSlots)
            {
                if (slot.view != null)
                    slot.view.TimeSource = _fadeTime;
            }
        }

        internal IEnumerator RunAndNotify()
        {
            IsRunning = true;
            yield return Context.Scene.Replay(Context, routine => StartCoroutine(routine));
            yield return Playback.RunAll();
            // Skip ends with the story, so a toggle does not stay lit over the ending or the title.
            if (Context.Reading != null && Context.Reading.Mode == ReadingMode.Skip)
                Context.Reading.Mode = ReadingMode.Normal;
            IsRunning = false;
            OnFinished?.Invoke();
        }
    }
}

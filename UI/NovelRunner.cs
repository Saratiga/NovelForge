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
        public ReadingState Reading => Context?.Reading;
        // The ending the story reached through 'end'; null before that or when it ended without one.
        public string Ending => Context?.Ending;
        /// <summary>
        /// Where lines read in any playthrough are kept; null means read_lines.json under persistentDataPath.
        /// Read once, on the first <see cref="Prepare"/>.
        /// </summary>
        public IReadLogStorage ReadLogStorage { get; set; }
        /// <summary>
        /// Timing presenter handed to the next <see cref="Prepare"/>; set it before calling Prepare.
        /// Null makes every <c>wait</c> command log an error and continue without waiting.
        /// </summary>
        public ITimingPresenter Timing { get; set; } = new UnityTimingPresenter();
        public event Action OnFinished;

        private ReadLog _readLog;
        private readonly ReadingDeltaTimeSource _fadeTime = new(new UnityDeltaTimeSource());

        public void Prepare(NovelScriptAsset scriptToPlay = null)
        {
            // A run still in progress (restart or load mid-story) must not keep drawing over
            // the new one or waiting on its choice buttons.
            StopAllCoroutines();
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
            };
            if (dialogue != null)
                dialogue.Reading = reading;
            if (history != null) history.Bind(reading);
            if (readingControls != null) readingControls.Bind(reading);
            if (readingKeyboard != null) readingKeyboard.Bind(reading);
            Playback = new PlaybackController(compiled, Context);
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

        public void Stop() => StopAllCoroutines();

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
            yield return Context.Scene.Replay(Context, routine => StartCoroutine(routine));
            yield return Playback.RunAll();
            // Skip ends with the story, so a toggle does not stay lit over the ending or the title.
            if (Context.Reading != null && Context.Reading.Mode == ReadingMode.Skip)
                Context.Reading.Mode = ReadingMode.Normal;
            OnFinished?.Invoke();
        }
    }
}

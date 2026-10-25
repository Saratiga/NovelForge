# Saves and data Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Persistent settings, progress shared by all playthroughs (endings, CGs), autosave before choices and on pause, quicksave/quickload, slot dates and stage thumbnails, and a per-segment script hash that warns about saves made before an edit — in NovelForge, the GettingStarted demo and «Синяя Цапля».

**Architecture:** Separate blocks around `NovelRunner`, built the way reading is: `NovelSettings` and `PlayerProgress` (Runtime, each with a JSON storage behind an interface, lazily owned by the runner); `SaveData` gains a date, segment hashes and a JPEG thumbnail; `SaveLoadController` gains `Inspect` and `ScriptChanged`; a UI-side `NovelSaves` hides the per-run controller and makes loads safe for a running game; `AutoSave`, `QuickSaveControls`, `SettingsView` and an extended `SaveLoadView` are optional components.

**Tech Stack:** Unity 6000.6.0f1, C#, Newtonsoft JSON, uGUI + TextMeshPro, NUnit via Unity Test Framework, `unity` CLI.

**Spec:** `docs/superpowers/specs/2026-10-25-saves-and-data-design.md`

## Global Constraints

- Package tests: `unity test TestProject~ --mode EditMode --output TestProject~/TestResults.xml` (PlayMode: `--mode PlayMode`); pass = `failed="0"`. Never save a scene from a TestProject~ batch run (uGUI does not resolve there).
- BlueHeron tests: `CONTENT_COMPLETE=1 bash tools/run-tests.sh EditMode` and `bash tools/run-tests.sh PlayMode` in `G:\ClaudeProjects\BlueHeron`. The script reverts `Fonts/*SDF.asset` after each run: commit font asset changes before running it.
- BlueHeron's scene is produced only by `BlueHeron.Editor.BlueHeronSceneBuilder.Rebuild`; never edit `Main.unity` by hand.
- File names exactly: `settings.json`, `progress.json`; `read_lines.json` unchanged. Slot ids exactly `auto` and `quick`.
- Settings defaults and mappings exactly: `TextSpeed` 0.5 → `secondsPerCharacter = 0.04 × (1 − v)`; `AutoSpeed` 0.5 → `autoDelaySeconds = 2 × (1 − v)`, `autoSecondsPerCharacter = 0.08 × (1 − v)`; `MusicVolume` 1; `SfxVolume` 1; `FullScreen` true; `SkipUnread` false. All floats clamped to 0..1.
- Segment hash: FNV-1a 64-bit (offset basis `14695981039346656037`, prime `1099511628211`) over UTF-8 of the trimmed command line texts joined with `\n`, formatted as 16 lowercase hex characters.
- Thumbnail: width 320, height `round(320 × Screen.height / Screen.width)`, JPEG quality 75, stored in `SaveData.Thumbnail` (`byte[]`).
- `JsonSaveStorage.CurrentSchemaVersion` stays 2; every new `SaveData` field is optional.
- Error style: one `NovelForge:` log line, no exceptions on player paths; storage write errors log once per session per storage.
- Package version 0.4.0. Branch `feat/saves-data` in both repos (NovelForge branch exists, spec committed). Every new `.cs` committed with its `.meta`. Merge and the BlueHeron tag `v1.2` only on the user's word.
- Ledger: every task's decisions, rulings and deferred minors go to `.superpowers/sdd/2026-10-25-saves-and-data/progress.md` (git-ignored). After each task's commit, a fresh reviewer (sonnet) checks that task's commit range; Critical/Important findings are fixed with a red-green test before the next task. Final whole-branch review on opus.

## Review Focus

- A save from before this sub-project (no `SavedAtUtc`, no hashes, no thumbnail) loads without a warning and sorts last in `LatestSlot` (Task 6 test `OldSave_LoadsWithoutCheck`, Task 8 test `LatestSlot_UndatedLast`).
- A failed load from inside a running game (missing slot, wrong script, changed script) leaves the running story playing exactly where it was (Task 8 test `FailedLoad_LeavesRunAlone`).
- Hand-edited or corrupt `settings.json` / `progress.json` (bad JSON, out-of-range numbers, `null` arrays): defaults or empty progress, one warning, no exception (Task 1 test `CorruptFile_Defaults`, `OutOfRange_Clamped`; Task 4 test `CorruptFile_Empty`).
- Changing music volume while a crossfade or a `music stop` fade is running: the fade ends at the new volume, not at 1 (Task 2 test `VolumeChangeDuringCrossfade_EndsAtNewVolume`).
- Pressing F9 or quick-load during a choice or with no `quick` slot: nothing breaks, the choice is cleared, the button is disabled when the slot is missing (Task 9 tests `QuickLoad_DuringChoice_Restarts`, `QuickLoadButton_DisabledWithoutSlot`).

---

## Part A — NovelForge (`G:\ClaudeProjects\NovelForge`, branch `feat/saves-data`)

### Task 1: Settings data and storage

**Files:**
- Create: `Runtime/Settings/NovelSettings.cs`, `Runtime/Settings/ISettingsStorage.cs`, `Runtime/Settings/JsonSettingsStorage.cs`
- Test: `Tests/Runtime/Settings/NovelSettingsTests.cs`, `Tests/Runtime/Settings/JsonSettingsStorageTests.cs`, `Tests/Runtime/Doubles/MemorySettingsStorage.cs`

**Interfaces:**
- Produces: `public class NovelSettings { float TextSpeed; float AutoSpeed; float MusicVolume; float SfxVolume; bool FullScreen; bool SkipUnread; event Action Changed; void Save(); static NovelSettings Load(ISettingsStorage storage); float SecondsPerCharacter { get; } float AutoDelaySeconds { get; } float AutoSecondsPerCharacter { get; } }` — properties with setters that clamp and raise `Changed` only on a real change; `Save()` writes through the storage it was loaded from. `public interface ISettingsStorage { SettingsData Load(); void Save(SettingsData data); }`; `public class SettingsData` (the six fields, public, for JSON); `JsonSettingsStorage()` (persistentDataPath) and `internal JsonSettingsStorage(string directory)`; `public const string FileName = "settings.json"`.

- [ ] **Step 1: Write the failing tests**
  - `Defaults_MatchTodaysNumbers` — `Load(new MemorySettingsStorage())`: `SecondsPerCharacter == 0.02f`, `AutoDelaySeconds == 1f`, `AutoSecondsPerCharacter == 0.04f`, volumes 1, `FullScreen` true, `SkipUnread` false.
  - `TextSpeedOne_ShowsWholeLine` — `TextSpeed = 1` → `SecondsPerCharacter == 0`.
  - `OutOfRange_Clamped` — storage returns `TextSpeed = 3, MusicVolume = -1` → 1 and 0; setting `SfxVolume = 2` stores 1.
  - `Changed_OnlyOnRealChange` — setting the same value twice raises `Changed` once.
  - `SaveAndLoad_RoundTrip` (JSON storage in a temp directory) — every field survives.
  - `MissingFile_DefaultsSilently` — `LogAssert.NoUnexpectedReceived()`.
  - `CorruptFile_Defaults` — file `"{not json"` → defaults and one warning matching `NovelForge: could not read`.
  - `WriteFailure_LogsOnce` — directory path is an existing file; two `Save` calls → one error, no exception.
- [ ] **Step 2: Run EditMode tests, expect compile errors.**
- [ ] **Step 3: Implement** following `JsonReadLogStorage` (same try/catch boundary and once-per-session write error).
- [ ] **Step 4: Run EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: player settings with a JSON store"`

### Task 2: Music and sound volume in `AudioPresenter`

**Files:**
- Modify: `Runtime/Content/AudioPresenter.cs`
- Test: `Tests/Runtime/AudioPresenterTests.cs`

**Interfaces:**
- Produces: `public float MusicVolume { get; set; }` and `public float SfxVolume { get; set; }` on `AudioPresenter`, default 1, clamped 0..1.

- [ ] **Step 1: Write the failing tests**
  - `MusicVolume_AppliesAfterCrossfade` — `MusicVolume = 0.5`, play a track to the end of the fade: active source volume 0.5.
  - `MusicVolume_ChangeWhilePlaying_AppliesAtOnce` — after the fade, set 0.25 → active source 0.25.
  - `VolumeChangeDuringCrossfade_EndsAtNewVolume` — set 0.3 halfway through a crossfade; at the end the active source is 0.3.
  - `StopMusic_ResetsToVolumeNotOne` and `ResetView_KeepsVolume` — after stop/reset, both sources are at `MusicVolume`, not 1.
  - `SfxVolume_AppliesToVoices` — `SfxVolume = 0.4`, `PlaySfx` → the voice's volume 0.4; a change while it plays applies at once.
- [ ] **Step 2: Run, expect failures.**
- [ ] **Step 3: Implement.** Keep a fade level per music source (0..1) and always write `source.volume = level × MusicVolume`; every place that sets `1f` today sets the level to 1. The setter re-applies to both music sources and every busy sfx voice.
- [ ] **Step 4: Run EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: music and sound volume on AudioPresenter"`

### Task 3: Screen mode and applying settings in the runner

**Files:**
- Create: `UI/ScreenModeSetting.cs`
- Modify: `UI/NovelRunner.cs`, `UI/DialogueBoxView.cs`
- Test: `Tests/UI/ScreenModeSettingTests.cs`, `Tests/UI/NovelRunnerSettingsTests.cs`

**Interfaces:**
- Consumes: `NovelSettings`, `ISettingsStorage` (Task 1); `AudioPresenter.MusicVolume/SfxVolume` (Task 2).
- Produces: `public static class ScreenModeSetting { static (int Width, int Height) WindowedSize(int displayWidth, int displayHeight); static bool IsFullScreen { get; } static void Apply(bool fullScreen); }` — `Apply` does nothing outside `UNITY_STANDALONE` and nothing when the mode already matches. `NovelRunner.SettingsStorage : ISettingsStorage` (null = JSON file; read on first access); `NovelRunner.Settings : NovelSettings` (lazy). `DialogueBoxView.ApplySpeeds(float secondsPerCharacter, float autoDelaySeconds, float autoSecondsPerCharacter)`.

- [ ] **Step 1: Write the failing tests**
  - `WindowedSize_*` — the three cases from BlueHeron's `WindowModeTests` (copy their numbers: 1920×1080 → 1440×810; a 3440×1440 display → height 1152, width 2048; a small display) — read `G:\ClaudeProjects\BlueHeron\Assets\BlueHeron\Tests\EditMode\WindowModeTests.cs` for the exact values.
  - `Settings_AvailableBeforePrepare` — new runner with `SettingsStorage = new MemorySettingsStorage()`: `runner.Settings` not null, `Playback` null.
  - `Prepare_AppliesSettings` — storage with `TextSpeed = 1, AutoSpeed = 0, SkipUnread = true, MusicVolume = 0.5, SfxVolume = 0.2`; `Prepare(script)` → dialogue box `secondsPerCharacter == 0`, `autoDelaySeconds == 2`, `autoSecondsPerCharacter == 0.08`, `runner.Reading.SkipUnread`, audio volumes 0.5 / 0.2.
  - `SettingsChange_AppliesAtOnce` — after `Prepare`, `Settings.MusicVolume = 0.1` → audio 0.1; `Settings.SkipUnread = false` → `Reading.SkipUnread` false.
  - `SecondPrepare_KeepsSettings` — the fresh `ReadingState` of a second `Prepare` has `SkipUnread` true again.
- [ ] **Step 2: Run, expect compile errors.**
- [ ] **Step 3: Implement.** The runner subscribes to `Changed` once, when it creates `Settings`, and applies to whatever is wired (null-safe); `Prepare` applies again after creating the reading state. `FullScreen` is applied only by `SettingsView` and by the game once at startup, never by the runner (a mode switch on every new game would flicker, and the Editor must not resize during tests).
- [ ] **Step 4: Run EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: the runner applies player settings; screen mode helper"`

### Task 4: Progress shared by all playthroughs

**Files:**
- Create: `Runtime/Progress/PlayerProgress.cs`, `Runtime/Progress/IProgressStorage.cs`, `Runtime/Progress/JsonProgressStorage.cs`
- Modify: `Runtime/Commands/StoryContext.cs`, `Runtime/Commands/Builtin/EndCommand.cs`, `Runtime/Commands/Builtin/ShowCgCommand.cs`, `UI/NovelRunner.cs`
- Test: `Tests/Runtime/Progress/PlayerProgressTests.cs`, `Tests/Runtime/Progress/JsonProgressStorageTests.cs`, `Tests/Runtime/Doubles/MemoryProgressStorage.cs`, `Tests/UI/NovelRunnerProgressTests.cs`

**Interfaces:**
- Produces: `public class PlayerProgress { PlayerProgress(IProgressStorage storage); void MarkEnding(string name); bool HasEnding(string name); IReadOnlyCollection<string> Endings { get; } void MarkCg(string id); bool HasSeenCg(string id); IReadOnlyCollection<string> SeenCgs { get; } event Action Changed; }` — a new mark saves at once; a repeated mark does nothing; null/empty names are ignored. `public interface IProgressStorage { ProgressData Load(); void Save(ProgressData data); }`; `public class ProgressData { public List<string> Endings; public List<string> Cgs; }` (JSON names `endings`, `cgs`); `JsonProgressStorage.FileName = "progress.json"`. `StoryContext.Progress : PlayerProgress`; `NovelRunner.ProgressStorage`, `NovelRunner.Progress` (lazy), passed into every `Prepare`'s context.

- [ ] **Step 1: Write the failing tests**
  - `MarkEnding_SavesOnce` — two marks of `"good"` → one storage save, `HasEnding("good")`, `Changed` raised once.
  - `EndCommand_MarksEnding` — run `"label start\nend good\n"` with a context holding progress → `HasEnding("good")`.
  - `CgCommand_MarksCg_HideDoesNot` — `cg photo` then `cg hide` → `SeenCgs` is exactly `{ "photo" }`.
  - `CgWhileSkipping_Marked` — reading mode `Skip` → still marked.
  - `ReplayAfterLoad_MarksNothing` — `SceneState { Cg = "photo" }.Replay(...)` with empty progress → nothing marked.
  - `NoProgress_NoCrash` — context with `Progress = null` runs `end` and `cg` without errors (the walker path).
  - `CorruptFile_Empty` — `"{bad"` and `{"endings":null}` → empty progress, one warning for the first, none for the second.
  - `RoundTrip` — JSON storage keeps both lists.
  - `Runner_ProgressBeforePrepare` and `Runner_RecordsEnding` — `runner.Progress` exists before `Prepare`; after a pumped run of `end good`, `runner.Progress.HasEnding("good")`.
- [ ] **Step 2: Run, expect compile errors.**
- [ ] **Step 3: Implement** (marks in `EndCommand.Execute` and in `ShowCgCommand.Execute` when not hide, before presenter checks).
- [ ] **Step 4: Run EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: endings and CGs kept across playthroughs"`

### Task 5: Segment hash

**Files:**
- Modify: `Runtime/Commands/NovelScript.cs`, `Runtime/Parsing/ScriptCompiler.cs`
- Test: `Tests/Runtime/SegmentHashTests.cs`

**Interfaces:**
- Produces: `NovelScript(IReadOnlyList<Command> commands, IReadOnlyDictionary<string, int> labels, IReadOnlyList<int> lines = null, IReadOnlyList<string> commandTexts = null)`; `public string SegmentHash(ScriptPosition position)` — null when the script has no texts, the position does not resolve exactly (past the label end), or it is the finished position. `internal static string Fnv1a64Hex(string text)`.

- [ ] **Step 1: Write the failing tests** — base `"label start\n> One\n> Two\n> Three\nlabel other\n> X\n"`, position `{ start, 1 }`:
  - `Fnv_KnownValues` — `Fnv1a64Hex("") == "cbf29ce484222325"`, `Fnv1a64Hex("a") == "af63dc4c8601ec8c"`.
  - `SameScript_SameHash`; `CommentsBlankLinesIndent_DoNotChange` (insert `// c`, a blank line, indent `> One`); `EditBelow_DoesNotChange` (`> Three` → `> 3`); `EditOtherLabel_DoesNotChange`.
  - `EditInSegment_Changes` (`> One` → `> Uno`); `InsertBefore_Changes` (a new line before `> Two`).
  - `BeforeFirstLabel_HashesFromZero`; `Finished_IsNull`; `PastLabelEnd_IsNull`.
  - `ChoiceOptions_DoNotChange` — editing an option text after a `choice` does not change the hash of a position at the choice.
  - `Crlf_SameHash`.
- [ ] **Step 2: Run, expect compile errors.**
- [ ] **Step 3: Implement.** The compiler records each command's trimmed source line text next to its line number (the same place `commandLines` is filled). `SegmentHash` resolves the position with the same rules as `TryResolve` but without the fallbacks, then hashes texts `[labelStart .. index]` joined by `\n`.
- [ ] **Step 4: Run EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: a hash of the script segment a save position depends on"`

### Task 6: Save data, `ScriptChanged`, write result, thumbnails

**Files:**
- Create: `Runtime/SaveLoad/ISaveThumbnailSource.cs`, `Runtime/SaveLoad/CameraThumbnailSource.cs`
- Modify: `Runtime/SaveLoad/SaveData.cs`, `SaveLoadStatus.cs`, `ISaveStorage.cs`, `JsonSaveStorage.cs`, `SaveLoadController.cs`; every `ISaveStorage` implementation in tests
- Test: `Tests/Runtime/SaveLoad/` (new `ScriptChangedTests.cs`, `SaveWriteResultTests.cs`, `CameraThumbnailSourceTests.cs`; extend existing)

**Interfaces:**
- Consumes: `NovelScript.SegmentHash` (Task 5).
- Produces: `SaveData.SavedAtUtc : DateTime?`, `PositionHash : string`, `CallStackHashes : string[]`, `Thumbnail : byte[]`; `SaveLoadStatus.ScriptChanged`; `bool ISaveStorage.Save(string slotId, SaveData data)`; `SaveLoadController(PlaybackController, StoryContext, string scriptId, ISaveStorage, ISaveThumbnailSource thumbnails = null)`; `bool SaveTo(string slotId)`; `SaveLoadResult Inspect(string slotId)` — every check of `LoadInto`, hash included, changing nothing; `SaveLoadResult LoadInto(string slotId, bool ignoreScriptChanges = false)`. `public interface ISaveThumbnailSource { byte[] Capture(); }`; `public class CameraThumbnailSource : ISaveThumbnailSource { CameraThumbnailSource(Camera camera, int width = 320); }`.

- [ ] **Step 1: Write the failing tests**
  - `SaveTo_WritesDateAndHashes` — `SavedAtUtc` within a second of `DateTime.UtcNow`, kind Utc; `PositionHash` equals `script.SegmentHash(position)`; one hash per call stack entry (save inside a `gosub`).
  - `EditedSegment_ScriptChanged_NothingTouched` — save, recompile with `> One` → `> Uno`, `LoadInto` → `ScriptChanged`, `Data` set, variables/scene/pointer of the target untouched.
  - `EditedCallerSegment_ScriptChanged` — the edit is in the segment of the `gosub` return position only.
  - `IgnoreScriptChanges_Loads` → `Success`, pointer at the saved position.
  - `EditElsewhere_Success`.
  - `OldSave_LoadsWithoutCheck` — JSON written without the new fields (hand-built `SaveData`) after an edit in its segment → `Success`.
  - `Inspect_ChangesNothing` — returns the same status as `LoadInto` would for `NotFound`, `ScriptMismatch`, `ScriptChanged`, `Success`, and the target stays untouched in all four.
  - `JsonSave_WriteError_ReturnsFalse` — directory path is a file → `false`, one `NovelForge:` error, no exception; `SaveTo` returns `false`.
  - `Thumbnail_StoredAndRoundTrips` — a fake source returning `{1,2,3}` → loaded `Data.Thumbnail` equals it; a throwing fake → save succeeds without a picture and one error is logged.
  - `CameraThumbnail_IsJpegOfExpectedWidth` — a camera over a red `SpriteRenderer`: bytes start with `FF D8`, `Texture2D.LoadImage` gives width 320; null camera → null and one error.
- [ ] **Step 2: Run, expect compile errors.**
- [ ] **Step 3: Implement.** `LoadInto` = `Inspect` then apply. Hash check runs only when `PositionHash != null`; a call stack entry is checked only when its hash is present. `CameraThumbnailSource` renders into a temporary `RenderTexture` (24-bit depth), reads with `ReadPixels`, `EncodeToJPG(75)`, restores `camera.targetTexture` and `RenderTexture.active`, destroys the texture, releases the render texture, all in `finally`; any exception → one error, null.
- [ ] **Step 4: Run EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: saves carry a date, segment hashes and a thumbnail; ScriptChanged"`

### Task 7: Runner `BeforeChoice` and `IsRunning`

**Files:**
- Modify: `Runtime/Commands/StoryContext.cs`, `Runtime/Commands/Builtin/ChoiceCommand.cs`, `UI/NovelRunner.cs`
- Test: `Tests/Runtime/ChoiceCommandTests.cs`, `Tests/UI/NovelRunnerTests.cs`

**Interfaces:**
- Produces: `StoryContext.OnBeforeChoice : Action`; `NovelRunner.BeforeChoice : event Action`; `NovelRunner.IsRunning : bool` — true from `Begin` until the run ends, `Stop()` or the next `Prepare`.

- [ ] **Step 1: Write the failing tests**
  - `BeforeChoice_RaisedAfterSkipReset_BeforeOptions` — in `Skip` mode: inside the callback the mode is already `Normal` and the recording choice presenter has not been called; `playback.CurrentIndex` is the choice command's index.
  - `Runner_RaisesBeforeChoice` — pumped run of a script with one choice → event raised once.
  - `IsRunning_Lifecycle` — false after `Prepare`, true after `Begin`, false after the run finishes, false after `Stop()`, false after a new `Prepare`.
- [ ] **Step 2: Run, expect failures.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: runner raises BeforeChoice and exposes IsRunning"`

### Task 8: `NovelSaves`

**Files:**
- Create: `UI/NovelSaves.cs`
- Test: `Tests/UI/NovelSavesTests.cs`, `Tests/UI/Doubles/MemorySaveStorage.cs` (if none exists in the UI tests)

**Interfaces:**
- Consumes: `SaveLoadController.Inspect/LoadInto/SaveTo` and `ISaveThumbnailSource` (Task 6); `NovelRunner.Prepare/Playback/Context` (existing).
- Produces: `public class NovelSaves { NovelSaves(NovelRunner runner, NovelScriptAsset story, ISaveStorage storage, string scriptId, ISaveThumbnailSource thumbnails = null); bool Save(string slotId); SaveLoadResult Peek(string slotId); SaveLoadResult Load(string slotId, bool ignoreScriptChanges = false); string LatestSlot(IEnumerable<string> slotIds); bool SlotExists(string slotId); event Action Saved; }`. `Peek` returns `SaveLoadResult` (status + data) instead of the spec's `SlotInfo` — same content, no new type (note in the ledger).

- [ ] **Step 1: Write the failing tests**
  - `Save_WithoutRun_ReturnsFalse` — before any `Prepare`: false, one `NovelForge:` error.
  - `Save_ThenLoad_RestoresAfterPrepare` — prepare, run to a line, save; a fresh `Load` → `Success`, `runner.Playback` is a new instance at the saved index; `Begin` not called (`IsRunning` false).
  - `FailedLoad_LeavesRunAlone` — a running story; `Load("missing")`, a slot of another script id, and a `ScriptChanged` slot each return their status and leave `runner.Playback` the same instance with the same `CurrentIndex` and `IsRunning` true.
  - `Peek_ChangesNothing` — same instance and index after `Peek` of a valid slot.
  - `LatestSlot_PicksNewest` and `LatestSlot_UndatedLast` — three slots with dates t1 < t3 and one without → newest; only undated → that one; none → null.
  - `CompilesOncePerSource` — two `Peek`s compile once (an internal counter or a test hook).
- [ ] **Step 2: Run, expect compile errors.**
- [ ] **Step 3: Implement.** Cache the compiled `NovelScript` keyed on the `story.Source` string reference. `Peek` builds a throwaway `SaveLoadController` on `new PlaybackController(compiled, new StoryContext())` and calls `Inspect`. `Load` = `Peek`; on `Success` (or `ScriptChanged` with `ignoreScriptChanges`) → `runner.Prepare(story)` → `new SaveLoadController(runner.Playback, runner.Context, scriptId, storage, thumbnails).LoadInto(slotId, ignoreScriptChanges)`. `Save` builds the controller for the current run each time.
- [ ] **Step 4: Run EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: NovelSaves — safe loads into a running game, latest slot"`

### Task 9: `AutoSave` and `QuickSaveControls`

**Files:**
- Create: `UI/AutoSave.cs`, `UI/QuickSaveControls.cs`
- Test: `Tests/UI/AutoSaveTests.cs`, `Tests/UI/QuickSaveControlsTests.cs`

**Interfaces:**
- Consumes: `NovelSaves` (Task 8); `NovelRunner.BeforeChoice/IsRunning` (Task 7).
- Produces: `public class AutoSave : MonoBehaviour { [SerializeField] internal NovelRunner runner; [SerializeField] internal string slotId = "auto"; void Bind(NovelSaves saves); }` — saves on `BeforeChoice`, and on `OnApplicationPause(true)` / `OnApplicationQuit` when `runner.IsRunning`. `public class QuickSaveControls : MonoBehaviour { [SerializeField] internal Button quickSaveButton, quickLoadButton; [SerializeField] internal TMP_Text savedText; [SerializeField] internal float savedSeconds = 1f; [SerializeField] internal string slotId = "quick"; [SerializeField] internal bool keyboard = true; void Bind(NovelSaves saves, NovelRunner runner); void QuickSave(); void QuickLoad(); event Action Loaded; }` — keys F5/F9 through injectable `Func<bool>` key reads (like `ReadingKeyboardInput`); `savedText` shown for `savedSeconds` of unscaled time after a successful save; load button interactable only when the slot exists (re-checked after every save and on `OnEnable`).

- [ ] **Step 1: Write the failing tests**
  - `AutoSave_OnBeforeChoice` — pumped run up to a choice → slot `auto` exists, its position is the choice.
  - `AutoSave_OnPause_OnlyWhileRunning` — pause with a prepared but not begun runner → no slot; while running → slot written.
  - `AutoSave_Unbound_NoCrash` — no `Bind` → pause logs nothing and throws nothing.
  - `QuickSave_ShowsSavedText_ThenHides` — text active after `QuickSave`, inactive after `savedSeconds` of an injected unscaled clock, also with `Time.timeScale = 0`.
  - `QuickSave_Failure_NoSavedText` — storage `Save` returns false → text stays hidden.
  - `QuickLoadButton_DisabledWithoutSlot` and enabled after a quick save.
  - `QuickLoad_RestartsAtSavedPlace` — runner moved on after the save; `QuickLoad` → playback at the saved index, `IsRunning`, `Loaded` raised.
  - `QuickLoad_DuringChoice_Restarts` — while choice buttons are up → they are cleared (`ChoiceView` reset) and the run resumes at the save.
  - `Keys_F5_F9` — injected key reads trigger save and load; `keyboard = false` ignores them.
- [ ] **Step 2: Run, expect compile errors.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: autosave before choices and on pause; quicksave and quickload"`

### Task 10: `SaveLoadView` with dates, thumbnails, load-only slots, script-changed warning

**Files:**
- Modify: `UI/SaveLoadView.cs`
- Test: `Tests/UI/SaveLoadViewTests.cs`

**Interfaces:**
- Consumes: `NovelSaves` (Task 8).
- Produces: `SaveLoadView.Initialize(NovelSaves saves)` (replaces the controller overload); `SlotUI` adds `RawImage thumbnail`, `TMP_Text date`, `bool loadOnly`; `Texts` adds `dateFormat` (default `"yyyy-MM-dd HH:mm"`, local time), `scriptChanged` (default `"The story changed after this save; you may land in a different place. Click again to load."`), `autoSlot` (`"Autosave"`), `quickSlot` (`"Quicksave"`). Existing events unchanged.

- [ ] **Step 1: Write the failing tests** (adapt the existing ones to `Initialize(NovelSaves)`)
  - `Date_ShownInLocalTime` — a slot saved at a known UTC time → `date.text == SavedAtUtc.ToLocalTime().ToString(dateFormat)`; an undated slot → empty.
  - `Thumbnail_ShownAndReplaced` — `RawImage.texture` is a 320-wide texture; a second `Refresh` destroys the previous texture; an empty slot hides the image.
  - `LoadOnly_DisabledInSaveMode_EnabledInLoadModeWhenOccupied`.
  - `ScriptChanged_FirstClickWarns_SecondLoads` — first click: status text `scriptChanged`, no `OnLoadSucceeded`; second click on the same slot: `OnLoadSucceeded`.
  - `ScriptChanged_OtherSlotClearsPending` and `Reopen_ClearsPending`.
  - `SaveFailure_KeepsPanelOpen` — storage `Save` returns false → no `OnSaveCompleted`.
- [ ] **Step 2: Run, expect failures.**
- [ ] **Step 3: Implement.** Slot labels: an occupied `loadOnly` slot shows `autoSlot` or `quickSlot` (chosen by its `slotId`, `auto` or `quick`); any empty slot shows `empty`; other occupied slots show `occupied`. Destroy owned textures in `Refresh` and `OnDestroy`.
- [ ] **Step 4: Run EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: save slots show date and thumbnail; load-only slots; script-changed warning"`

### Task 11: SettingsView

**Files:**
- Create: `UI/SettingsView.cs`
- Test: `Tests/UI/SettingsViewTests.cs`

**Interfaces:**
- Consumes: `NovelSettings` (Task 1), `ScreenModeSetting` (Task 3).
- Produces: `public class SettingsView : MonoBehaviour { [SerializeField] internal Slider textSpeed, autoSpeed, musicVolume, sfxVolume; [SerializeField] internal Toggle fullScreen, skipUnread; void Bind(NovelSettings settings); }` — every field optional; controls read the settings on `Bind` and `OnEnable`; a change writes the setting at once; `OnDisable` and `OnApplicationPause(true)` call `settings.Save()`; the `fullScreen` toggle's GameObject is deactivated outside `UNITY_STANDALONE` (test hook `internal static bool? IsDesktopOverride`), and a change calls `ScreenModeSetting.Apply`.

- [ ] **Step 1: Write the failing tests**
  - `Bind_ShowsCurrentValues`; `SliderChange_WritesSetting`; `ToggleChange_WritesSetting`.
  - `Disable_SavesOnce` — memory storage records one save on `OnDisable`, none during slider changes.
  - `MissingFields_NoErrors` — only `musicVolume` assigned → no log, works.
  - `FullScreenToggle_HiddenOffDesktop` — `IsDesktopOverride = false` → toggle inactive.
- [ ] **Step 2: Run, expect compile errors.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: SettingsView"`

### Task 12: PlayMode — autosave before a choice, quickload mid-run

**Files:**
- Create: `Tests/PlayMode/SavesPlayModeTests.cs`

- [ ] **Step 1: Write the tests** (scene built in code like `SaveLoadPlayModeTests`, `MemorySaveStorage`):
  - `AutoSaveBeforeChoice_LoadShowsSameOptions` — run to a choice on live frames; quit the run (`Prepare`); `NovelSaves.Load("auto")` + `Begin` → the same option texts are on screen.
  - `QuickLoad_MidRun` — quick-save on line 2, advance to line 4, `QuickLoad` → line 2's text in the dialogue box, music and background restored.
  - `Thumbnail_FromLiveCamera` — the `auto` slot's thumbnail decodes to a 320-wide texture.
- [ ] **Step 2: Run `unity test TestProject~ --mode PlayMode`** — `failed="0"`. If a test fails, fix the product code with a red-green EditMode test first.
- [ ] **Step 3: Commit** — `git commit -m "test: autosave and quickload on live frames"`

### Task 13: Demo, docs, version

**Files:**
- Modify: `Samples~/GettingStarted/DemoFlow.cs`, `Samples~/GettingStarted/GettingStarted.unity`, `USAGE.md`, `README.md` (feature list, if it has one), `package.json` (`"version": "0.4.0"`), `docs/backlog.md`
- Temporary, in BlueHeron only (deleted before commit): `Assets/GettingStartedStaging/`, `Assets/BlueHeron/Editor/DemoSavesPatch.cs`

- [ ] **Step 1: Update `DemoFlow`.** One `NovelSaves` created in `Start` with `new CameraThumbnailSource(Camera.main)`; `AutoSave.Bind`, `QuickSaveControls.Bind`, `SettingsView.Bind(runner.Settings)`, `saveLoadView.Initialize(saves)`; «Continue» = `LatestSlot(slotIds + auto + quick)` → `Load` → `Begin`, on `ScriptChanged` open the load screen; «Load» opens the slot screen; the in-game load uses `NovelSaves.Load` directly (no fresh `Prepare` before showing the slots). Compile check: EditMode run in TestProject~ (the sample is imported there).
- [ ] **Step 2: Patch the scene inside BlueHeron.** Copy `Samples~/GettingStarted` to `G:\ClaudeProjects\BlueHeron\Assets\GettingStartedStaging`. Write `DemoSavesPatch.Build` that: aborts unless `typeof(Button)` and `typeof(TMPro.TextMeshProUGUI)` resolve from their `MonoScript`s; records every non-null object reference in the scene; adds under the gameplay UI a `QuickSaveControls` (two buttons «Quick Save», «Quick Load», a «Saved» text), an `AutoSave` on the runner object, `auto`/`quick` rows (`loadOnly`) with `RawImage` and date text in the save/load panel, date texts and thumbnails on the existing slots, a «Settings» button on the title and in the gameplay UI opening a panel with a `SettingsView` (four sliders, two toggles, close button), and «Continue» next to «Load Game»; wires `DemoFlow`'s new fields; asserts every recorded reference is still set; saves. Run with `unity run G:\ClaudeProjects\BlueHeron -- -executeMethod DemoSavesPatch.Build` and expect `NovelForge: demo saves UI added.`
- [ ] **Step 3: Copy the scene back**, check it has no `--- !u!115` stubs and that the documents present before are unchanged except for the added fields; delete the staging folder and the patch script with their `.meta`s from BlueHeron (BlueHeron `git status` clean of them).
- [ ] **Step 4: Docs.** USAGE section «Сохранения и данные»: settings fields and mappings, `settings.json`/`progress.json`, `PlayerProgress` API and when marks happen, `NovelSaves`, `auto`/`quick`, `AutoSave`, `QuickSaveControls` (F5/F9), thumbnails, the segment hash (what does and does not trigger `ScriptChanged`, `ignoreScriptChanges`), breaking changes (`SaveLoadView.Initialize(NovelSaves)`, `ISaveStorage.Save` returns `bool`). Tick the four backlog items with one line each pointing to USAGE. Version 0.4.0.
- [ ] **Step 5: Run EditMode and PlayMode in TestProject~** — both `failed="0"`.
- [ ] **Step 6: Commit** — `git commit -m "docs: saves and data in USAGE and the demo; version 0.4.0"`

## Part B — «Синяя Цапля» (`G:\ClaudeProjects\BlueHeron`, new branch `feat/saves-data`)

### Task 14: Saves, autosave, quicksave, continue

**Files:**
- Modify: `Assets/BlueHeron/Scripts/GameFlow.cs`, `Assets/BlueHeron/Editor/BlueHeronSceneBuilder.cs`, `Assets/BlueHeron/Scenes/Main.unity` (regenerated), `Assets/BlueHeron/Tests/PlayMode/GameFlowPlayModeTests.cs`, `Assets/BlueHeron/Tests/EditMode/SceneWiringTests.cs`, `Assets/BlueHeron/Scripts/MemorySaveStorage.cs` (`Save` returns `true`)

**Interfaces:**
- Consumes: Tasks 6–10.
- Produces: `GameFlow.Saves : NovelSaves`; slot ids `auto`, `quick` and `slot-0..5`; title buttons «Продолжить» (latest slot) and «Загрузить» (slot screen).

- [ ] **Step 1: Write the failing tests**
  - `Continue_LoadsLatestSlot` — two slots with different dates in `MemorySaveStorage` → «Продолжить» starts playing at the newer one.
  - `Continue_ScriptChanged_OpensLoadScreen`.
  - `Continue_DisabledWithoutSaves`.
  - `InGameLoad_Cancel_KeepsRun` — open load from the menu and close it: the same playback instance continues (no parking).
  - `AutoSave_BeforeChoice` — playing up to the first choice writes `auto`.
  - `QuickSaveButtons_OnReadingBar` and `SceneWiring_SavesComponents` (EditMode: builder wires `AutoSave`, `QuickSaveControls`, `auto`/`quick` rows with `RawImage` and date texts, Russian `Texts` incl. `scriptChanged` «Сценарий изменился после этого сохранения — место может не совпасть. Нажмите ещё раз, чтобы загрузить.», `autoSlot` «Автосохранение», `quickSlot` «Быстрое сохранение», `dateFormat` `"dd.MM.yyyy HH:mm"`).
- [ ] **Step 2: Run, expect failures.**
- [ ] **Step 3: Implement.** `GameFlow` creates one `NovelSaves` (thumbnail source on the stage camera) and binds the components; `OpenLoad` from the menu no longer prepares or parks; a successful load from the menu goes to `Playing` and calls `Begin`; `CloseSaveLoad` from the menu just returns to the menu. Builder adds the rows, the two reading-bar buttons «Б. сохр.» / «Б. загр.» (or icons if the bar overflows on 20:9 — check with `ShotTour`) and the «Сохранено» text, regenerates the scene via `BlueHeron/*` menu or `unity run ... -executeMethod BlueHeron.Editor.BlueHeronSceneBuilder.Rebuild`.
- [ ] **Step 4: Run both BlueHeron suites** — green.
- [ ] **Step 5: Commit** — `git commit -m "feat: autosave, quicksave and continue from the latest save"`

### Task 15: Settings panel and endings screen

**Files:**
- Create: `Assets/BlueHeron/Scripts/EndingsView.cs`, `Assets/BlueHeron/Tests/EditMode/EndingsViewTests.cs`, `Assets/BlueHeron/Tests/EditMode/SettingsPersistenceTests.cs`
- Modify: `GameFlow.cs`, `BlueHeronSceneBuilder.cs`, `Main.unity` (regenerated), `SceneWiringTests.cs`, `BackNavigation.cs` and its tests (new screens close on Back)
- Delete: `Assets/BlueHeron/Scripts/WindowMode.cs`, `Assets/BlueHeron/Tests/EditMode/WindowModeTests.cs` (with `.meta`s)

**Interfaces:**
- Consumes: `SettingsView`, `NovelRunner.Settings`, `NovelRunner.Progress`, `ScreenModeSetting`.
- Produces: `EndingsView` with `internal static readonly (string Id, string Title)[] Endings` = `("frontpage", "Первая полоса")`, `("quietwater", "Тихая вода")`, `("steamer", "Пароход")`, `("partner", "Напарник")` (titles to confirm with the user in the final report), unreached rows «???»; `GameScreen.Settings` and `GameScreen.Endings`.

- [ ] **Step 1: Write the failing tests**
  - `EndingsView_ShowsReachedTitles_OthersHidden` — progress with `partner` → that row shows «Напарник», the other three «???».
  - `EndingsView_ListMatchesStory` — the ids equal the reachable endings in the package `ScriptChecker` report for the story (keeps the list honest).
  - `Settings_PersistAcrossRestart` — `JsonSettingsStorage` in a temp directory: change music volume through the view, disable it, build a new runner on the same directory → same value.
  - `SettingsPanel_FromTitleAndMenu`, `EndingsScreen_FromTitle`, `Back_ClosesSettingsAndEndings` (PlayMode / `BackNavigationTests`).
  - `SceneWiring_SettingsAndEndings` — the window mode buttons are gone; the settings panel has four sliders and two toggles with Russian labels («Скорость текста», «Скорость авточтения», «Музыка», «Звуки», «Полный экран», «Пропускать непрочитанное»).
- [ ] **Step 2: Run, expect failures.**
- [ ] **Step 3: Implement**, regenerate the scene, delete `WindowMode`.
- [ ] **Step 4: Run both BlueHeron suites** — green.
- [ ] **Step 5: Commit** — `git commit -m "feat: settings panel and endings screen"`

### Task 16: Builds and the Android check

- [ ] **Step 1: Windows build** via the project's build menu/method; launch it, change music volume and full screen, quit, relaunch: settings kept; quick-save, quit, «Продолжить» returns there; the load screen shows thumbnails and dates.
- [ ] **Step 2: Android.** Build the APK, start `bh_phone` with `-gpu host`, install, play to a line, press Home, `adb shell am kill com.<package>` (read the id from Player Settings), relaunch, «Продолжить» → same place with the stage restored. Close the emulator right after (`adb emu kill`).
- [ ] **Step 3: Record results and screenshots' paths in the ledger.** Commit only source changes, if any (`git commit -m "fix: …"` with a red-green test first).

## Final

- [ ] Whole-branch review on opus over both repos' `feat/saves-data` ranges; fix Critical/Important with red-green tests; both suites green again.
- [ ] Final report: every ruling and deferred minor from the ledger, the ending titles to confirm, and the merge/tag question (`master` in both repos, BlueHeron tag `v1.2`) — merge only on the user's word.

# Saves and data: settings, autosave, quicksave, shared progress, script hash — Design

Source: third of six sub-projects from the backlog section «Возможности, которых нет в пакете (2026-10-24)»:
the items «Настройки», «Автосохранение…», «Данные, общие для всех прохождений» and «Хеш скрипта в
`SaveData`».

## Goal

A player sets text speed, auto speed, music and sound volume, full screen and "skip unread" once, and the
game remembers them. The game saves itself before every choice and when Android sends it to the
background; F5/F9 or two buttons quick-save and quick-load; save slots show a date and a picture of the
stage. Endings reached and CGs seen are kept across playthroughs for a gallery. A save made before the
script was edited warns instead of silently loading in the wrong place.

Done when this works in the package (with tests), the GettingStarted demo and «Синяя Цапля» use it, both
test suites are green, and the user has decided on the merge.

Out of scope: a gallery view in the package (games draw their own from the progress API), a CG gallery in
«Синяя Цапля», a rolling ring of autosaves, a master volume, a façade component that owns the whole game
flow (belongs with the new-novel wizard, sub-project 5), folding `read_lines.json` into the progress file.

## Decisions taken in brainstorming

1. The package ships data, API and ready uGUI components (`SettingsView`, an extended `SaveLoadView`,
   `AutoSave`, `QuickSaveControls`). It does not draw a gallery: endings and CGs are data and API only.
2. Three JSON files in `persistentDataPath`, each behind its own storage interface so tests swap in
   memory: `settings.json`, `progress.json` (endings, CGs), and the existing `read_lines.json` unchanged.
3. One autosave slot `auto`, overwritten each time, and one quicksave slot `quick`. Both show in the load
   screen; neither can be saved into by hand.
4. The script hash covers the segment the saved position depends on: the source lines of the commands
   from the start of the label to the saved command, inclusive; the same for each `gosub` return position.
5. A changed segment makes the load return `ScriptChanged` and touch nothing. `SaveLoadView` shows a
   warning; a second click on the same slot loads anyway.
6. The slot thumbnail shows the stage only, without the interface: the stage camera renders into a small
   texture at the moment of saving.
7. Settings: text speed, auto speed, music volume, sound volume, full screen (desktop only), skip unread.
   Volume is a multiplier in `AudioPresenter`, not an `AudioMixer`.
8. Quicksave: two buttons on the reading bar and F5/F9 on desktop; saving flashes "Saved" for a second;
   quick-load loads at once, without a confirmation; the load button is disabled while `quick` is empty.
9. «Продолжить» on the title loads the most recent save of all slots at once; a separate «Загрузить»
   opens the slot screen.
10. «Синяя Цапля» gets an «Финалы» screen (four rows, unreached ones shown as «???»); no CG gallery.
11. Approach: separate blocks around the runner, the way reading is built (`ReadLog` + `ReadingState` +
    views), not a façade and not everything inside `NovelRunner`.

## 1. Settings (Runtime + UI)

`Runtime/Settings/NovelSettings.cs` — a plain class with a `Changed` event:

| Field | Range | Default | Applied to |
|---|---|---|---|
| `TextSpeed` | 0..1 | 0.5 | `DialogueBoxView.secondsPerCharacter = 0.04 × (1 − v)`; at 1 the line shows whole |
| `AutoSpeed` | 0..1 | 0.5 | `autoDelaySeconds = 2 × (1 − v)`, `autoSecondsPerCharacter = 0.08 × (1 − v)` |
| `MusicVolume` | 0..1 | 1 | `AudioPresenter.MusicVolume` |
| `SfxVolume` | 0..1 | 1 | `AudioPresenter.SfxVolume` |
| `FullScreen` | bool | true | `ScreenModeSetting`, desktop builds only |
| `SkipUnread` | bool | false | `ReadingState.SkipUnread` |

- The 0.5 defaults give exactly today's numbers (0.02 s per character, 1 s auto delay, 0.04 s per
  character in auto), so a player who never opens settings sees no change.
- Out-of-range values (hand-edited file) are clamped on load and on set.
- Storage: `ISettingsStorage` + `JsonSettingsStorage` (`settings.json`). A missing file gives defaults
  silently; a corrupt one logs one `NovelForge:` warning and gives defaults. A write failure logs one
  `NovelForge:` error per session and throws nothing.
- `NovelRunner.Settings` is created lazily on first access (from `NovelRunner.SettingsStorage`, null meaning
  the JSON file), so a title screen can show settings before any `Prepare`. The runner applies settings on
  every `Changed` and again in every `Prepare`, because each run gets a fresh `ReadingState`.
- `AudioPresenter` gets `MusicVolume` and `SfxVolume`. Every place that now sets a source to `1f`
  (crossfade end, stop, reset, sfx voices) uses the matching volume instead, and a fade from or to "full"
  means "to the current volume". A change is heard at once on playing music.
- Full screen: «Синяя Цапля»'s `WindowMode` moves into the package as `ScreenModeSetting` (with its 16:9
  window at 75 % of the display width, shrunk to 80 % of its height on very wide displays). It acts only
  under `UNITY_STANDALONE`; elsewhere the field is kept and ignored.
- `UI/SettingsView.cs` — every field optional: text speed and auto speed sliders, music and sound volume
  sliders, full screen and skip-unread toggles. A field left empty is not shown; the full screen toggle
  hides itself outside desktop builds. Changes apply at once; the file is written when the panel closes
  (`OnDisable`) and on application pause, not on every slider step.

## 2. Progress shared by all playthroughs (Runtime)

`Runtime/Progress/PlayerProgress.cs`:

- `MarkEnding(name)`, `HasEnding(name)`, `Endings` (read-only); `MarkCg(id)`, `HasSeenCg(id)`, `SeenCgs`;
  a `Changed` event.
- Names are kept as they are, without a script prefix: ending names and CG ids are unique within a game.
  (`ReadLog` prefixes with the script name because line ids repeat across scripts.)
- Storage: `IProgressStorage` + `JsonProgressStorage`, `progress.json` as
  `{"endings": [...], "cgs": [...]}`. Writes are rare, so every new mark writes at once. A corrupt file
  logs one `NovelForge:` warning and gives empty progress; a write failure logs one error per session.
- `StoryContext.Progress` (may be null, like `Reading`):
  - `end <ending>` marks the ending;
  - `cg <id>` marks the CG, also while skipping; `cg hide` marks nothing.
- Replaying a saved scene after a load marks nothing: that CG was marked when it was first shown.
- `NovelRunner.Progress` is lazy like settings, so an endings screen on the title works before `Prepare`;
  `NovelRunner.ProgressStorage` swaps the storage, like `ReadLogStorage`.
- `StoryWalker` and the script checks run with no progress, so walking the branches records nothing.

## 3. Save data, script hash, thumbnail (Runtime)

New optional `SaveData` fields:

- `SavedAtUtc` (`DateTime?`) — the slot date;
- `PositionHash` (`string`) and `CallStackHashes` (`string[]`, parallel to `CallStack`);
- `Thumbnail` (`byte[]`, JPEG) — inside the JSON (Newtonsoft writes it as base64), not a separate file, so
  `ISaveStorage` stays one call per slot and no orphan pictures are left. About 20 KB per slot at
  320×180, quality 75.

`SchemaVersion` stays 2: a save without the new fields loads with no date, no picture and no hash check.
Bumping the version would make every existing save "incompatible".

**Segment hash.** The compiler passes `NovelScript` the source text of each command's line, trimmed.
`NovelScript.SegmentHash(ScriptPosition)` hashes the texts of the commands from the label start (command 0
for `Label == null`) to the position's command inclusive, joined with `\n`, with FNV-1a 64-bit over UTF-8,
as 16 lowercase hex characters. (`string.GetHashCode` differs between runs.) A position that does not
resolve, or the finished position, has a null hash. Not changing the hash: comments, blank lines,
indentation, edits in other labels, edits below the saved command. Changing it: any edit of a command line
in the segment, including a typo fix in a line of text — a rare, safe false alarm. A multi-line construct
counts by the line of the command it compiles to (the options of a `choice` do not move the position).

**Load check.** `SaveLoadController.LoadInto(slotId, ignoreScriptChanges = false)`:

1. The existing checks (schema, script id, positions resolve).
2. When the save has hashes, the position and every call stack entry are hashed on the current script
   and compared. Any difference → new status `SaveLoadStatus.ScriptChanged`, with `Data` set, nothing
   touched.
3. With `ignoreScriptChanges: true` it loads as today, including the existing "offset past the end of the
   label → label start" fallback.

`SaveTo` writes `SavedAtUtc`, the hashes and the thumbnail.

**Thumbnail.** `ISaveThumbnailSource { byte[] Capture(); }`. `CameraThumbnailSource(Camera camera, int
width = 320)` takes the height from the screen's aspect ratio (a 20:9 phone is not cropped), renders the
camera into a temporary `RenderTexture`, reads it into a `Texture2D`, encodes JPEG, and releases both. The
interface is a separate overlay canvas, so it is not in the picture, and capture is synchronous: it works on
pause, before a choice and with the menu open. No source → no picture. A capture failure logs one
`NovelForge:` error and the save goes on without a picture.

**Write result.** `ISaveStorage.Save` returns `bool`. `JsonSaveStorage` catches IO and serialization
errors, logs one `NovelForge:` error and returns `false`, so an autosave on pause never throws and "Saved"
never lies. `SaveLoadController.SaveTo` returns the same `bool`.

## 4. `NovelSaves`, autosave, quicksave, continue (UI)

**`UI/NovelSaves.cs`** — a plain class the game creates once:
`new NovelSaves(NovelRunner runner, NovelScriptAsset story, ISaveStorage storage, string scriptId,
ISaveThumbnailSource thumbnails = null)`.
Today a `SaveLoadController` must be rebuilt for every run; `NovelSaves` hides that.

- `bool Save(string slotId)` — snapshot of the current run plus thumbnail; false (and a log line) when no
  run is prepared or the write failed.
- `SlotInfo Peek(string slotId)` — exists, `SavedAtUtc`, thumbnail bytes, status (`Success`, `NotFound`,
  `Incompatible`, `ScriptMismatch`, `ScriptChanged`). Changes nothing.
- `SaveLoadResult Load(string slotId, bool ignoreScriptChanges = false)` — first checks the slot against a
  separately compiled copy of `story`; only on success calls `runner.Prepare(story)` and restores.
  A failed load from inside the game therefore leaves the running story alone (no more parking it in
  memory). It does not call `Begin`: the game switches screens first.
- `string LatestSlot(IEnumerable<string> slotIds)` — the existing slot with the latest `SavedAtUtc`;
  slots without a date (old saves) come last; null when none exist.

`SaveLoadController` stays as the lower layer.

**Runner.** New event `NovelRunner.BeforeChoice`: `ChoiceCommand` raises it through
`StoryContext.BeforeChoice` after resetting skip and before showing the options. The pointer is still on the
choice, so loading that save brings back the same options. New `NovelRunner.IsRunning`: begun and not
finished or stopped.

**`UI/AutoSave.cs`** (component) writes slot `auto` (configurable) on `BeforeChoice`, and on
`OnApplicationPause(true)` and `OnApplicationQuit` while `IsRunning`. The title and the load screen never
autosave.

**`UI/QuickSaveControls.cs`** (component): optional quicksave and quickload buttons, F5/F9 through the old
`Input` (like `ReadingKeyboardInput`), an optional "Saved" text shown for 1 s of unscaled time (visible
while the game is paused). Quick-load loads `quick` and calls `Begin` itself, since the player is already
on the story screen; the load button is disabled while `quick` does not exist. A `Loaded` event lets the
game close history and similar panels.

**`SaveLoadView`.**

- `Initialize(NovelSaves)` replaces `Initialize(SaveLoadController)`.
- `SlotUI` gets optional `RawImage thumbnail`, `TMP_Text date`, and `bool loadOnly` (for `auto` and
  `quick`: disabled in save mode).
- `Texts` gets `dateFormat`, `scriptChanged`, and the labels of the auto and quick slots.
- `ScriptChanged` shows the warning; a second click on the same slot loads with `ignoreScriptChanges`;
  clicking another slot or reopening the view clears the pending slot.
- Thumbnail textures are destroyed when the view refreshes or is destroyed.

**Continue** is the game's: `saves.LatestSlot(...)` → `Load`. On `ScriptChanged` the game opens the load
screen, where that slot shows the warning.

## 5. Demo, «Синяя Цапля», tests, versions

**GettingStarted demo.** `DemoFlow` moves to `NovelSaves`, adds `AutoSave`, `QuickSaveControls` and a
`SettingsView` panel; the load screen gets `auto` and `quick` rows; «Continue» loads the latest slot. The
scene is patched inside BlueHeron by a guarded editor script (aborts unless the uGUI classes resolve and
every reference set before is still set; no `--- !u!115` stubs), then copied back — never saved from a
TestProject~ batch run.

**«Синяя Цапля»** (scene changes only through `BlueHeronSceneBuilder.Rebuild`):

- A settings panel from the menu and the title; the full screen / windowed buttons move into it;
  `WindowMode` is deleted in favour of the package's `ScreenModeSetting`, its tests move to the package.
- `AutoSave`, `QuickSaveControls` (buttons on the reading bar), `auto`/`quick` rows with thumbnails and dates.
- «Продолжить» loads the latest save; «Загрузить» opens the slot screen.
- `GameFlow` drops parking the run in `MemorySaveStorage`; the class stays for tests.
- An «Финалы» screen from the title: four rows with Russian titles mapped from the Latin ending names,
  unreached ones as «???».

**Package tests.**

- EditMode: settings (clamping, corrupt file, defaults equal today's numbers, application to the dialogue
  box, audio and reading state, lazy creation before `Prepare`); progress (`end`, `cg`, `cg hide`, corrupt
  file, no marks from the walker); segment hash (what changes it and what does not); `ScriptChanged` and
  `ignoreScriptChanges`; an old save without hashes; `Save` returns false on a write error; `NovelSaves`
  (a failed load leaves the run alone, `LatestSlot` ordering, `Peek` changes nothing); `SaveLoadView`
  (date, `loadOnly`, second click, pending slot cleared); `AutoSave` and `QuickSaveControls` logic.
- PlayMode: autosave before a choice → load returns to the same options; quick-load in the middle of a run.

**«Синяя Цапля» tests.** Settings persist across a simulated restart; an ending is recorded after a
playthrough; «Продолжить» opens the latest slot; the scene builder wires the new components. Suites:
`CONTENT_COMPLETE=1 bash tools/run-tests.sh EditMode` and `bash tools/run-tests.sh PlayMode`.

**Android check.** One run on the `bh_phone` emulator (`-gpu host`): background the game, kill the
process, «Продолжить» returns to the same place. The emulator is closed right after.

**Versions and branches.** Package 0.4.0 (breaking: `SaveLoadView.Initialize`, `ISaveStorage.Save` returns
`bool`). USAGE gets a section «Сохранения и данные»; the backlog items are ticked. Branch `feat/saves-data`
in both repositories; merging into master and the «Синяя Цапля» tag `v1.2` only on the user's word.

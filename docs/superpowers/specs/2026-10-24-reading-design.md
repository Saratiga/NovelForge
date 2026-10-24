# Reading: history, skip and auto — Design

Source: backlog section "Возможности, которых нет в пакете" (2026-10-24), first sub-project of six. The
other five (script checks, saves and data, author tools, scene and UI, small tools) get their own specs.

## Goal

A player can reread past lines, let the story advance on its own, and fast-forward through lines already
read in any earlier playthrough. Done when this works in the package (with tests), in the GettingStarted
demo, and in «Синяя Цапля» released as v1.1: on Windows through Ctrl, the mouse wheel and buttons, on
Android through buttons.

Out of scope: a settings screen (the "skip everything" switch is a property here; its UI comes with the
saves-and-data sub-project), typewriter text (already in `DialogueBoxView.secondsPerCharacter`), voice.

## Decisions taken in brainstorming

- Approach: reading state lives in Runtime next to saves; UI only renders it and changes the mode.
- Skip passes read lines only by default; `SkipUnread` lets a game pass unread lines too.
- History is part of a save: the last `HistoryLimit` entries come back after a load.
- The read log is keyed by script and line id and shared by every playthrough.

## 1. Reading state (Runtime)

`ReadingState` (new, `NovelForge.Runtime`), reachable as `StoryContext.Reading`. `NovelRunner.Prepare`
creates one per run.

- `ReadingMode Mode` — `Normal`, `Auto`, `Skip`. Setting it raises `event Action<ReadingMode> ModeChanged`
  when the value changes.
- `bool SkipUnread` — default `false`.
- `int HistoryLimit` — default 100. `IReadOnlyList<HistoryEntry> History`; `AddHistory(HistoryEntry)`
  drops the oldest entry past the limit; `RestoreHistory(IEnumerable<HistoryEntry>)` replaces the list
  (null means empty) and applies the limit.
- `ReadLog ReadLog` — `bool IsRead(string key)`, `void MarkRead(string key)`.

`HistoryEntry` (serializable class): `HistoryEntryKind Kind` (`Line`, `Choice`), `string CharacterId`
(null for narration and choices), `string Text` (already localized).

`ReadLog` keys are `<script name>:<line id>`, where the script name is the `NovelScriptAsset` name and the
line id is the line's localization id (explicit `@id` or generated `<label>_<ordinal>`). Inserting a line
inside a label renumbers the generated ids after it, and those lines read as unread again; USAGE.md says
so and recommends `@id` for scripts edited after release. `ReadLog` is created with an `IReadLogStorage`
(`Load() → IEnumerable<string>`, `Save(IReadOnlyCollection<string>)`); `JsonReadLogStorage` writes
`read_lines.json` under `Application.persistentDataPath`. `ReadLog.Flush()` writes only when something was
marked since the last write.

Who writes:

- `SayLineCommand` passes `alreadyRead` to the presenter, and after `ShowLine` returns (the player moved
  on) adds a `Line` entry and marks the line read. Recording after the line, not before, keeps a load
  from doubling the entry: a save points at the line on screen, which plays again after loading.
- `ChoiceCommand` sets `Skip` to `Normal` before the options show (the player decides with the skip toggle
  off and fades running normally), and after a selection adds a `Choice` entry with the chosen text and
  flushes the read log.
- `IDialoguePresenter.ShowLine(characterId, text, emotion, position, alreadyRead)` — breaking change to
  the interface; the package version goes from 0.1.0 to 0.2.0.

In `Skip` mode:

- `WaitCommand` returns at once.
- `PlaySfxCommand` plays nothing.
- Fades finish in one frame. The presenters already take time from `IDeltaTimeSource` (`ActorView`,
  `BackgroundPresenter`, `AudioPresenter`). `NovelRunner` gives them one shared
  `ReadingDeltaTimeSource`: Unity's delta time normally, `float.MaxValue / 4` while skipping (large enough
  to end any fade, small enough that adding it to elapsed time does not overflow). `NovelForge.Runtime`
  grants `InternalsVisibleTo("NovelForge.UI")` so `NovelRunner` can set the presenters' internal
  `TimeSource` fields.
- Skip stops (mode back to `Normal`) at an unread line when `SkipUnread` is false, at a choice, and when
  the script ends.

## 2. Dialogue box and controls (UI)

`DialogueBoxView.ShowText(name, color, text, alreadyRead)` reads `Reading.Mode` (set by
`DialoguePresenter` from the runner):

- `Normal` — as today: typewriter, first click completes the line, second click moves on.
- `Auto` — typewriter; once the line is complete, waits `autoDelaySeconds + autoSecondsPerCharacter ×
  length` (defaults 1 s and 0.04 s, inspector fields) and moves on.
- `Skip` with a read line or `SkipUnread` — text appears whole, moves on after `skipLineSeconds` (0.05 s).
  `DialogueBoxView` keeps its own Unity time source, not the shared skipping one, so this pause is real.
- `Skip` with an unread line and `SkipUnread` false — sets `Normal` and shows the line as usual.
- A click in `Auto` or `Skip` sets `Normal` and is consumed: the line stays on screen. Stopping a fast
  skip must not jump one more line.

New components in `NovelForge.UI`:

- `ReadingControlsView` — optional `Toggle autoToggle`, `Toggle skipToggle`, `Button historyButton`. A
  missing reference means that control does not exist. Toggles follow `ModeChanged` (without firing their
  own change handlers), so the skip toggle goes dark when skip stops by itself.
- `HistoryView` — full-screen panel with a `ScrollRect`, an entry template (`HistoryEntryView`: name
  `TMP_Text`, body `TMP_Text`) and an optional close button. Entries: a line shows the speaker's display
  name in their colour from `CharacterLibrary` and the text; narration shows text only; a choice shows
  "→ text" in the template's choice style (`HistoryEntryView.choiceColor`). The panel blocks raycasts, so
  the advance button underneath cannot be clicked while it is open. `Open()` sets `Normal`, builds the
  list and scrolls to the bottom; `Close()` hides it. Closes on its button, on Esc and on scrolling down
  past the bottom (through `ReadingKeyboardInput`). `IsOpen` tells the game whether Back should close it.
- `ReadingKeyboardInput` — desktop input on the legacy Input Manager, inside `#if
  ENABLE_LEGACY_INPUT_MANAGER` (compiles to nothing without it): Ctrl held = `Skip` while held, back to
  `Normal` on release only if Ctrl started it; wheel up opens history; Esc and wheel down at the bottom
  close it.

`NovelRunner` gets optional references to `ReadingControlsView`, `HistoryView` and `ReadingKeyboardInput`
and hands them the new run's `ReadingState` in `Prepare`, the same way it wires presenters today.

## 3. Saves, errors, tests, rollout

Saves:

- `SaveData.History` — `List<HistoryEntry>`, the last `HistoryLimit` entries. Schema version stays 2: an
  old save has no field and loads with empty history.
- `SaveLoadController.SaveTo` writes history and flushes the read log. `LoadInto` restores history
  together with variables and scene, only on success; any other status leaves the running game untouched,
  as today.

Read log persistence: flushed at every choice, on save, after every 20 new marks, and from
`NovelRunner.OnApplicationPause(true)` and `OnDestroy`. Android may kill a backgrounded game without
notice, so the periodic flush matters as much as the pause hook.

Errors, in the package's style (no exceptions, one clear log line):

- Corrupt `read_lines.json`: warning, the log starts empty, the game goes on.
- Write failure: one error per `JsonReadLogStorage` instance, not one per line.
- `HistoryView` without an entry template: error, `Open()` does nothing.
- `Reading` null in `StoryContext` (a game building the context by hand): commands behave as today,
  lines count as unread.

Tests (package):

- EditMode: `ReadingState` (limit, `ModeChanged` fires once per change, restore); `ReadLog` (flush only
  when dirty, every 20 marks); `JsonReadLogStorage` (round trip, corrupt file, missing file); save with
  history and an old save without it; `SayLineCommand` records after the presenter returns and passes
  `alreadyRead`; `ChoiceCommand` records and leaves skip; `WaitCommand` and `PlaySfxCommand` in skip;
  `ReadingDeltaTimeSource`; `DialogueBoxView` with fake time and input (auto delay, skip read and unread,
  click stops the mode and does not advance); `HistoryView` builds entries for line, narration and
  choice.
- PlayMode (TestProject): a script played once, then replayed in skip, stops at its choice with the
  lines before it read; history shows the lines after a load.

Rollout:

- Package: version 0.2.0; USAGE.md section "Чтение: история, пропуск, авто"; GettingStarted demo gets
  the controls and the history panel; backlog corrected (typewriter exists; save schema version exists,
  a script hash in saves remains).
- «Синяя Цапля»: `BlueHeronSceneBuilder` adds «Авто», «Пропуск», «История» under the dialogue box in the
  game's style and a history panel; they hide with the rest of the UI on H; Android Back closes history
  first, then reveals hidden UI, then opens the menu; a PlayMode test; Windows and APK rebuilt, a short
  emulator check (emulator closed right after); tag v1.1 after the user approves the merge.

Order: package first on `feat/reading` in NovelForge, then the game on its own branch. A fresh reviewer
after every task and a final branch review.

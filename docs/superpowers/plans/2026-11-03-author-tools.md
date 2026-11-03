# Author Tools Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task by task. Steps use checkbox (`- [ ]`) syntax for tracking. A fresh reviewer subagent (sonnet) checks every task; a final whole-branch review runs on opus.

**Goal:** Start from a label, live reload, a Story Debugger window, problems on the line in the script editor, and graph statistics.

**Architecture:** Two additions to `NovelRunner` (start request, `Reload`); everything else in `NovelForge.Editor`, built from pure units (`ScriptVariables`, `StoryDebugState`, `ScriptLineLayout`, `ScriptStats`) with thin IMGUI on top.

**Tech Stack:** Unity 6000.6, C#, IMGUI, NUnit via `unity test`.

**Spec:** `docs/superpowers/specs/2026-11-03-author-tools-design.md` (signatures and behaviour live there; this plan does not repeat them).

## Global Constraints

- Every task follows TDD: failing test, run, implement, run, commit. Each ends with its test run and a commit ending in `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Package tests: `unity test TestProject~ --mode EditMode` and `--mode PlayMode`. Game tests: `CONTENT_COMPLETE=1 bash tools/run-tests.sh EditMode` and `bash tools/run-tests.sh PlayMode`.
- Player-path errors are one `NovelForge:` log line and no exception.
- Game tests swap `SettingsStorage`, `ProgressStorage`, `ReadLogStorage` to memory.
- Never save a scene from a `TestProject~` batch run. The tasks here change no scene.
- In BlueHeron: LF line endings; revert dirty `Assets/BlueHeron/Fonts/*SDF.asset` with `git checkout`, never commit them.
- Decisions and deferred minors go to `.superpowers/sdd/author-tools/progress.md`. Deferred backlog minors are not fixed here.
- Do not commit the stray root file `throw`.

## Review Focus

Each line's test belongs to the named task.

1. Two saves in quick succession: the second `Reload` arrives during the first's replay. The instant-fade flag must end up off and the line shown once (Task 4).
2. A saved request comes back through JSON with `long` values: `if x == 3` must still work after the start (Task 3).
3. An import that did not change the text must not retype the current line (Task 7).
4. A broken window state: no runner, a runner not prepared, a destroyed runner, a bad literal in the add row. Show a message, throw nothing (Tasks 5, 6).
5. CRLF scripts and the first label at command 0: layout, stats and `FindPath` give correct lines and zero choices (Tasks 2, 9, 10).

---

### Task 1: Verifications

**Files:** temporary only; nothing kept except notes in the ledger.

- [ ] In `TestProject~`, a throwaway PlayMode or Editor test: load a `.nfscript`, keep the reference, rewrite the file, `ImportAsset`; assert the reference is not null and `Source` is new. Record the result; on failure switch to the spec's by-path fallback in Tasks 4 and 7.
- [ ] In a throwaway `EditorWindow` in BlueHeron: `DrawRect` over a wrapped `TextArea` at `ScriptLineLayout`-style positions, on the 1694-line story. Screenshot with computer use or ask the user. Record: does it draw, do lines match, ms per `CalcHeight` pass. Pick highlight or the gutter-only fallback, and per-keystroke or after-pause layout.
- [ ] Delete the throwaway code. Write both results to the ledger.

### Task 2: `ScriptVariables`, literals, `FindPath`

**Files:** Create `Editor/ScriptVariables.cs`. Modify `Runtime/Parsing/ScriptCompiler.cs`, `Editor/Checks/StoryWalker.cs`. Test `Tests/Editor/ScriptVariablesTests.cs`, `Tests/Editor/Checks/StoryWalkerPathTests.cs`.

**Interfaces:** Produces `ScriptCompiler.TryParseLiteral(string token, out object value)` (internal); `ScriptVariables.Find(string source) -> IReadOnlyList<(string Name, Type Type)>`, first literal wins on a type conflict; `StoryPath`, `StoryWalker.FindPath` per spec.

- [ ] Tests: `Find` returns names and types from `set` and `if`, in first-seen order; a name in both once; `TryParseLiteral` for `true`, `3`, `1.5`, `"a"`, and false for `abc`.
- [ ] Tests for `FindPath`: straight path; through a choice (`ChoicesTaken == 1`, variables from the branch); inside a `gosub` (`Snapshot.CallStack` filled); `bg` and an actor before the label appear in `Scene`; unreachable and missing labels give null; first label at command 0 gives zero choices; CRLF source.
- [ ] Implement. Refactor `ParseLiteral` to call `TryParseLiteral`. `FindPath` reuses `Walk` with a stop on `CurrentIndex == labelStart`, and returns the session's state at that moment.
- [ ] Run EditMode; commit `feat: variables of a script and a walked path to a label`.

### Task 3: Start request in the runner

**Files:** Create `UI/StoryStartRequest.cs`. Modify `UI/NovelRunner.cs`, `UI/AssemblyInfo.cs`, `Editor/NovelForge.Editor.asmdef`. Test `Tests/UI/NovelRunnerStartRequestTests.cs`, `Tests/PlayMode/StartRequestPlayModeTests.cs`.

**Interfaces:** Produces `StoryStartRequest`, `NovelRunner.PendingStart`, `HasStartRequest`, `CurrentScript` per spec.

- [ ] Tests: position, stack, variables and scene applied by `Prepare`; `HasStartRequest` false afterwards; a second `Prepare` starts from the beginning; wrong script and lost label log one error and start from the beginning; failed compile keeps the request; `CurrentScript` set; `long` value with `if x == 3` takes the true branch.
- [ ] PlayMode test: request, `Prepare`, `Begin`: the first line shown is the label's; background replayed.
- [ ] Implement. Add the UI reference to the Editor asmdef and `InternalsVisibleTo("NovelForge.Editor")`.
- [ ] Run both modes; commit `feat: NovelRunner starts from a request`.

### Task 4: `Reload`, fades and music

**Files:** Create `UI/StoryReloadResult.cs`. Modify `UI/NovelRunner.cs`, `Runtime/Reading/ReadingDeltaTimeSource.cs`, `Runtime/Commands/SceneState.cs`, `Runtime/Content/AudioPresenter.cs`. Test `Tests/UI/NovelRunnerReloadTests.cs`, `Tests/Runtime/AudioPresenterTests.cs`, `Tests/Runtime/Reading/ReadingDeltaTimeSourceTests.cs`, `Tests/PlayMode/ReloadPlayModeTests.cs`.

**Interfaces:** Produces `StoryReloadStatus`, `StoryReloadResult`, `NovelRunner.Reload(string)`, `NovelRunner.LoadedSource` (internal: the text the run compiled), `ReadingDeltaTimeSource.Instant` (bool; `DeltaTime` returns `SkipStep` while set), `SceneState.Replay(context, runDetached, bool includeMusic = true)`, `AudioPresenter.IsSteadyOn(string)`.

- [ ] Tests: `NotRunning`, `CompileError` (with `Line`), `PositionLost` (position label gone; stack label gone) leave `Playback` the same object; `Reloaded` makes a new `Playback`, keeps `Context`, variables, history; `LoadedSource` updated.
- [ ] Tests: `IsSteadyOn` true on a playing track, false on another track, no track, mid-crossfade; `Replay` with `includeMusic: false` does not call `PlayMusic`.
- [ ] PlayMode tests: edit the current line, same position shows the new text; music source and `time` not restarted; two `Reload` calls on consecutive frames leave `Instant` false and one line shown.
- [ ] Implement. Extract the shared view reset from `Prepare`. `Instant` is set around the replay in the coroutine and cleared in a path that also runs when a new reload begins.
- [ ] Run both modes; commit `feat: NovelRunner.Reload continues an edited script at the same position`.

### Task 5: `StoryDebugState` and the window in Play Mode

**Files:** Create `Editor/Debugger/StoryDebugState.cs`, `Editor/Debugger/VariableTableGUI.cs`, `Editor/Debugger/StoryDebuggerWindow.cs`. Test `Tests/Editor/Debugger/StoryDebugStateTests.cs`.

**Interfaces:** Consumes `CurrentScript`, `ScriptVariables.Find`, `TryParseLiteral`. Produces `StoryDebugState.Capture(NovelRunner) -> StoryDebugState` with `Status`, `Script`, `Ending`, `Position`, `Stack`, `Variables` (`Position`/`Stack` items: `Label`, `Offset`, `Line`); `VariableTableGUI.Draw(IReadOnlyList<(string, Type)> known, IReadOnlyDictionary<string, object> values, Action<string, object> onChange)`, plus the static `VariableTableGUI.Convert(object edited, object current)`; menu `NovelForge/Story Debugger`.

- [ ] Tests: `Capture` on a null runner, a runner not prepared, not begun, running inside a `gosub` (nearest return first), finished. `Convert` turns `long` to `int` and `double` to `float`.
- [ ] Implement the window's Play Mode view per spec section 3. A bad literal in the add row shows a message and changes nothing. A click on a position calls `NovelScriptEditorWindow.Open(path, line)`.
- [ ] Run EditMode; commit `feat: Story Debugger shows and edits the running story`.

### Task 6: Window outside Play Mode, passing the request

**Files:** Create `Editor/Debugger/StartRequestBridge.cs`. Modify `Editor/Debugger/StoryDebuggerWindow.cs`, `Editor/NovelScriptEditorWindow.cs`. Test `Tests/Editor/Debugger/StartRequestBridgeTests.cs`.

**Interfaces:** Consumes `FindPath`, `VariableTableGUI`, `StoryStartRequest`. Produces `StartRequestBridge.Store(StoryStartRequest)`, `Take() -> StoryStartRequest` (erases), `Build(NovelScriptAsset, string label, overrides) -> StoryStartRequest`, `StartRequestBridge.Play(request)`.

- [ ] Tests: `Store` then `Take` round-trips position, stack, variables and scene; second `Take` returns null; `Build` puts overrides over path values; an unreachable label gives an empty scene and stack with the label position, and a warning message; a `FindPath` exception counts as unreachable. Nearest label above a caret line: `NearestLabelAbove(text, caretIndex)`; null before the first label; CRLF.
- [ ] Implement per spec section 1: `[InitializeOnEnterPlayMode]` and clearing on `EnteredEditMode`, label list with search, overrides in `SessionState` per script GUID, reset button, disabled button in Play Mode, "Play from here" in the script editor toolbar.
- [ ] Run EditMode; commit `feat: Play from label in the Story Debugger and the script editor`.

### Task 7: Live reload postprocessor

**Files:** Create `Editor/Debugger/LiveReload.cs`. Modify `Editor/Debugger/StoryDebuggerWindow.cs`. Test `Tests/Editor/Debugger/LiveReloadTests.cs`.

**Interfaces:** Consumes `Reload`, `LoadedSource`, `CurrentScript`. Produces `LiveReload.Enabled` (`EditorPrefs`, default true), `LiveReload.LastResult`, `LiveReload.RunnersToReload(IEnumerable<NovelRunner>, NovelScriptAsset, string source)`.

- [ ] Tests: `RunnersToReload` takes the runner with this script and different text; skips another script, and the same text (Review Focus 3).
- [ ] Implement `AssetPostprocessor`, `delayCall`, the console line from the spec, the toggle and result in the window.
- [ ] Run EditMode; commit `feat: live reload applies an imported script in Play Mode`.

### Task 8: `ScriptChecker.Quick` and `IsError`

**Files:** Modify `Editor/Checks/ScriptChecker.cs`, `Editor/Checks/ScriptIssue.cs`. Test `Tests/Editor/Checks/ScriptCheckerTests.cs`.

**Interfaces:** Produces `ScriptChecker.Quick(string, ScriptCheckProfile) -> IReadOnlyList<ScriptIssue>` (null profile allowed: default limits, no libraries), `ScriptIssue.IsError`, `ScriptChecker.FindProfile(NovelScriptAsset)`.

- [ ] Tests: compile error alone; graph and line issues together with a null profile; `IsError` for each kind per spec; existing `Run` tests stay green.
- [ ] Implement; `Run` calls `Quick`.
- [ ] Run EditMode; commit `feat: quick script checks and issue severity`.

### Task 9: Gutter, highlight, list, jump

**Files:** Create `Editor/ScriptLineLayout.cs`. Modify `Editor/NovelScriptEditorWindow.cs`. Test `Tests/Editor/ScriptLineLayoutTests.cs`, `Tests/Editor/NovelScriptEditorWindowLineTests.cs`.

**Interfaces:** Consumes `Quick`, `IsError`, `FindProfile`, Task 1's result. Produces `ScriptLineLayout.Compute(string, Func<string, float>) -> IReadOnlyList<(float Top, float Height)>`; `NovelScriptEditorWindow.Issues` (internal); `MarkForLine(IReadOnlyList<ScriptIssue>, int line)` (internal; error wins).

- [ ] Tests: `Compute` on empty text (one line), empty lines, CRLF (no extra line), wrapped height from a stub, tops accumulate; `MarkForLine`. Window: issues recomputed only after the 0.3 s pause; walker issues cleared by the next edit.
- [ ] Implement per spec section 4, replacing `ReparseIfNeeded` and `DrawErrorPanel`. `JumpToLine` scrolls by the layout; remove `ScrollYForLine` and its tests if unused.
- [ ] Run EditMode; commit `feat: script problems on the line in the script editor`.

### Task 10: Graph statistics

**Files:** Create `Editor/ScriptStats.cs`. Modify `Editor/NovelBranchGraphWindow.cs`. Test `Tests/Editor/ScriptStatsTests.cs`.

**Interfaces:** Produces `ScriptStats.Compute(string, int) -> ScriptStats` with `PerLabel` (name to `(int Words, int Minutes)`), `BeforeFirstLabel`, `Total`.

- [ ] Tests: labels counted separately; before-first-label part; narration counted; `@id`, `#emotion`, position tags not counted; choice options not counted; CRLF; total equals the sum; minutes round like `ScriptChecker`.
- [ ] Implement with `ParseDialogueRest` and `ParseNarrationRest`. Node title suffix `120 words · 1 min`; panel total labelled "all text of the script, not one playthrough". Speed from `FindProfile`, else 150.
- [ ] Run EditMode; commit `feat: words and reading time in the graph window`.

### Task 11: Demo, docs, version

**Files:** Modify `Samples~/GettingStarted/DemoFlow.cs`, `USAGE.md`, `docs/backlog.md`, `package.json`.

- [ ] `DemoFlow.Start`: `if (runner.HasStartRequest) OnNewGame(); else ShowTitle();`.
- [ ] `USAGE.md`, section «Инструменты автора»: the four tools, the game's one line, all known limits from the spec. Backlog: tick the four items and statistics; add the stale-window item. Version `0.5.0`.
- [ ] Run both modes in full; commit `docs: author tools in USAGE and the demo; version 0.5.0`.

### Task 12: «Синяя Цапля»

**Files (in `G:\ClaudeProjects\BlueHeron`, branch `feat/author-tools`):** Modify `Assets/BlueHeron/Scripts/GameFlow.cs`, `ProjectSettings/ProjectSettings.asset` (`bundleVersion` per the game's versioning). Test: `Assets/BlueHeron/Tests/PlayMode/` new `StartRequestTests.cs`.

- [ ] PlayMode test: `NovelRunner.PendingStart` set before the scene starts; `GameFlow.Current == Playing`, title hidden, first line is the label's. Storages in memory. The test clears `PendingStart` in teardown.
- [ ] `GameFlow.Start` line. v1.3.
- [ ] Run both game suites; revert font churn; commit with LF.

### Task 13: By hand and final review

- [ ] In BlueHeron's editor, the spec's manual scenario: start from a late label, edit a line, edit a variable, add a script error, look at gutter and highlight. Screenshot, or ask the user to look. Fix what fails in its owning task's files.
- [ ] Whole-branch review on opus, both repos. Fix findings or log them.
- [ ] Report: every ruling and deferred minor from the ledger. Merge and tag only on the user's word.

# Script checks Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An `end <ending>` command, source line numbers in compiled scripts, and a script check report (window + API) in NovelForge, with «Синяя Цапля» moved onto them.

**Architecture:** Runtime gains `EndCommand` and `NovelScript.LineOf`. Editor gains `StoryWalker` (moved from the game, now line-aware and keyed on `end`), `ScriptLineChecks` (variables, lengths, content ids through `DslGrammar`), `ScriptCheckProfile` + `ScriptChecker` + `ScriptCheckReport`, and `ScriptCheckWindow`. The game deletes its copies and tests the package report.

**Tech Stack:** Unity 6000.6.0f1, C#, NUnit via Unity Test Framework, `unity` CLI, Python 3 for the draft export tool.

**Spec:** `docs/superpowers/specs/2026-10-24-script-checks-design.md`

## Global Constraints

- Package tests: `unity test TestProject~ --mode EditMode --output TestProject~/TestResults.xml` (PlayMode: `--mode PlayMode`), pass = `failed="0"`. Never save a scene from a TestProject~ batch run (uGUI does not resolve there).
- BlueHeron tests: `CONTENT_COMPLETE=1 bash tools/run-tests.sh EditMode` and `bash tools/run-tests.sh PlayMode` in `G:\ClaudeProjects\BlueHeron`.
- Defaults pinned by the spec: `maxLineLength = 180`, `maxChoiceLength = 60`, `wordsPerMinute = 150`, `randomRuns = 500`, `seed = 1`; walk budgets `maxStepsPerSegment = 100000`, `maxStates = 20000`, random-run `maxSteps = 1000000`.
- Issue kinds exactly: `CompileError`, `BrokenReference`, `UnreachableLabel`, `ReadNeverSet`, `SetNeverRead`, `LongLine`, `LongChoice`, `MissingContent`, `DeadEnd`, `Loop`.
- Line numbers are 1-based source lines; 0 means "no line" (null profile, out-of-range index).
- `end` takes exactly one identifier. Save schema version stays 2 (`SaveData.Ending` optional). Package version 0.3.0.
- Error style: no exceptions on author/player paths; walk and random runs set `Debug.unityLogger.logEnabled = false` and restore it in `finally`.
- Branches: `feat/script-checks` in NovelForge (exists, spec committed), `feat/script-checks` in BlueHeron. Every new `.cs` committed with its Unity `.meta`.

## Review Focus

- `end` inside a `gosub` subroutine: the whole story ends there, not just the subroutine (Task 2 test `End_InsideGosub_FinishesStory`).
- A save made after `end`, then loaded: the run is finished and `Ending` is back (Task 2 test `Ending_SurvivesSaveAndLoad`).
- Windows line endings (`\r\n`) in the source: line numbers and line checks are unchanged (Task 1 test `LineOf_CrlfSource`, Task 4 test `CrlfSource_SameIssues`).
- Comments and blank lines between choice options: the choice command maps to the `choice` line (Task 1 test `LineOf_ChoiceCommand`).
- A real-size script: `ScriptChecker.Run` on «Синяя Цапля» finishes well inside a test timeout (Task 8 test runs the full report; note the duration in the ledger).

---

## Part A — NovelForge (`G:\ClaudeProjects\NovelForge`, branch `feat/script-checks`)

### Task 1: Source line numbers

**Files:**
- Modify: `Runtime/Commands/NovelScript.cs` (or wherever `NovelScript` lives), `Runtime/Parsing/ScriptCompiler.cs`
- Test: `Tests/Runtime/ScriptCompilerLineTests.cs`

**Interfaces:**
- Produces: `NovelScript(IReadOnlyList<Command> commands, IReadOnlyDictionary<string, int> labels, IReadOnlyList<int> lines = null)`; `public int LineOf(int commandIndex)` — 1-based line, 0 when out of range or when no lines were given.

- [ ] **Step 1: Write the failing tests** — source `"label start\n> One\n\n// note\nset x = 1\nchoice\n\"A\" -> a\n// c\n\"B\" -> b\nlabel a\n> A\nlabel b\n> B\n"`:
  - `LineOf_FirstMiddleAndLast` — narration "One" → 2, `set` → 5, narration "B" → 13.
  - `LineOf_ChoiceCommand` — the choice command → 6.
  - `LineOf_OutOfRange` — `-1` and `Commands.Count` → 0.
  - `LineOf_CrlfSource` — same source with `\r\n` gives the same numbers.
  - `LineOf_ElseAndEndifJumps` — commands the compiler emits for `else` map to the `else` line.
- [ ] **Step 2: Run, expect compile error on `LineOf`.**
- [ ] **Step 3: Implement.** The compiler keeps a `List<int>` parallel to its command list: whenever commands were appended while handling source line N, their entries are N (record before the choice look-ahead moves the loop index). Pass it to the `NovelScript` constructor.
- [ ] **Step 4: Run all EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: compiled scripts know each command's source line"`

### Task 2: The `end` command

**Files:**
- Create: `Runtime/Commands/Builtin/EndCommand.cs`
- Modify: `Runtime/Parsing/DslGrammar.cs`, `Runtime/Parsing/ScriptCompiler.cs`, `Runtime/Commands/StoryContext.cs`, `UI/NovelRunner.cs`, `Runtime/SaveLoad/SaveData.cs`, `Runtime/SaveLoad/SaveLoadController.cs`, `Editor/GraphDocumentParser.cs`
- Test: `Tests/Runtime/EndCommandTests.cs`, `Tests/Editor/GraphDocumentEndTests.cs`

**Interfaces:**
- Consumes: Task 1 line recording (the new command gets its line like any other).
- Produces: `public class EndCommand : Command { public EndCommand(string endingName); public string EndingName { get; } }`; `StoryContext.Ending : string`; `NovelRunner.Ending => Context?.Ending`; `SaveData.Ending : string`; `DslGrammar.TryParseEnd(string trimmedLine, out string name) : bool` (true for any line whose first word is `end`; `name` null when the rest is not exactly one identifier); `"end"` in `DslGrammar.Keywords`; `GraphNode.EndsInEnd : bool`.

- [ ] **Step 1: Write the failing tests**
  - `End_SetsEndingAndFinishes` — `"label start\n> A\nend good\n> never\n"` run with recording presenters: `context.Ending == "good"`, playback `IsFinished`, the line "never" not shown.
  - `End_WithoutName_IsCompileError` and `End_WithTwoWords_IsCompileError` — `ParseException` whose line is the `end` line.
  - `End_InsideGosub_FinishesStory` — `gosub sub` then `> after`; `label sub` holds `end bad`: finished, "after" not shown, `Ending == "bad"`.
  - `Ending_SurvivesSaveAndLoad` — run to the end, `SaveTo`, fresh context `LoadInto` → `Success`, playback finished, `Ending == "good"`; a save without `Ending` loads with `Ending == null`.
  - `NovelRunner_ExposesEnding` — after a pumped run (`CoroutineTestUtil.RunToCompletion(runner.RunAndNotify())`), `runner.Ending == "good"`.
  - `EndIsAKeyword` — `DslGrammar.Keywords` contains `"end"`; a `[NovelCommand("end")]` test double is rejected by the registry with its existing error.
  - `GraphDocumentEndTests.EndBlockDoesNotFallThrough` — `"label start\n> A\nend good\nlabel next\n> B\n"`: `next` is unreachable; `GetFallThroughTarget` of the first node is null; round trip through `GraphDocumentFormatter` keeps the `end good` line.
- [ ] **Step 2: Run, expect compile errors.**
- [ ] **Step 3: Implement.** Compiler: `TryParseEnd` before the generic command branch; malformed → `ParseException(line, "'end' needs exactly one ending name, like 'end good'.")`. `EndCommand.Execute` sets `context.Ending` and moves the pointer past the end the way `ReturnCommand` does on an empty stack, without logging. `SaveLoadController` writes `Ending` and restores it with the rest on success. Graph: `EndsInEnd` is computed from the node's last content line through `TryParseEnd`; `GetFallThroughTarget` returns null for it.
- [ ] **Step 4: Run all EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: 'end <ending>' ends the story and names the ending"`

### Task 3: Story walker in the package

**Files:**
- Create: `Editor/Checks/ScriptIssue.cs`, `Editor/Checks/StoryWalker.cs`
- Test: `Tests/Editor/Checks/StoryWalkerTests.cs`

**Interfaces:**
- Consumes: Task 1 `LineOf`, Task 2 `StoryContext.Ending`.
- Produces:
  - `public enum ScriptIssueKind { CompileError, BrokenReference, UnreachableLabel, ReadNeverSet, SetNeverRead, LongLine, LongChoice, MissingContent, DeadEnd, Loop }`
  - `public readonly struct ScriptIssue { public ScriptIssue(int line, ScriptIssueKind kind, string message); public int Line { get; } public ScriptIssueKind Kind { get; } public string Message { get; } public override string ToString() => $"line {Line}: {Message}"; }`
  - `public sealed class WalkResult { public IReadOnlyCollection<string> Endings; public IReadOnlyList<ScriptIssue> Issues; public int StatesVisited; }`
  - `public sealed class RunStats { public int CompletedRuns, TimedOutRuns, FailedRuns, MinWords, AverageWords, MaxWords; public IReadOnlyDictionary<string, int> EndingCounts; }`
  - `public static class StoryWalker { public static WalkResult Explore(NovelScript script, int maxStepsPerSegment = 100000, int maxStates = 20000); public static RunStats RandomRuns(NovelScript script, int runs, int seed, int maxSteps = 1000000); }`

- [ ] **Step 1: Port the tests** from `G:\ClaudeProjects\BlueHeron\Assets\BlueHeron\Tests\EditMode\StoryWalkerTests.cs` (all ten), rewriting their scripts from `set ending = "x"` + `jump finish` to `end x`, and asserting issues by `Kind` and `Line` instead of strings. Add:
  - `DeadEnd_HasTheLineWhereTheScriptStopped` — a branch that falls off the end without `end`: one `DeadEnd` issue at the last command's line.
  - `ReturnWithEmptyStack_IsADeadEnd_WithoutConsoleError` — `label start\nreturn\n`: one `DeadEnd`, and `LogAssert.NoUnexpectedReceived()` passes.
  - `LoggingIsRestored` — after `Explore`, `Debug.unityLogger.logEnabled` is true even when a command threw.
- [ ] **Step 2: Run, expect compile errors.**
- [ ] **Step 3: Implement** by moving the game's `StoryWalker` (`G:\ClaudeProjects\BlueHeron\Assets\BlueHeron\Editor\StoryWalker.cs`) into `NovelForge.Editor`: endings from `Context.Ending` instead of the `ending` variable; dead ends and loops become `ScriptIssue`s with `script.LineOf(index)` and the same descriptive text; logging off around each segment and each run in `try/finally`.
- [ ] **Step 4: Run all EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: story walker finds endings, dead ends and loops with their lines"`

### Task 4: Line checks

**Files:**
- Create: `Editor/Checks/ScriptLineChecks.cs`
- Test: `Tests/Editor/Checks/ScriptLineChecksTests.cs`

**Interfaces:**
- Consumes: Task 3 `ScriptIssue`; `DslGrammar` regexes (`SetLine`, `IfLine`, `DialogueLine`, `NarrationLine`, `ChoiceOptionLine`, `EmotionTag`, `IdTag`, `TrailingPosition`); library `TryGet…` methods.
- Produces: `public static IReadOnlyList<ScriptIssue> Find(string source, CharacterLibrary characters, BackgroundLibrary backgrounds, AudioLibrary audio, int maxLineLength = 180, int maxChoiceLength = 60)` — a null library skips its ids; issues ordered by line.

- [ ] **Step 1: Write the failing tests** (port the cases of the game's `StoryLintTests` and `StoryContentCheckTests`, minus `FlagsUnknownVariables`):
  - `ReadNeverSet` / `SetNeverRead` — reported once, at the first use's line.
  - `LongLine` — 181 shown characters flagged with the length in the message; 180 not; `#emotion`, `@id` and `left` do not count; narration `@id` does not count, other narration tails do.
  - `LongChoice` — 61 characters flagged, 60 not.
  - `MissingContent` — unknown character, unknown emotion of a known character, `bg`, `cg`, `music`, `sfx` ids; a multi-word id and an empty `bg` are reported.
  - `NoFalsePositives` — `cg hide`, `music stop`, known ids, comments (`// bg nowhere`), choice lines and `end good` give no issues.
  - `NullLibraries_SkipIdChecks` — all three null: only variable and length issues.
  - `CrlfSource_SameIssues` — `\r\n` source gives identical issues.
- [ ] **Step 2: Run, expect compile error.**
- [ ] **Step 3: Implement** with the `DslGrammar` regexes (shown text = dialogue text without its emotion tag, id tag and trailing position, as the compiler strips them). Content commands are the first word `bg`, `cg`, `music`, `sfx`; the id is the rest of the line, as the compiler passes it.
- [ ] **Step 4: Run all EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: line checks for variables, text length and content ids"`

### Task 5: Profile, checker, report

**Files:**
- Create: `Editor/Checks/ScriptCheckProfile.cs`, `Editor/Checks/ScriptChecker.cs`, `Editor/Checks/ScriptCheckReport.cs`
- Test: `Tests/Editor/Checks/ScriptCheckerTests.cs`

**Interfaces:**
- Consumes: Tasks 3–4; `GraphDocumentParser.Parse`, `GetBrokenReferences`, `GetUnreachableLabels`; `ParseException.Line` (or its existing line property).
- Produces:
  - `[CreateAssetMenu(menuName = "NovelForge/Script Check Profile")] public class ScriptCheckProfile : ScriptableObject` with `[SerializeField] internal` fields `script`, `characters`, `backgrounds`, `audio`, `maxLineLength = 180`, `maxChoiceLength = 60`, `wordsPerMinute = 150`, `randomRuns = 500`, `seed = 1`, and public read-only properties of the same names (PascalCase).
  - `public sealed class ScriptCheckReport { IReadOnlyList<ScriptIssue> Issues; IReadOnlyDictionary<string, int> Endings; int MinWords, AverageWords, MaxWords, ReadingMinutes, CompletedRuns; }`
  - `public static class ScriptChecker { public static ScriptCheckReport Run(ScriptCheckProfile profile); }`

- [ ] **Step 1: Write the failing tests**
  - `NullProfile_OneCompileErrorAtLineZero`; `ProfileWithoutScript_Same`.
  - `CompileError_IsTheOnlyIssue` — a script with `end` without a name: one `CompileError` at that line, empty endings.
  - `BrokenReferenceAndUnreachableLabel_AtTheLabelLine` — `jump nowhere` in `start`, and an unreachable `label orphan` on line 6: issues at `start`'s and `orphan`'s label lines.
  - `CleanScript_EndingsAndWords` — two branches ending `end a` / `end b`, each with known word counts: no issues, `Endings` has both keys, counts sum to `CompletedRuns`, words min/avg/max as expected, `ReadingMinutes == Round(avg / wordsPerMinute)`.
  - `EndingFoundByWalkButNeverByRandomRuns_StillListedWithZero` — `randomRuns = 0`: both endings with 0.
  - `IssuesAreOrderedByLine`.
- [ ] **Step 2: Run, expect compile errors.**
- [ ] **Step 3: Implement** the order from the spec §2; label lines found by scanning the source with `DslGrammar.TryParseLabel`.
- [ ] **Step 4: Run all EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: script check profile and report"`

### Task 6: Check window

**Files:**
- Create: `Editor/Checks/ScriptCheckWindow.cs`
- Test: `Tests/Editor/Checks/ScriptCheckWindowTests.cs`

**Interfaces:**
- Consumes: Task 5.
- Produces: `public class ScriptCheckWindow : EditorWindow` with `[MenuItem("NovelForge/Check Script")] public static void Open()`; `internal static IReadOnlyList<(ScriptIssueKind Kind, IReadOnlyList<ScriptIssue> Issues)> Group(ScriptCheckReport report)` (kinds in enum order, empty kinds omitted); `internal static string Summary(ScriptCheckReport report)` (endings with counts, words min/avg/max, reading minutes); profile remembered by GUID under EditorPrefs key `NovelForge.ScriptCheckWindow.Profile`.

- [ ] **Step 1: Write the failing tests** — `Group_OrdersByKindAndOmitsEmpty`; `Summary_ListsEndingsWordsAndTime` (exact substrings: each ending name with its count, "min", "avg", "max", minutes); `Open_DoesNotThrow` (open and close the window).
- [ ] **Step 2: Run, expect compile error.**
- [ ] **Step 3: Implement** with IMGUI: profile `ObjectField`, «Check» button running `ScriptChecker.Run` inside `EditorUtility.DisplayProgressBar` / `ClearProgressBar` (`finally`), summary label, foldout per kind; a row click calls `AssetDatabase.OpenAsset(profile.Script, issue.Line)`; «No issues» when empty.
- [ ] **Step 4: Run all EditMode tests** — `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "feat: Check Script window"`

### Task 7: Demo, docs, version

**Files:**
- Modify: `Samples~/GettingStarted/Story.nfscript`, `USAGE.md`, `package.json`, `docs/backlog.md`

- [ ] **Step 1:** End every branch of the demo story with `end <name>` (read the story; one ending per branch end). Check by compiling it in an EditMode test that already loads the sample, or a new one-line test `DemoStory_CompilesAndEveryBranchEnds` (Explore → no `DeadEnd`).
- [ ] **Step 2: USAGE** — `end` row in the DSL table; section «Проверка сценария»: making a profile (Create menu), the window, what each issue kind means, using `ScriptChecker.Run` in tests (example asserting `report.Issues` empty), logging off during the walk.
- [ ] **Step 3:** `package.json` → `"version": "0.3.0"`; backlog: tick «Обход всех веток», «Проверки сценария», «Явный конец истории» and the word statistics part (report; graph-window stats stay open).
- [ ] **Step 4: Run EditMode and PlayMode** — both `failed="0"`.
- [ ] **Step 5: Commit** — `git commit -m "docs: end and script checks in USAGE and the demo; version 0.3.0"`

---

## Part B — «Синяя Цапля» (`G:\ClaudeProjects\BlueHeron`, branch `feat/script-checks`)

### Task 8: Move the game onto the package checks

**Files:**
- Modify: `Assets/BlueHeron/Story/BlueHeron.nfscript` (lines ~1483, 1542, 1600, 1697, 1700), `Assets/BlueHeron/Tests/EditMode/StoryValidationTests.cs`, `Assets/BlueHeron/Tests/EditMode/StoryCompletenessTests.cs`, `tools/story/export_draft.py`
- Create: `Assets/BlueHeron/Story/BlueHeron Check Profile.asset` (+ `.meta`) through an editor method run with `unity run . -- -executeMethod …` (temporary script, deleted after)
- Delete: `Assets/BlueHeron/Editor/StoryWalker.cs`, `StoryLint.cs`, `StoryContentCheck.cs`, `StoryReportMenu.cs` and `Assets/BlueHeron/Tests/EditMode/StoryWalkerTests.cs`, `StoryLintTests.cs`, `StoryContentCheckTests.cs` (with `.meta`s)

- [ ] **Step 1: Rewrite the tests first** — `StoryValidationTests`: `StoryCompiles` stays; one `ReportHasNoIssues` asserting `ScriptChecker.Run(profile).Issues` is empty (message = the issues joined by newline); `StoryCompletenessTests`: `AllFourEndingsExist` → report `Endings.Keys` equals `{frontpage, quietwater, steamer, partner}`; `AverageRunIsAtLeast12000Words` → `report.AverageWords >= 12000`. Profile loaded from `Assets/BlueHeron/Story/BlueHeron Check Profile.asset`. Delete the old tool tests.
- [ ] **Step 2: Run, expect failures** (no profile asset; the story has no `end`).
- [ ] **Step 3:** Replace the four `set ending = "…"` + `jump finish` pairs with `end frontpage|quietwater|steamer|partner`; remove the empty `label finish`. Create the profile (story + `Assets/BlueHeron/Content/{Character,Background,Audio}Library.asset`). Delete the game's tool files. In `export_draft.py`, render `end <name>` as `*(финал `<name>`)*`.
- [ ] **Step 4: Run both suites** — `failed="0"`; note `ReportHasNoIssues` duration in the ledger. Re-export one draft (`python -I tools/story/export_draft.py end_ docs/drafts/endings.md`) and check the ending marker appears.
- [ ] **Step 5: Commit** — `git commit -m "refactor: story checks come from NovelForge; endings use 'end'"`

### Task 9: Hand back

- [ ] Report results, rulings and deferred minors; ask the user about merging NovelForge `feat/script-checks` then BlueHeron `feat/script-checks`, and whether to tag (game behaviour is unchanged, so no new game tag is implied).

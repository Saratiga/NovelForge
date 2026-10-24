# Script checks: end, line numbers, report — Design

Source: second of six sub-projects from the backlog sections «Из разработки «Синей Цапли»» and
«Возможности, которых нет в пакете». It moves the story checks «Синяя Цапля» wrote for itself (StoryWalker,
StoryLint, StoryContentCheck, Story Report menu) into the package, adds an explicit `end <ending>` command
and a report window.

## Goal

An author opens «NovelForge → Check Script», picks a check profile and sees: the endings and how often each
is reached, dead ends, loops, every problem with its script line, words per playthrough and reading time.
Game tests check the same report. Done when this works in the package (with tests) and «Синяя Цапля» runs
on it: its story ends through `end`, its own copies of the checks are gone, its tests use the package
report and stay green.

Out of scope: a fixed list of allowed variable names (typos are caught by read-never-set and
set-never-read), inline errors in the script editor (author-tools sub-project), cross-playthrough endings
storage (saves-and-data sub-project).

## Decisions taken in brainstorming

- Results are shown in a report window and returned by an API for tests.
- `end <ending>` ends the story and names the ending; «Синяя Цапля» moves to it.
- Check settings live in a profile asset (ScriptableObject) shared by the window and the tests.
- Approach: the branch walk runs on the compiled script; line checks run on the source through the
  compiler's own `DslGrammar`, so both parse the script the same way.
- Results are structures (line, kind, message), not formatted strings.

## 1. `end` and line numbers (Runtime)

- `end <name>` — new built-in command; `<name>` is an identifier. `end` without a name, or with more than
  one word, is a compile error naming the line.
- Running it sets `StoryContext.Ending = name` and finishes playback (pointer past the last command), like
  the end of the script. `NovelRunner.Ending` exposes it; `RunAndNotify` already stops skip at the end.
- `SaveData.Ending` (optional; schema version stays 2) keeps it for a save made after the end;
  `SaveLoadController` writes and restores it.
- `end` joins `DslGrammar.Keywords`, the syntax highlighter and autocomplete, and the branch graph parser
  (a node that ends in `end` has no outgoing edge). A custom `[NovelCommand("end")]` now collides with a
  keyword, which the registry already reports as an error.
- `NovelScript.LineOf(int commandIndex)` returns the 1-based source line the compiler took the command from
  (0 for an index out of range). The compiler records it for every command it emits.

## 2. Checks and report (Editor, `NovelForge.Editor`)

`ScriptCheckProfile : ScriptableObject` (menu «Create → NovelForge → Script Check Profile»): `script`
(NovelScriptAsset), `characters`, `backgrounds`, `audio` (each optional — a missing library skips its id
check), `maxLineLength = 180`, `maxChoiceLength = 60`, `wordsPerMinute = 150`, `randomRuns = 500`,
`seed = 1`.

`ScriptChecker.Run(ScriptCheckProfile) → ScriptCheckReport`, in order:

1. Compile. A compile error gives a report holding only that issue (line from the `ParseException`).
2. Graph: references to missing labels and unreachable labels (`GraphDocument`), at the label's line.
3. Line checks (`ScriptLineChecks.Find(source, libraries, limits)`), through `DslGrammar`:
   - a variable read in `if` and set nowhere; a variable set and read nowhere (first use's line);
   - shown text of a dialogue or narration line longer than `maxLineLength` (without `#emotion`, `@id`,
     position); choice option text longer than `maxChoiceLength`;
   - character, emotion, background, CG, music or sound id missing from its library; `cg hide` and
     `music stop` are not ids.
4. Branch walk (`StoryWalker.Explore`, moved from the game): endings are the names given to `end`; a dead
   end is the script finishing without `end` or an exception thrown by a command; a loop is no choice and no
   end within the step budget, or more choice states than the state budget. Each with the line of the
   command where it happened (`NovelScript.LineOf`).
5. Random runs (`StoryWalker.RandomRuns`): how often each ending is reached, words per run (min, average,
   max), reading minutes = average words / `wordsPerMinute`, rounded.

`ScriptCheckReport`: `IReadOnlyList<ScriptIssue> Issues` (`ScriptIssue { int Line; ScriptIssueKind Kind;
string Message; }`, kinds `CompileError`, `BrokenReference`, `UnreachableLabel`, `ReadNeverSet`,
`SetNeverRead`, `LongLine`, `LongChoice`, `MissingContent`, `DeadEnd`, `Loop`), `IReadOnlyDictionary<string,
int> Endings` (ending → runs that reached it; every ending the walk found is present, possibly with 0),
`MinWords`, `AverageWords`, `MaxWords`, `ReadingMinutes`, `CompletedRuns`.

Errors: a null profile or a profile without a script gives one `CompileError` issue with line 0, no
exception. An exception inside a game's custom command during the walk becomes a `DeadEnd` with its line
and the exception text. The walk and the random runs turn Unity logging off while they run
(`Debug.unityLogger.logEnabled = false`, restored in `finally`), so commands that log errors on purpose
(`return` with an empty call stack, a missing translation) do not fill the console or fail a caller's test;
what those logs would say is already in the report (that `return` makes the script finish without `end`,
a dead end with its line).

## 3. Window, game migration, tests, docs

`ScriptCheckWindow` (menu «NovelForge/Check Script»): profile field (remembered between sessions by asset
GUID in EditorPrefs), «Check» button, synchronous run under a progress bar. Summary: endings with counts,
words min/avg/max, reading time. Issues grouped by kind; clicking one opens the script at its line
(`AssetDatabase.OpenAsset(script, line)`). «No issues» when the list is empty.

«Синяя Цапля»:

- the four endings' `set ending = "…"` + `jump finish` become `end <ending>`; the empty `label finish` goes;
- a profile `Assets/BlueHeron/Story/BlueHeron Check Profile.asset` with the story and the three libraries;
- `StoryValidationTests` and `StoryCompletenessTests` check the package report: no issues, exactly the four
  endings, average at least 12 000 words;
- the game's `StoryWalker`, `StoryLint`, `StoryContentCheck`, `StoryReportMenu` and their tests are deleted;
  the walker tests move to the package; the fixed variable list check is dropped;
- `tools/story/export_draft.py` skips `end` lines.

Demo: `Samples~/GettingStarted/Story.nfscript` ends through `end`. No profile asset ships in the sample
(creating assets through TestProject~ batch runs breaks scenes); USAGE says how to make one.

Tests (package):

- Runtime: `end` compiles; `end` without a name and with two words fail with the line; running it sets
  `Ending` and finishes; `Ending` survives a save; `NovelScript.LineOf` for the first, a middle and a
  choice command, and out of range.
- Editor: the walker tests ported from the game, rewritten for `end`; one test per line-check kind, plus
  no false positives for `cg hide`, `music stop`, `@id`, `#emotion`, positions and comments; the graph
  treats `end` as terminal; `ScriptChecker` with a profile without libraries, with no script, with a script
  that does not compile; the window builds its lists from a report.

Docs and version: USAGE gets `end` in the DSL table and a section «Проверка сценария»; package version
0.3.0 (`end` takes a name a game's custom command may have used); backlog items ticked.

Order: package on `feat/script-checks` in NovelForge, then the game on its own branch. A fresh reviewer
after every task and a final branch review. Merge and tag only on the user's word.

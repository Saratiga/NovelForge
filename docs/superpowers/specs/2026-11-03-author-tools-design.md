# Author tools: start from a label, live reload, Story Debugger, errors on the line — Design

Source: fourth of six sub-projects from the backlog section «Возможности, которых нет в пакете (2026-10-24)»,
group «Для автора», plus the related item «Статистика в окне графа».

## Goal

An author checks and edits a scene from late in the story without playing through from the start and without
reading the console. They enter Play Mode at a chosen label with the real scene and chosen variables, see an
edit to the script applied at the same line, read and change the running story's state in a window, and see
compile and script-check problems on the line in the script editor. The graph window shows words and reading
time per label and for the whole script.

«Синяя Цапля» has 1694 script lines and 75 labels, only 15 of which set a background right away; it is the
scale these tools must work at.

Done when this works in the package (with tests), the GettingStarted demo and «Синяя Цапля» use or document it,
both test suites are green, and the user has decided on the merge.

Out of scope: new DSL commands, jumping to a label inside a running story, breakpoints and stepping, deleting a
variable, marking the current line in the script editor, a sandbox for saves and progress during author runs,
aligning a reloaded position by line text, rewriting the script editor on UI Toolkit, CI for the checks.

## Decisions taken in brainstorming

1. Approach: two small additions to `NovelRunner` (a start request and `Reload`), everything else in
   `NovelForge.Editor`. No component in the scene. `NovelForge.Editor` gains a reference to `NovelForge.UI`, and
   `UI/AssemblyInfo.cs` gains `InternalsVisibleTo("NovelForge.Editor")`.
2. Passing the title screen: the game adds one line to its `Start`. Without that line the request applies on the
   game's own "New game" button, so an unchanged game still works, one click later.
3. Scene and variables at a start: found by walking the story to the label with `StoryWalker`, then overridable
   by hand. A label the walk cannot reach starts with an empty scene and a warning.
4. Live reload applies by itself after the script is imported; a toggle in the window turns it off. A script that
   does not compile is not applied.
5. Script editor: stays on IMGUI, gains a gutter, a line highlight and a list of all problems.
6. Graph statistics are included, as a small independent task.

## 1. Start from a label

### Runtime (`NovelForge.UI`)

```csharp
public sealed class StoryStartRequest
{
    public NovelScriptAsset Script;
    public ScriptPosition Position;
    public ScriptPosition[] CallStack;
    public Dictionary<string, object> Variables;
    public SceneState Scene;
}

// NovelRunner
internal static StoryStartRequest PendingStart;
public bool HasStartRequest => PendingStart != null;
```

The request is one-shot: the next `Prepare` that compiles its script takes it and clears `PendingStart`. A
`Prepare` that fails to compile leaves it in place.

`Prepare` applies it after building `Playback`: `TryResolve` for the position and the stack, `Variables.Import`,
`Scene.CopyFrom`, `RestoreSnapshot`. `Begin` then replays the scene as a load does. A load after that `Prepare`
overwrites all of it.

Failures log one `NovelForge:` line and start from the beginning, with the request dropped:

- `target != request.Script`
- the position or a stack entry no longer resolves

### Game

`Start` becomes `if (runner.HasStartRequest) NewGame(); else ShowTitle();`. Added to `GameFlow` and `DemoFlow`,
described in `USAGE.md`.

### Path to the label (`StoryWalker`)

```csharp
public sealed class StoryPath
{
    public PlaybackSnapshot Snapshot;
    public IReadOnlyDictionary<string, object> Variables;
    public SceneState Scene;
    public int ChoicesTaken;
}

public static StoryPath FindPath(NovelScript script, string label,
    int maxStepsPerSegment = 100000, int maxStates = 20000);
```

Uses the same exploration as `Explore` and the same order (first option first). It stops the first time the
pointer arrives at the label's first command. Null when the label does not exist, has no commands, or is not
reached within the limits. Logging is off during the walk, as in `Explore`. No player files are written: the walk
has no `Progress` and no `Reading`.

### Editor

Window `NovelForge/Story Debugger`, outside Play Mode:

- Script field, defaulting to the `script` of the first `NovelRunner` in the open scene.
- Label list with a search field. Selecting a label runs `FindPath` once and caches the result by source and label.
- Variable table: values from the path plus every name from `ScriptVariables.Find`. Hand overrides sit on top of
  the path values, are kept in `SessionState` per script, and have a reset button. A variable without a value shows
  as "not set".
- A line with the path: "reached after N choices", or a warning that the label is unreachable and the scene and
  stack will be empty. An unreachable label does not block the start.
- "Play from label" button. Disabled in Play Mode, with the hint to leave Play Mode first.

The script editor toolbar gains "Play from here": it selects the nearest label above the caret and starts as
above, without opening the window. Before the first label it reports that there is no label above; the button
does nothing else.

Passing the request: the button stores the script GUID, position, stack, variables and scene as JSON in `SessionState` and
sets `EditorApplication.isPlaying`. An `[InitializeOnEnterPlayMode]` method reads and erases that entry, then sets
`NovelRunner.PendingStart` before any `Awake`. A plain Play therefore sees no request. Leaving Play Mode clears
`PendingStart`, which survives when domain reload is off.

The scene is rebuilt at the moment of the button press and stored with the request. It uses the JSON settings
`SaveData` already uses, so numbers follow the same rules as a load.

### Known limit

A start from a label writes to the same files as any Play in the editor: autosave, `progress.json`,
`read_lines.json`. An autosave of the author's may be overwritten. `USAGE.md` says so.

## 2. Live reload

### Runtime

```csharp
public enum StoryReloadStatus { Reloaded, NotRunning, CompileError, PositionLost }

public readonly struct StoryReloadResult
{
    public StoryReloadStatus Status { get; }
    public string Message { get; }
    public int Line { get; }   // 1-based; the compile error's line, or the new position's line; 0 for none
}

// NovelRunner
public NovelScriptAsset CurrentScript { get; }   // what the last successful Prepare played
public StoryReloadResult Reload(string source);
```

Steps, in order; each failure leaves the running story untouched and logs one `NovelForge:` line:

1. Not `IsRunning`: return `NotRunning`, log nothing. The next `Prepare` reads the new text from the asset.
2. Compile. `ParseException`: return `CompileError`.
3. Turn the current index and the stack into positions on the old script with `ToPosition`, and `TryResolve` them on
   the new one. A missing label: return `PositionLost`.
4. Only now: `StopAllCoroutines`; reset the choice, dialogue and background views; a new `PlaybackController` over
   the **same** `Context`, restored to the resolved position. Variables, scene, ending, reading history and reading
   mode are kept. Then start `RunAndNotify` as usual.
5. The current command runs again: a line is typed again, a choice is shown again, and `BeforeChoice` fires. A line
   that was interrupted is not doubled in the history, because `SayLineCommand` records it after showing it.

### No flicker, no music restart

- The scene replay after a reload uses instant fades, through a flag on the `ReadingDeltaTimeSource` the runner
  already shares with the presenters.
- `SceneState.Replay` gains a parameter that skips the music.
- `AudioPresenter` gains `internal bool IsSteadyOn(string trackId)`: the active source plays that track and no
  crossfade is running. When true, a reload leaves audio alone and skips the music in the replay. When false (a
  crossfade was cut by `StopAllCoroutines`, or no track is playing), it calls `audio.ResetView()` and replays the
  music as usual.

### Editor

An `AssetPostprocessor`, active only in Play Mode with the toggle on. For each imported `.nfscript` it loads the
asset, finds each `NovelRunner` whose `CurrentScript` is that asset, and on `delayCall` calls `Reload` when the text
differs from what the run compiled. The result shows in the Story Debugger and as one console line:
`NovelForge: script reloaded, continuing at 'label' +3 (line 120).`

The toggle "Live reload" is kept in `EditorPrefs` and is on by default.

### Known limits

- The position is label and offset in commands, as in a load. Editing the current line's text returns to that line.
  A new command above it in the same label moves by one, to the neighbouring line.
- An external editor's change applies when Unity refreshes, on returning to Unity. With Auto Refresh set to "Enabled
  Outside Playmode" it needs Ctrl+R. `USAGE.md` says so.
- A running `sfx` or `wait` runs again.

### To verify first

That a `NovelScriptAsset` reference stays alive and sees the new `Source` after a reimport in Play Mode. The design
assumes it does (the importer keeps the main object's identifier). If not, the postprocessor matches the runner's
script by asset path recorded at `Prepare`, and hands the runner the fresh asset for later `Prepare` calls.

## 3. Story Debugger in Play Mode

The same window as section 1. New runtime API: only `CurrentScript`.

Shown in Play Mode:

- Runner: a dropdown when there are several, a hint when there are none.
- State: running, waiting for `Begin`, or finished; the script; the ending once there is one.
- Position: `label +3, line 120`. A click opens the script at that line.
- `gosub` stack, nearest return first, same format and same click.
- Variable table, shared with section 1: a toggle for `bool`, input fields for `int`, `float` and `string`. Names from
  `ScriptVariables.Find` not yet set in this run show greyed as "not set", and editing one sets it. A row at the end
  adds a variable by name and a value in literal syntax (`true`, `3`, `1.5`, `"text"`).
- The "Live reload" toggle and the last reload result, with a click to the error's line.

Editing:

- A value goes to `Context.Variables` on confirming the field (Enter or losing focus). Fields are `Delayed*`, so the
  window's refresh does not disturb typing.
- It takes effect at the next read of the variable. The current line is not shown again.
- Numbers loaded from JSON as `long` or `double` show as numbers; an edit converts them to `int` or `float`.
- The value goes into the next save, like any other.

Refresh: `OnInspectorUpdate` repaints only in Play Mode. The runner reference is null-checked, since a scene may
change.

Units:

- `StoryDebugState.Capture(NovelRunner)`: a plain snapshot of position, stack and variables. Tested without a window.
- `ScriptVariables.Find(source)`: names and types from `set` and `if` lines, using `DslGrammar` and the compiler's
  literal parsing (`ScriptCompiler.ParseLiteral` becomes `internal`, gains a non-throwing `TryParseLiteral`).
- `VariableTableGUI`: the table used in both modes.

## 4. Errors on the line

### What runs and when

- `ScriptChecker.Quick(string source, ScriptCheckProfile profile)` returns the issues of the compile, the graph and
  `ScriptLineChecks`. `Run` reuses it. When the script does not compile, the compile error is the only issue, since
  the compiler stops at the first one.
- It runs 0.3 s after the last keystroke, replacing today's compile on every changed text.
- The walk (dead ends, loops) runs only on a "Check branches" button, by calling `ScriptChecker.Run`. Its issues stay
  until the next text edit, because the line numbers go stale.
- Profile: the first `ScriptCheckProfile` whose `Script` is this asset, found automatically and searched again on a
  project change. Without one the default limits apply, content ids are not checked, and the panel says so.

### Severity

`ScriptIssue.IsError`:

- Errors: `CompileError`, `BrokenReference`, `MissingContent`, `DeadEnd`, `Loop`.
- Warnings: `UnreachableLabel`, `ReadNeverSet`, `SetNeverRead`, `LongLine`, `LongChoice`.

### Look

- Gutter on the left: line numbers, a red or yellow mark, a tooltip with the messages on hover. A line with both shows
  red.
- Line highlight: a translucent `EditorGUI.DrawRect` over the line, drawn after the `TextArea`.
- Below the text, the single `HelpBox` becomes a list: a header "2 errors, 5 warnings", up to 6 visible rows with
  scrolling, and a click puts the caret on the line. An issue with `Line == 0` has no jump.
- In Preview the gutter is absent and the list stays.

### Wrapped lines

`ScriptLineLayout.Compute(string text, Func<string, float> measure)` is a pure function returning the top and height
of each logical line. `measure` is `style.CalcHeight` at the text width in the window and a stub in tests. The result
is cached by text and width. `JumpToLine` moves to this layout instead of `ScrollYForLine`, which also fixes scrolling
to the wrong place when lines wrap.

### To verify first

Whether `DrawRect` draws over the `TextArea`, whether positions match lines when wrapping, and the cost on 1694 lines.
The comment in `DrawEditableTextArea` records a failure of another scheme (a transparent `TextArea` over a rich-text
label), so this needs a look at the real window.

- If the highlight does not draw, the gutter with marks stays and the highlight is dropped.
- If `CalcHeight` is too costly per keystroke, the layout is computed only after the typing pause.

## 5. Graph statistics

`ScriptStats.Compute(string source, int wordsPerMinute)` is a pure function returning words and minutes for each label,
for the part before the first label, and for the whole script. It counts dialogue and narration text with the
compiler's tail parsing and the same splitting as the walker's `CountingDialogue`, so numbers compare with Check Script.
Choice options are not counted.

The graph window shows `120 words · 1 min` on a node and a total on its panel. Reading speed comes from the profile,
150 words per minute without one. The panel label says this is all text of the script, not one playthrough.

## Error handling

Player paths follow the package style: one `NovelForge:` log line, no exceptions. `Reload` and `Prepare` with a request
never leave a half-applied state. Editor windows show their failures in the window; a `FindPath` that throws is treated
as an unreachable label with the message shown.

## Testing

EditMode:

- `ScriptVariables`: names, types, a name in both `set` and `if`, conflicting literal types.
- `FindPath`: a straight path, through a choice, inside a `gosub` (stack filled), an unreachable label, a missing label.
- Request in `Prepare`: position, stack, variables and scene applied; one-shot; wrong script; a lost label.
- `Reload`: each status; variables and history kept; old script still in place after each failure.
- `IsSteadyOn`, the replay's music parameter.
- `StoryDebugState.Capture`, including a story not begun and a finished one.
- `ScriptChecker.Quick`: a compile error alone; graph and line issues together; `Run` still returns the same report.
- `IsError` for every `ScriptIssueKind`.
- `ScriptLineLayout`: empty text, empty lines, CRLF, wrapped lines through a stub.
- `ScriptStats`: labels, the part before the first label, narration, tags not counted as words.
- Postprocessor's choice of runners, as a separate testable method.
- Serializing a request through `SessionState` and back.

PlayMode:

- `Reload` on live frames: the same line with the new text, variables intact, music not restarted.
- A start request through `Prepare` and `Begin`: the first line shown is the label's, the scene is replayed.

«Синяя Цапля»:

- PlayMode test: a request sends `GameFlow` straight to the story, past the title. Storages swapped to memory.

By hand at the end, in «Синяя Цапля»: a start from a late label, an edit to a line, an edit to a variable, an error in
the script, the look of the gutter and highlight.

## Order of work

1. Verifications: asset reference after a reimport, `DrawRect` over the `TextArea`.
2. `ScriptVariables` and shared literal parsing.
3. `StoryWalker.FindPath`.
4. `StoryStartRequest` in the runner.
5. `Reload`, fades and music.
6. `StoryDebugState` and the window in Play Mode.
7. The window outside Play Mode, passing the request, the button in the script editor.
8. The live reload postprocessor.
9. `ScriptChecker.Quick` and `IsError`.
10. `ScriptLineLayout`, gutter, highlight, list, jump.
11. Graph statistics.
12. Demo, `USAGE.md`, backlog, version 0.5.0.
13. «Синяя Цапля» v1.3 on its own branch; the final whole-branch review.

Branches: `feat/author-tools` in the main folders of both repositories. A worktree does not fit: the game takes the
package from `file:../../NovelForge`.

Backlog additions: the open script editor window does not reread the file after an external edit, which live reload
makes more visible.

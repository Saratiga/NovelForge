# Scene and UI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task by task. Steps use checkbox (`- [ ]`) syntax for tracking. A fresh reviewer subagent checks every task; a final whole-branch review follows the last one.

**Goal:** One command makes a playable novel in an empty project; «Синяя Цапля» and the demo run on the same flow and builder; screen effects and stable line ids join the package.

**Architecture:** Runtime pieces go into `NovelForge.UI` (`NovelFlow` with a stack of `NovelPanel`s, layout components, endings, gallery, effects). Everything that makes assets and scenes stays in `NovelForge.Editor`: `NovelSetup` and `NovelTheme` feed a modular `NovelSceneBuilder`, `NovelContentBuilder` and `NewNovelWizard`. The game moves over last, so it stays green on its own copies until then.

**Tech Stack:** Unity 6000.6, C#, uGUI, TextMeshPro, NUnit via `unity test`.

**Spec:** `docs/superpowers/specs/2026-11-05-scene-and-ui-design.md`. Behaviour and values live there; this plan adds files, names, signatures, tests and order.

## Global Constraints

- Branch `feat/scene-and-ui` in both repositories; `G:\ClaudeProjects\BlueHeron` gets its branch at Task 11. Commit nothing to `master`.
- TDD in every task: failing test, run, implement, run, commit. Commit messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. New `.cs` files are committed with their `.meta`.
- Package tests: `unity test TestProject~ --mode EditMode` and `--mode PlayMode`. `unity test` can exit 0 with failures, so read the totals in the report. Game tests: `CONTENT_COMPLETE=1 bash tools/run-tests.sh EditMode` and `bash tools/run-tests.sh PlayMode`.
- Tasks 1–10 keep «Синяя Цапля» compiling: no public API it uses is removed or renamed before Task 12. Run its EditMode suite after Tasks 4 and 6.
- Never save a scene from a `TestProject~` batch run. Package builder tests stay on unsaved scenes.
- Player-path errors are one `NovelForge:` log line and no exception. Game tests swap `SettingsStorage`, `ProgressStorage`, `ReadLogStorage` to memory.
- In BlueHeron: LF line endings; `git checkout` dirty `Assets/BlueHeron/Fonts/*SDF.asset`, never commit them. The emulator starts only on the user's request and closes right after.
- Decisions and deferred minors go to `.superpowers/sdd/scene-and-ui/progress.md`.
- Do not commit the stray root file `throw` or `.utmp/`.

## Review Focus

Each line's test belongs to the named task.

1. Stamping real text: CRLF, indentation, an `@` inside a word (`bob@example.com`), `#emotion` and a trailing position on one line, comments between choice options. Ids stay identical, and a second run changes nothing (Task 2).
2. The story ends or a load succeeds while panels are open: the stack empties and `Time.timeScale` is 1 afterwards, with no panel left active (Task 4).
3. A demo sample imported under `Assets/Samples/NovelForge/<version>/...`: setup paths are relative to the setup's folder, so rebuilding works from any location (Task 8).
4. A cut-off shake (`Stop`, `Prepare`, `Reload`, a disabled presenter, a window resized mid-shake): the camera returns to the fitted position and size (Task 7).
5. Wizard input: a name with spaces or Cyrillic, an existing folder, no TTF, a project without TMP Essentials. A clear message, nothing half-created (Task 10).

---

### Task 1: Automatic ids skip taken numbers; the hash ignores id tags

**Files:** Modify `Runtime/Parsing/ScriptCompiler.cs`, `Runtime/Commands/NovelScript.cs`. Test `Tests/Runtime/ScriptCompilerLocalizationTests.cs`, `Tests/Runtime/SegmentHashTests.cs`.

**Interfaces:**
- Produces: `internal readonly struct LineIdEntry { int Line; string Id; bool IsExplicit; }` and `internal NovelScript ScriptCompiler.Compile(string source, List<LineIdEntry> ids)`. The public `Compile(string)` calls it with null. `Line` is the 1-based line of the text itself, the option's line for a choice option.

- [ ] Tests in `ScriptCompilerLocalizationTests`:
  - `AutoId_SkipsANumberAnExplicitIdTakes`: `label a` / `> one` / `> two @a_3` / `> three` gives `a_1`, `a_3`, `a_4`.
  - `AutoId_SkipsANumberTakenLaterInTheScript`: `label a` / `> one` / `> two @a_1` gives `a_2`, `a_1`.
  - `AutoId_NewLineAmongStampedLines_Compiles`: `label a` / `> x @a_1` / `> new` / `> y @a_2` compiles; `new` gets `a_3`.
  - `TwoEqualExplicitIds_StillFail` throws `ParseException` with `Duplicate localization id`.
  - `Compile_ReportsEveryLineId` asserts line numbers, ids and `IsExplicit` for dialogue, narration and choice options with a comment between them.
- [ ] Tests in `SegmentHashTests`: `IdTags_DoNotChangeTheHash` for `Alice: Hi #happy @x left` vs `Alice: Hi #happy left` and `> Hi @x` vs `> Hi`; `EmailInLine_StaysInTheHash` (`> bob@example.com` vs `> bob`) differs; a pinned literal hash for an untagged line, taken from the current code before the change, proves old saves still match.
- [ ] Run; expect failures.
- [ ] Implement:
  - A pre-pass collects explicit ids from lines matching `NarrationLine`, `DialogueLine`, `ChoiceOptionLine`.
  - `AllocateId` gains the set and a `List<LineIdEntry>`. An automatic id starts at the line's ordinal and raises the number until it is in neither set. `ordinal` still counts every line.
  - The duplicate-id error keeps reporting the current `lineNumber`.
- [ ] In `SegmentHash`, strip with `\s+@<Identifier>\b` before appending. Do it in `NovelScript`, not in the stored `_texts`.
- [ ] Run EditMode; commit `feat: automatic line ids skip taken numbers; the segment hash ignores id tags`.

### Task 2: `Stamp Line Ids` and `UnstampedLine`

**Files:** Create `Editor/Checks/LineIdStamper.cs`. Modify `Editor/Checks/ScriptIssue.cs`, `Editor/Checks/ScriptChecker.cs`, `Editor/Checks/ScriptCheckProfile.cs`, `Editor/Checks/ScriptCheckWindow.cs`. Test `Tests/Editor/Checks/LineIdStamperTests.cs`, `Tests/Editor/Checks/ScriptCheckerTests.cs` (existing file or the nearest).

**Interfaces:**
- Consumes: `LineIdEntry`, `Compile(string, List<LineIdEntry>)`.
- Produces: `LineIdStamper.Stamp(string source) -> string` (throws `ParseException` on a script that does not compile); `LineIdStamper.Unstamped(string source) -> IReadOnlyList<LineIdEntry>`; `ScriptIssueKind.UnstampedLine` appended last, not an error; `ScriptCheckProfile.RequireLineIds` (default false).

- [ ] Tests:
  - `Stamp_KeepsIdsIdentical`: ids from `Compile` before and after are equal, on a script with labels, narration, dialogue with `#emotion` and position, `if`/`else`, a choice with a comment between options.
  - Placement: `vera: Q. #n left` → `vera: Q. #n @a_1 left`; `> text` → `> text @a_1`; `"Yes" -> b` → `"Yes" @a_2 -> b`.
  - `Stamp_LeavesExistingIdAlone`, `Stamp_IsIdempotent`, `Stamp_KeepsCrLfIndentAndComments`, `Stamp_LeavesAnAtInsideAWordAlone` (`> bob@example.com`), `Stamp_DoesNotChangeSegmentHash`, `Stamp_RefusesAScriptThatDoesNotCompile`.
  - `Check_UnstampedLine_OnlyWhenRequired`: no issue with the flag off; one per line with it on; `IsError` false.
- [ ] Run; expect failures.
- [ ] Implement `Stamp` by line: split on `\n` keeping `\r`, take entries with `IsExplicit == false`, insert ` @id` at the place the tests pin. Use `DslGrammar.TrailingPosition` on the line for dialogue and the last `->` for options.
- [ ] Add `StaticIssues` support for the flag. Add a **Stamp Line Ids** button in `ScriptCheckWindow` (writes the file through the script's asset path, then `AssetDatabase.ImportAsset`) and menu `NovelForge/Stamp Line Ids` for the selected `.nfscript`, validated off for other selections.
- [ ] Add a test that the branch graph round trip (`GraphDocumentParser` → `GraphDocumentFormatter`) keeps stamped tags.
- [ ] Run EditMode; commit `feat: stamp line ids into a script; UnstampedLine check`.

### Task 3: Layout components

**Files:** Create `UI/Layout/SafeAreaFitter.cs`, `UI/Layout/StageLayout.cs`, `UI/Layout/StageFitter.cs`, `UI/Layout/LayoutProfile.cs`, all copied from `BlueHeron/Assets/BlueHeron/Scripts` with namespace `NovelForge.UI`. Test `Tests/UI/LayoutProfileTests.cs`, `Tests/UI/StageLayoutTests.cs`, `Tests/UI/SafeAreaFitterTests.cs`, `Tests/PlayMode/StageFitterTests.cs`, moved from the game's tests and adapted.

**Interfaces:**
- Produces:
  - `StageFitter.Configure(Camera camera, SpriteRenderer[] covers, Transform[] slots, float[] fractions, float referenceHeightUnits = 10.8f, float backgroundWidthUnits = 19.2f)` and a public `Refit()`.
  - `StageLayout.ReferenceHeightUnits` and `BackgroundWidthUnits` constants go away; the fitter holds serialized fields `referenceHeightUnits`, `backgroundWidthUnits`.
  - `StageLayout.ShakeOrthoSize(float orthoSize, float amplitude, float aspect) -> float` returns `orthoSize - amplitude * Max(1, 1 / aspect)`.
  - `[Serializable] struct LayoutProfile.Sizes { float body, name, button; }`; `LayoutProfile.Configure(TMP_Text body, TMP_Text speakerName, LayoutElement[] buttons, TMP_Text[] readingTexts, Sizes normal, Sizes compact)`. `compactDiagonalInches` stays a constant, 7.

- [ ] Port the tests: same assertions, sizes passed in. New test `Fitter_UsesTheBackgroundWidthItIsGiven` checks 25.6 and 19.2 at an aspect wider than either. New test `ShakeOrthoSize_LeavesEdgesOffScreen` for aspects 16:9 and 3:4.
- [ ] Run; expect failures.
- [ ] Copy the components with the changes above. Warnings say `NovelForge:`.
- [ ] Run both modes; commit `feat: layout components move into the package`.

### Task 4: `NovelFlow` and `NovelPanel`

**Files:** Create `UI/Flow/NovelPanel.cs`, `UI/Flow/NovelFlow.cs`. Modify `UI/ChoiceView.cs`, `UI/DesktopKeys.cs`. Test `Tests/PlayMode/NovelFlowPlayModeTests.cs` with fixture `Tests/PlayMode/FlowFixture.cs`, `Tests/UI/ChoiceViewBlockerTests.cs` or the existing choice tests.

**Interfaces:**
- Consumes: `NovelRunner`, `NovelSaves`, `SaveLoadView`, `SettingsView`, `HistoryView`, `AutoSave`, `QuickSaveControls`, `ReadingKeyboardInput`.
- Produces:
  - `NovelPanel : MonoBehaviour`, with `[SerializeField] internal Button closeButton`, `event Action Opened`, `event Action Closed`.
  - `[Serializable] struct NovelFlow.PanelOpener { public Button button; public NovelPanel panel; }`.
  - `NovelFlow : MonoBehaviour`, internal serialized fields: `runner, story, scriptId, slotIds (string[]), titleScreen, gameplayUi, storyLayer, chrome, hideUiButton, revealArea, history, readingKeyboard, autoSave, quickSave, menuPanel, saveLoadPanel, saveLoadView, settingsView, settingsPanel, panels (NovelPanel[]), openers (PanelOpener[]), newGameButton, continueButton, loadGameButton, exitButton, menuButton, menuSaveButton, menuLoadButton, menuTitleButton`.
  - Public: `NewGame()`, `Continue()`, `ReturnToTitle()`, `Open(NovelPanel)`, `Close()`, `Back()`, `ToggleUi()`, `OpenMenu()`, `OpenSave()`, `OpenLoad()`; `IsOnTitle`, `IsPlaying` (story on screen and stack empty), `TopPanel`, `UiHidden`, `Saves`, `Storage`, `AllSlotIds`.
  - `internal Action QuitAction = Application.Quit` for tests.
  - `ChoiceView.blocker` (optional `GameObject`).
  - `DesktopKeys.HDown()` in all three branches.

- [ ] Fixture: code-built title, gameplay, story layer, chrome, three panels (menu, save/load, settings) and a real `NovelRunner` on a short script, with memory storages. Follow `SaveLoadPlayModeTests`.
- [ ] Tests, each on real frames:
  - `Open_OverStory_StopsTimeAndReadingModesAndKeys`; `Close_LastPanel_RunsTimeAgain`; `Open_OverTitle_HidesTheTitle_AndCloseShowsIt`, time stays 1.
  - `Back_GoesHistoryThenHiddenUiThenPanelThenMenu`; `Back_OnTitle_Quits` through `QuitAction`.
  - `LoadPanelOverMenu_ClosesBackToMenu`; `LoadSucceeded_EmptiesTheStack`.
  - `StoryFinished_WithPanelOpen_EmptiesTheStackAndRestoresTime` and `ReturnToTitle_FromMenu_AutosavesFirst`.
  - `ToggleUi_HidesChrome_RevealAreaBringsItBack`; `Toggle_OnTitle_DoesNothing`.
  - `HasStartRequest_SkipsTheTitle`; `PrepareFails_GoesBackToTheTitle` (one error logged); `QuickLoadFailure_OpensMenuAndLoad`; `Continue_WithChangedScript_OpensTheList`.
  - `OnDestroy_RestoresTimeScale`; `Openers_OpenTheirPanel`; `PanelCloseButton_Closes`; `OpenSamePanelTwice_StaysOneEntry`.
- [ ] ChoiceView tests: `Blocker_UpWhileButtonsShow_DownAfterChoice`, `ResetView_LowersBlocker`, `NoBlocker_StillWorks`.
- [ ] Run; expect failures.
- [ ] Implement from `GameFlow.cs`, by the rules in spec section 3. A private `Apply()` recomputes everything from `(onTitle, stack, UiHidden)`: title and gameplay activity, `Time.timeScale`, story layer, reading keys, selection reset. `Open` and `Close` only change the stack and call it. Keys come from `DesktopKeys` in `Update`. The `#if UNITY_ANDROID` block moves as is.
- [ ] Run PlayMode and EditMode; the game's EditMode suite; commit `feat: NovelFlow with a stack of panels; the choice blocker moves into ChoiceView`.

### Task 5: `EndingsView` and `GalleryView`

**Files:** Create `UI/Gallery/EndingsView.cs`, `UI/Gallery/GalleryView.cs`, `UI/Gallery/GalleryCellView.cs`. Modify `Runtime/Content/BackgroundLibrary.cs`, `UI/Flow/NovelFlow.cs`. Test `Tests/UI/EndingsViewTests.cs`, `Tests/PlayMode/GalleryPlayModeTests.cs`, `Tests/Runtime/BackgroundLibraryTests.cs`.

**Interfaces:**
- Consumes: `PlayerProgress.HasEnding`, `HasSeenCg`; `NovelFlow.Open`.
- Produces:
  - `BackgroundLibrary.Cgs -> IReadOnlyList<Entry>`.
  - `EndingsView`: `[Serializable] struct Ending { public string id; public string title; }`, internal fields `endings`, `rowTemplate (TMP_Text)`, `hiddenText`, method `Show(PlayerProgress)`.
  - `GalleryView`: internal fields `library`, `content`, `cellTemplate (GalleryCellView)`, `viewerPanel (NovelPanel)`, `viewerImage (Image)`, property `HasCgs`, method `Show(PlayerProgress)`, event `Action<NovelPanel> ViewRequested`.
  - `GalleryCellView`: internal fields `button`, `image`, `placeholder`.
  - `NovelFlow` fields `endingsPanel`, `endingsView`, `galleryPanel`, `galleryView`, `galleryButton`.

- [ ] Tests: endings rows show a title once reached and `hiddenText` otherwise, empty progress shows every row hidden, `Show` twice keeps the row count. Gallery: a seen cell has the sprite and is interactable; an unseen one has the placeholder and is not; `ViewRequested` carries `viewerPanel` and the image holds the clicked sprite; a library with a CG whose sprite is null skips it without an exception; `HasCgs` false with no library or empty; through `NovelFlow`: `galleryButton` inactive without CGs, Back from the viewer returns to the grid, then to the title; opening refreshes after `MarkCg`.
- [ ] Run; expect failures.
- [ ] Implement. `HistoryView`'s template pattern fits rows and cells: the template stays inactive; instances are reused on the next `Show`. `NovelFlow` subscribes the panels' `Opened` to `Show(runner.Progress)` and `ViewRequested` to `Open`.
- [ ] Run; commit `feat: endings screen and CG gallery`.

### Task 6: Effect commands

**Files:** Create `Runtime/Commands/Presenters/IScreenEffectsPresenter.cs`, `Runtime/Commands/Builtin/FadeCommand.cs`, `FlashCommand.cs`, `ShakeCommand.cs`, `ScreenEffectArgs.cs`. Modify `Runtime/Commands/StoryContext.cs`, `Runtime/Commands/SceneState.cs`, `Runtime/Parsing/CommandRegistry.cs`. Test `Tests/Runtime/ScreenEffectCommandsTests.cs`, `Tests/Runtime/SceneStateTests.cs`, `Tests/Runtime/SaveLoad/` (existing round-trip tests), `Tests/Runtime/Doubles/`.

**Interfaces:**
- Produces:
  - `IScreenEffectsPresenter { IEnumerator FadeOut(Color color, float seconds); IEnumerator FadeIn(float seconds); void SetFade(Color color); IEnumerator Flash(Color color, float seconds); IEnumerator Shake(float strength, float seconds); }`.
  - `StoryContext.Effects`; `SceneState.Fade` (string `#RRGGBB`, null for none).
  - Each command has a public constructor taking `string rawArgs`.

- [ ] Tests:
  - Parsing: `fade out`, `fade out white`, `fade out #102030 1.5`, `fade out 2`, `fade in`, `fade in 1`, `flash`, `flash #FF0000 0.2`, `shake`, `shake 0.05`, `shake 0.05 1`, with defaults black, white, 0.5 s, strength 0.02.
  - Compile errors at a line: `fade`, `fade up`, `fade in white`, `fade out red`, `flash 1 2`, `shake 0`, `shake 0.3` (limit: strength above 0 and at most 0.2), a negative time, `fade out black 1 2`, a comma decimal.
  - State: `fade out` sets `Scene.Fade` before it runs, even with no presenter; `fade in` clears it; `flash` and `shake` leave it. `Replay` calls `SetFade` once with the colour and not for null. `CopyFrom` copies it. A save round trip keeps it; JSON without the field loads as null.
  - No presenter: nothing is logged and the coroutine ends.
  - `CustomCommand_NamedFade_IsRejected` follows the existing test for two commands with one name.
- [ ] Run; expect failures.
- [ ] Implement, with invariant-culture parsing like `wait`. `ColorUtility.ToHtmlStringRGB` normalises the stored colour. Add the names to `BuiltinNames` and `CreateDefault`. Replay `SetFade` comes after background and CG, before actors.
- [ ] Check `DslSyntaxHighlighter`, `DslAutocompleteProvider` and `ScriptLineChecks.CheckContent` treat the new names like other commands, and `StoryWalker` runs them without a presenter: add one assertion each.
- [ ] Run; the game's EditMode suite; commit `feat: fade, flash and shake commands; the fade is saved with the scene`.

### Task 7: `ScreenEffectsPresenter`

**Files:** Create `UI/Effects/ScreenEffectsPresenter.cs`. Modify `UI/NovelRunner.cs`. Test `Tests/PlayMode/ScreenEffectsPlayModeTests.cs`, `Tests/UI/ScreenEffectsPresenterTests.cs`.

**Interfaces:**
- Consumes: `IScreenEffectsPresenter`, `StageFitter.Refit()`, `StageLayout.ShakeOrthoSize`.
- Produces: `ScreenEffectsPresenter` with internal fields `fadeRenderer`, `flashRenderer`, `stageCamera`, `fitter` (optional), `internal IDeltaTimeSource TimeSource`, `public void ResetView()`, `internal void StopTransient()`; `NovelRunner.effects`.

- [ ] Tests:
  - `FadeOut_EndsOpaque_InTheColour`; `FadeIn_EndsClear`; `FadeIn_WithoutFade_EndsAtOnce`.
  - `Flash_LeavesTheFadeAlone` during a fade.
  - `Shake_StaysInsideTheBackground`: every frame, `|offset|` is at most the amplitude and the visible rect at the zoomed size stays inside the rect at the original size.
  - `Shake_RestoresCameraAndCallsRefit`.
  - Cut-off restores position and size for `Stop()`, `Prepare()`, `Reload`, disabling the presenter, and a resize mid-shake.
  - `Save_AfterFadeOut_LoadsBlack` and `Skip_MakesEffectsInstant` through a real runner; `MenuTimeScale_HoldsTheEffect`.
  - `MissingRenderers_LogOneLineAndEnd`.
- [ ] Run; expect failures.
- [ ] Implement. The white sprite is created lazily on first use (`Sprite.Create` over `Texture2D.whiteTexture`) so EditMode tests need no `Awake`. Shake offsets come from a private `System.Random`, decaying linearly. Without a fitter the saved size is restored.
- [ ] In `NovelRunner`: `Context.Effects = effects`; add `effects.TimeSource` to `ShareFadeTime`; `ResetStage` calls `effects.ResetView()`; `Stop()` calls `effects.StopTransient()`. `Reload` replay reapplies the fade through `Scene.Replay`.
- [ ] Run PlayMode; commit `feat: screen effects presenter`.

### Task 8: `NovelSetup`, `NovelTheme`, scene builder

**Files:** Create `Editor/Scene/NovelSetup.cs`, `NovelTheme.cs`, `NovelCaptions.cs`, `NovelUiKit.cs`, `StageBuilder.cs`, `DialogueBuilder.cs`, `PanelBuilders.cs`, `TitleBuilder.cs`, `NovelSceneBuilder.cs`, `BuiltScene.cs`, `INovelSceneExtension.cs`. Modify `Editor/NovelForge.Editor.asmdef`, `Tests/Editor/NovelForge.Editor.Tests.asmdef`. Test `Tests/Editor/Scene/NovelSceneBuilderTests.cs`.

**Interfaces:**
- Consumes: every view above; internal fields are assigned directly (`InternalsVisibleTo` is in place).
- Produces:
  - `NovelSetup` public fields: `title, subtitle, scriptId, story, characters, backgrounds, audio, localization, theme, scenePath = "Scenes/Main.unity" (relative to the setup's folder), manualSlots = 6, stageHeightUnits = 10.8f, backgroundWidthUnits = 19.2f, endings (EndingsView.Ending[])`; `ContentRoot -> string` (the folder of the asset).
  - `NovelTheme` public fields per spec section 1 plus `LayoutProfile.Sizes normal, compact`, `headingSize = 56, titleSize = 132, subtitleSize = 40`, `NovelCaptions captions`.
  - `NovelCaptions` strings for every visible text, and `SaveLoadView.Texts saveLoad`; `static NovelCaptions Russian()`, `English()`. Russian values are the literals in `BlueHeronSceneBuilder`, «Галерея» added.
  - `NovelSceneBuilder.Build(NovelSetup) -> BuiltScene` (saves, adds to Build Settings if absent); `internal BuildUnsaved(NovelSetup) -> BuiltScene`; `Validate(NovelSetup) -> string` (null when valid, otherwise a message naming the field); `internal FindSetup(IReadOnlyList<NovelSetup> all, NovelSetup selected, out string error) -> NovelSetup`, the menu's choice: the selected one, else the only one, else an error asking to select one.
  - `INovelSceneExtension { void Extend(BuiltScene scene); }`.
  - `BuiltScene`: `Setup, Theme, Kit, Scene, Canvas, PanelsRoot, TitleRoot, MenuColumn, Flow, Runner, Game`; `AddPanel(string name, string heading, PanelOpenerPlace place, out RectTransform column) -> NovelPanel`. `enum PanelOpenerPlace { Title, Menu, None }`.
  - Menu `NovelForge/Rebuild Scene`.

- [ ] Edit asmdefs: add `UnityEngine.UI`, `Unity.TextMeshPro`, `Unity.InputSystem` and the `NOVELFORGE_INPUT_SYSTEM` version define.
- [ ] Tests on an unsaved scene with a code-made setup and theme:
  - `Build_WiresEveryFlowField`: reflect over `NovelFlow`'s serialized fields; each is non-null except the optional ones.
  - `Build_WiresRunnerAndPresenters`, including `effects`, `blocker` and `history`.
  - `StageFitter_ListsFadeAndFlashAsCovers`, sorting orders 30 and 31.
  - Names: `AdvanceArea`, `NameText`, `Option0`–`Option3`, `MenuButton`, `HideUiButton`, `Slot0`, `AutoSlot`, `QuickSlot`.
  - `Slots_FollowManualSlots`: 4 gives `slot-0`…`slot-3` plus `auto` and `quick`.
  - `Panels_HaveAFullScreenRootAndASafeAreaContent`; `Captions_ComeFromTheTheme`; `Colours_ComeFromTheTheme`; `OptionalSprites_ApplyWhenSet`.
  - `NoEndings_NoEndingsPanelOrButton`; `EndName_MissingFromList_Warns` with `LogAssert`; `Extension_RunsAndItsPanelOpens` through `AddPanel`.
  - `Validate` messages for no story and no theme; `FindSetup` for none, one, several with and without a selection.
  - `ScenePath_IsRelativeToTheSetup` for a setup at `Assets/Samples/NovelForge/0.6.0/Demo/Setup.asset`.
  - `EventSystem_ModuleMatchesInput`.
- [ ] Run; expect failures.
- [ ] Implement by moving code from `BlueHeronSceneBuilder.Rebuild` into the modules. Layout numbers stay as they are there, so «Цапля» looks the same. `TypeCache.GetTypesDerivedFrom<INovelSceneExtension>()` runs before save. The menu item calls `EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()`; `Build` does not, so batch runs work.
- [ ] Run EditMode; commit `feat: scene builder from a setup and a theme`.

### Task 9: Content build and import rules

**Files:** Create `Editor/Content/NovelContentBuilder.cs`, `Editor/Content/ContentNaming.cs`, `Editor/Content/NovelContentImportRules.cs`. Test `Tests/Editor/Content/NovelContentBuilderTests.cs`, `ContentNamingTests.cs`, `NovelContentImportRulesTests.cs`, ported from the game's `ContentLibraryBuilderTests`, `ContentNamingTests`, `AssetImportTests`.

**Interfaces:**
- Consumes: `NovelSetup.ContentRoot`.
- Produces: `NovelContentBuilder.Rebuild(NovelSetup)`, which fills the setup's libraries, creating missing ones in `<root>/Content/`, and marks the setup dirty; menu `NovelForge/Rebuild Content`; `NovelContentImportRules.MarkerFileName = ".novelforge-content"`; `NovelContentImportRules.TryGetFolder(string assetPath) -> ContentFolder` (pure; `None`, `Characters`, `Backgrounds`, `Cg`, `Music`, `Sfx`).

- [ ] Tests, in a temp folder under `Assets`:
  - Ported tests with `CharacterRoster` removed.
  - `NewCharacterId_CreatesADefinitionAndWarns`; `ExistingDefinition_KeepsNameAndColour`; `DefinitionWithoutSprites_StaysWithNoPoses`.
  - `BadFileName_IsSkippedWithAWarning`; `RemovedFile_LeavesTheList`; `MissingFolder_LeavesTheListAndWarns`; `Rebuild_KeepsGuids`; `Rebuild_IsStableAcrossRuns`.
  - `PngAndJpg_BothRead`; `OggWavMp3_AllRead`.
  - Rules: `TryGetFolder` for paths with and without a marker (marker read through an injected `Func<string, bool>`), under `Packages/` and outside `Assets/`; a real sprite imported under a marked root gets 100 PPU, bottom-centre and no mips; an unmarked root keeps Unity defaults; `Rebuild` creates the marker when missing.
- [ ] Run; expect failures.
- [ ] Implement from `ContentLibraryBuilder`, `ContentNaming`, `BlueHeronAssetPostprocessor` minus the icon rule. `GetVersion()` starts at 1. The marker path is built from `Application.dataPath`'s parent, not the working directory.
- [ ] Run EditMode; commit `feat: content libraries from folders, import rules for marked content roots`.

### Task 10: New novel wizard

**Files:** Create `Editor/Scene/NewNovelWizard.cs`, `Editor/Scene/NewNovelOptions.cs`, `Editor/Scene/NovelFontAssets.cs`. Test `Tests/Editor/Scene/NewNovelWizardTests.cs`.

**Interfaces:**
- Consumes: `NovelSceneBuilder.Build`, `NovelContentBuilder.Rebuild`, `NovelCaptions`.
- Produces:
  - `NewNovelOptions { string name; string title; NovelLanguage language; Font regular; Font bold; }`, `enum NovelLanguage { Russian, English }`.
  - `NewNovelWizard.Validate(NewNovelOptions) -> string` (blocks creation); `NewNovelWizard.Warning(NewNovelOptions) -> string` (shown, does not block); `NewNovelWizard.Create(NewNovelOptions) -> NovelSetup`; menu and window `NovelForge/New Novel`.
  - `NovelFontAssets.GetOrCreate(Font source, string assetPath) -> TMP_FontAsset`, generalised from the game's `FontAssetBuilder.Create`.

- [ ] Tests (`BuildUnsaved` where a saved scene would be needed in `TestProject~`):
  - `Validate`: `My Novel`, `Новелла`, an empty name and an existing folder each get a message and create nothing.
  - `Warning` is set for Russian with no font and null for English with no font.
  - `ScriptId_IsLowerCaseWithHyphens` from `BlueRiver` gives `blue-river`.
  - A starter script in each language compiles and reaches two endings under `StoryWalker.Explore` with no `DeadEnd`.
  - Folders, marker, libraries, theme and setup exist; the setup's endings list both `end` names; `ScriptCheckProfile.Script` is the story; `ScriptChecker.Run` reports no error.
- [ ] Run; expect failures.
- [ ] Implement in the order of spec section 7. TMP Essentials: when `AssetDatabase.FindAssets("t:TMP_Settings")` is empty, `AssetDatabase.ImportPackage("Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage", false)`. Whether that finishes before the next line is unknown: check it in Task 13's fresh project, and if it does not, run the rest of `Create` from `AssetDatabase.importPackageCompleted`.
- [ ] Run EditMode; commit `feat: new novel wizard`.

### Task 11: «Синяя Цапля»: content, ids, effects

**Files (BlueHeron):** Create `Assets/BlueHeron/.novelforge-content`, `Assets/BlueHeron/BlueHeron Setup.asset`, `Assets/BlueHeron/BlueHeron Theme.asset`. Modify `Story/BlueHeron.nfscript`, `Story/BlueHeron Check Profile.asset`, `Editor/BlueHeronAssetPostprocessor.cs`, `Tests/EditMode/AssetImportTests.cs`. Delete `Editor/ContentLibraryBuilder.cs`, `ContentNaming.cs`, `CharacterRoster.cs`, `Tests/EditMode/ContentLibraryBuilderTests.cs`, `ContentNamingTests.cs`.

**Interfaces:** Consumes `NovelContentBuilder.Rebuild`, `LineIdStamper.Stamp`, `RequireLineIds`.

- [ ] Create branch `feat/scene-and-ui` in BlueHeron. Record before anything changes: a dump of every id from `Compile` on the story, the library assets' `git hash-object`, and the green test totals.
- [ ] Set the setup and theme by a one-time editor script, not committed: title «Синяя Цапля», subtitle «нуар-детектив», `scriptId` `blue-heron`, `scenePath` `Scenes/Main.unity`, `backgroundWidthUnits` 25.6, endings in the order of `EndingsView.Endings`. Colours: ink `#0B0B0D`, paper `#E8E2D6`, muted `#8C877E`, accent `#C8312E`, button `#1A1A1E`, panel black at 0.82, dim black at 0.7. Sizes: normal 34/30/84, compact 46/40/128.
- [ ] `Rebuild` through the package. Assert in a game test: every character keeps its display name and colour, and library contents match the recorded lists (order may not matter; say so in the report if it changes).
- [ ] Keep only the icon rule in `BlueHeronAssetPostprocessor`; `AssetImportTests` still passes through the package's rules.
- [ ] Stamp the story; compare ids with the dump: identical. Set `requireLineIds`. `StoryValidationTests`: no `UnstampedLine`.
- [ ] Add 2–3 effects where the story already pauses for a blow or a cut to a new place, chosen by reading the scene (for example a `shake` at a shot, `fade out` and `fade in` around a jump in time). No line of text changes: `git diff` shows only added command lines and `@id`s. A reviewer on sonnet checks the placement.
- [ ] Run game tests with `CONTENT_COMPLETE=1`; commit `feat: content and line ids come from the package; first screen effects`.

### Task 12: «Синяя Цапля»: scene and flow

**Files (BlueHeron):** Delete `Scripts/GameFlow.cs`, `BackNavigation.cs`, `EndingsView.cs`, `SafeAreaFitter.cs`, `StageFitter.cs`, `StageLayout.cs`, `LayoutProfile.cs`; `Tests/EditMode/BackNavigationTests.cs`, `EndingsViewTests.cs`, `LayoutProfileTests.cs`, `StageLayoutTests.cs`; `Tests/PlayMode/StageFitterTests.cs`. Replace `Editor/BlueHeronSceneBuilder.cs` with `Editor/BlueHeronSceneExtension.cs`. Modify `Scripts/ShotTour.cs`, `Editor/BuildScripts.cs`, `Tests/EditMode/SceneWiringTests.cs`, `ShotTourTests.cs`, `Tests/PlayMode/GameFlowPlayModeTests.cs`, `Scenes/Main.unity` (regenerated).

**Interfaces:**
- Consumes: `NovelSceneBuilder.Build`, `INovelSceneExtension`, `NovelFlow`.
- Produces: `BlueHeronSceneExtension : INovelSceneExtension`, which links font fallbacks and adds `ShotTour` to `Game`; menu `BlueHeron/Rebuild Main Scene` builds from `BlueHeron Setup.asset`.

- [ ] Port `GameFlowPlayModeTests` first, one by one: `flow.OpenMenu`, `OpenSave`, `OpenLoad` stay; `CloseMenu`, `CloseSaveLoad`, `CloseSettings` become `Close()`; `OpenSettings` becomes `Open(<panel by name>)`; `Current == GameScreen.X` becomes `IsOnTitle`, `IsPlaying` or `TopPanel == <panel by name>`; `GameFlow.SlotIds` and `ScriptId` become literals. In the task report, list every test whose assertions changed, and why. Add `GalleryButton_ShowsAndOpens` and `Effects_Wired`.
- [ ] Port `SceneWiringTests`: paths gain the panels root; each old assertion has a new one. `ShotTour` reads its flag in its own `Start` and does nothing without it.
- [ ] Run; expect failures.
- [ ] Rebuild `Main.unity`; delete the copies. `ShotTour` uses `NovelFlow`. `BuildScripts` takes the scene path from the setup.
- [ ] Run game tests in both modes with `CONTENT_COMPLETE=1`. A failure means behaviour changed: fix the package, not the assertion, unless the report names the reason.
- [ ] Windows build with `-bh-shots`; compare the title, first scene and history screenshots with the ones from `master`. Add a gallery screenshot to the tour. Look at them: the layout should match apart from the gallery button.
- [ ] Android build. Ask the user whether to run it on the emulator; if yes, check back button, safe area and gallery, then close the emulator.
- [ ] Commit `feat: the game runs on the package's scene builder and flow`. Tag v1.3 only after the merge decision.

### Task 13: Demo, documentation, fresh project, version

**Files:** Modify `Samples~/GettingStarted/` (scene regenerated; add `Setup.asset`, `Theme.asset` with `.meta`; delete `DemoFlow.cs`), `Tests/PlayMode/SaveLoadPlayModeTests.cs` and `Tests/Editor/Checks/DemoStoryTests.cs` (comments and paths), `USAGE.md`, `README.md`, `docs/backlog.md`, `package.json`. Test `Tests/Editor/Scene/DemoSceneTests.cs`.

**Interfaces:** Consumes `NovelSceneBuilder.Build`, `NewNovelWizard.Create`.

- [ ] Demo: copy the sample into `BlueHeron/Assets/DemoTemp`; make the setup and a light theme with `NovelCaptions.English()`, `scenePath` `GettingStarted.unity`, no endings. Build there; assert that the uGUI class resolves. Copy the scene, setup and theme back; delete the copy; `git checkout` the game's `ProjectSettings/EditorBuildSettings.asset`. Check the scene for `--- !u!115` stubs: expect none.
- [ ] `DemoSceneTests`: parses the scene file text; has no `--- !u!115`, no `DemoFlow`, and references `NovelFlow`'s script GUID.
- [ ] Run the demo in the game's project once in PlayMode through a throwaway test from title to end, then remove it.
- [ ] Fresh project: `unity` CLI creates a project in the scratchpad; add the package through `file:`; run `NewNovelWizard.Create` in batch (`--execute-method` through a small test-only entry, or an open Editor if uGUI fails to resolve); confirm TMP Essentials arrive and fix Task 10's order if they do not. Run a throwaway PlayMode test in that project: title, new game, click through, choice, ending, back to title, endings shows it. Repeat once with Input System only. Record both in the ledger; delete the project.
- [ ] Documentation:
  - `USAGE.md`: new section «Новая новелла» (wizard, setup, theme, rebuild, extension); folders and `Rebuild Content`; `fade`, `flash`, `shake` in the DSL table; stable ids with the hash note from spec section 9; `NovelFlow` replaces the `DemoFlow` reference; «Сборка сцены с нуля» shrinks.
  - `README.md`: feature list.
  - `docs/backlog.md`: tick wizard, library build, UI components, effects with what was done; add the CG viewer's paging and portrait as open items.
- [ ] `package.json`: version 0.6.0, description mentions the wizard.
- [ ] Run both package modes and both game modes; commit `feat: demo rebuilt by the builder; documentation; version 0.6.0`.
- [ ] Final whole-branch review over both repositories. Report and wait for the merge decision.

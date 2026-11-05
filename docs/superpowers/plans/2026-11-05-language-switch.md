# Language Switch Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task by task. Steps use checkbox (`- [ ]`) syntax for tracking. A fresh reviewer on sonnet checks every task; a final whole-branch review on opus follows the last one.

**Goal:** A player switches language in the settings panel and everything they read changes at once; an author adds a language with one JSON file and one row in the setup.

**Architecture:** `NovelLanguages` in the runtime assembly owns the tables and the current language. `NovelRunner` builds it, follows `NovelSettings.Language` and repeats the current command on a switch. `LocalizedLabel` covers fixed captions by subscribing while enabled; views that choose text at run time ask `Text(key, source)`. `NovelSceneBuilder` tags captions through a `CaptionText` value, so strings from extensions keep compiling.

**Tech Stack:** Unity 6000.6, C#, uGUI, TextMeshPro, Newtonsoft.Json, NUnit via `unity test`.

**Spec:** `docs/superpowers/specs/2026-11-05-language-switch-design.md`. Behaviour and values live there; this plan adds files, names, signatures, tests and order. The spec's `CaptionKey` is `CaptionText` and `kit.Caption` here.

## Global Constraints

- Branch `feat/language` in both repositories, started from `feat/tools-0.7`. Nothing goes to `master` and nothing is pushed.
- TDD in every task: failing test, run, implement, run, commit. Commit only after reading green totals. Messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. New `.cs` files go with their `.meta`.
- Package tests: `unity test TestProject~ --mode EditMode` and `--mode PlayMode`. Read totals from the report: the exit code alone is not the verdict. Game tests: `CONTENT_COMPLETE=1 bash tools/run-tests.sh EditMode`, `bash tools/run-tests.sh PlayMode`.
- After a package test run, `git checkout -- TestProject~/ProjectSettings`. Tests must not call `TmpEssentials.EnsureImported` in `TestProject~`.
- Never save a scene from a `TestProject~` batch run: rebuild scenes in a copy inside BlueHeron through a temporary editor script that aborts unless the uGUI class resolves, then delete the copy and the script. Check for `--- !u!115`: expect none.
- In BlueHeron: LF line endings; `git checkout` dirty `Assets/BlueHeron/Fonts/*SDF.asset` and `ProjectSettings/EditorBuildSettings.asset`.
- `git add` named paths only: reviewers and hooks leave empty stray files in the root.
- Player-path errors are one `NovelForge:` log line and no exception. Tests use memory storages. No emulator in this plan.
- Deferred minors go to the backlog section of Task 7.

## Review Focus

Each line's test belongs to the named task.

1. Two switches in a row on one open panel, over a running line: one coroutine runs afterwards, one line shows, and one advance moves on by one (Task 2).
2. A save made in another language, then a load: the line and history show the current language, and an entry without `LineId` keeps its text (Task 3).
3. A regional code: entry `pt-BR` with a system's `pt`, entry `pt` with a stored `PT` (Task 1).
4. A language file that is not JSON, or an entry whose language was removed from the setup while `settings.json` still names it: the source shows, one warning, nothing is rewritten (Task 1).
5. A switch while a story has ended, is prepared but not begun, or the title is on screen: no story starts (Task 2).

---

### Task 1: Languages, codes and the stored pick

**Files:** Create `Runtime/Localization/LanguageEntry.cs`, `Runtime/Localization/LanguageCodes.cs`, `Runtime/Localization/NovelLanguages.cs`. Modify `Runtime/Localization/LocalizationTable.cs`, `Runtime/Settings/ISettingsStorage.cs`, `Runtime/Settings/NovelSettings.cs`, `Runtime/Commands/Builtin/SayLineCommand.cs`, `Runtime/Commands/Builtin/ChoiceCommand.cs`. Test `Tests/Runtime/Localization/NovelLanguagesTests.cs`, `Tests/Runtime/Localization/LanguageCodesTests.cs`, `Tests/Runtime/Localization/LocalizationTableTests.cs`, `Tests/Runtime/Settings/` (existing settings file).

**Interfaces:**
- Produces:
  - `[Serializable] public class LanguageEntry { public string code; public string name; public TextAsset file; }`
  - `public readonly struct LanguageOption { public string Code { get; } public string Name { get; } }`
  - `public class NovelLanguages { public NovelLanguages(string sourceCode, string sourceName, IReadOnlyList<LanguageEntry> entries); public IReadOnlyList<LanguageOption> Available; public string CurrentCode; public LocalizationTable CurrentTable; public event Action Changed; public bool Has(string code); public void Select(string code); public string Text(string key, string sourceText); public string Resolve(string stored, string system); }`
  - `public static class LanguageCodes { public static string FromSystem(SystemLanguage language); public static bool Same(string a, string b); }`
  - `LocalizationTable.WarnMissingOnce(string key)`
  - `NovelSettings.Language` (string, null until picked), `SettingsData.Language`

- [ ] Tests, `NovelLanguagesTests`, building `TextAsset`s with `new TextAsset(json)`:
  - `StartsOnTheSource`: `CurrentCode` is the source, `CurrentTable` null, `Text("k", "src")` is `src`.
  - `Available_ListsTheSourceFirst`.
  - `Select_Known_ChangesTextAndRaisesChangedOnce`.
  - `Select_Same_RaisesNothing`; `Select_Unknown_ChangesNothing`.
  - `Text_MissingKey_ShowsSourceAndWarnsOnce`: two calls, one `LogAssert.Expect`, then `LogAssert.NoUnexpectedReceived`.
  - `BrokenJson_WarnsOnceAndShowsSource`: file `"{not json"`, selected twice, `Text` returns the source.
  - `EntryWithNoFile_ShowsSource`.
  - `Resolve_PrefersTheStoredThenTheSystemThenTheSource` with entries `ru`.
  - `Resolve_RemovedStoredLanguage_FallsToTheSystem`.
  - `Resolve_RegionalCodes` (Review Focus 3): entry `pt-BR`, system `pt` gives `pt-BR`; entry `pt`, stored `PT` gives `pt`.
- [ ] Tests, `LanguageCodesTests`: `FromSystem(SystemLanguage.Russian)` is `ru`, `English` is `en`, `Portuguese` is `pt`, `ChineseSimplified` is `zh`, `Unknown` is null; `Same("pt-BR", "PT")` is true, `Same("pt", "es")` false, `Same(null, "en")` false.
- [ ] Tests, settings: `Language_IsNullWithNoStoredValue`, `Language_OldFileWithoutIt_IsNull`, `Language_SavesAndLoads`, `Language_Set_RaisesChanged`, `Language_SameValue_RaisesNothing`.
- [ ] Test in `ReadingCommandsTests` or a new file: a `SayLineCommand` with a table lacking its id warns once over two runs.
- [ ] Run EditMode; expect failures.
- [ ] Implement. `NovelLanguages` loads a table on first selection and keeps it. `LocalizationTable` holds a `HashSet<string>` for warnings. Commands call `context.Localization.WarnMissingOnce(id)` instead of `Debug.LogWarning`, with the existing message text.
- [ ] Run EditMode; expect green. Commit `feat: languages, system codes and the player's stored pick`.

### Task 2: The runner follows the language

**Files:** Modify `UI/NovelRunner.cs`, `UI/DialoguePresenter.cs`. Test `Tests/PlayMode/LanguagePlayModeTests.cs` (new), `Tests/PlayMode/FlowFixture.cs` (a way to add languages in `beforeStart`), `Tests/PlayMode/PlayModeStorages.cs` (a settings storage that remembers).

**Interfaces:**
- Consumes: Task 1.
- Produces:
  - `NovelRunner`: `[SerializeField] internal string sourceLanguageCode, sourceLanguageName; [SerializeField] internal LanguageEntry[] languages = new LanguageEntry[0]; public NovelLanguages Languages { get; } internal Func<string> SystemLanguageCode;`
  - `DialoguePresenter.Languages` (internal, set by the runner in `Prepare` like `Reading`), and the name through `Languages.Text("name." + id, character.DisplayName)`.

- [ ] Tests in `LanguagePlayModeTests`, with a story `label start\nvera: Hello. @hello\n> Two. @two\nchoice\n"Yes" @yes -> a\n"No" @no -> a\nlabel a\nend first\n` and `ru` holding every id and `name.vera`:
  - `SwitchOverALine_ShowsItInTheNewLanguage_WithoutAdvancing`: body and name are Russian, `Playback` position unchanged.
  - `SwitchOverAChoice_ChangesTheOptions_AndPickingStillBranches`.
  - `SwitchBack_ShowsTheSource`.
  - `TwoSwitchesInARow_LeaveOneRun` (Review Focus 1): two `Settings.Language` sets in one frame, then one advance moves exactly one line; `IsRunning` true.
  - `SwitchKeepsMusicPlaying`: the same `AudioSource` clip plays on.
  - `SwitchOnTheTitle_StartsNoStory`, `SwitchAfterTheEnd_StartsNoStory`, `SwitchBeforeBegin_OnlyTakesTheTable` (Review Focus 5).
  - `FirstLaunch_TakesTheSystemLanguage`, through `SystemLanguageCode` set in `beforeStart`.
  - `StoredPick_SurvivesANewRunner`, with the remembering storage.
  - `NoLanguages_FixedTableStillWorks`: `localizationJson` set, `languages` empty, the line is translated.
- [ ] Run PlayMode with the filter; expect failures.
- [ ] Move the second half of `Reload` into `private void RestartAt(NovelScript compiled, int index, int[] stack, bool keepRunState)` without changing its tests. Implement the `Languages` getter so that creation, then `_ = Settings`, then selection cannot recurse: assign the field first. `ApplySettings` calls `Languages.Select(Languages.Resolve(settings.Language, SystemLanguageCode()))`. The `Changed` handler sets `Context.Localization` and, if `IsRunning`, calls `RestartAt` with the current script and snapshot.
- [ ] Run PlayMode and EditMode; expect green, including `ReloadPlayModeTests`. Commit `feat: the runner follows the language and repeats the current command`.

### Task 3: History in the current language

**Files:** Modify `Runtime/Reading/HistoryEntry.cs`, `Runtime/Commands/Builtin/SayLineCommand.cs`, `Runtime/Commands/Builtin/ChoiceCommand.cs`, `Runtime/Commands/NovelScript.cs`, `UI/Reading/HistoryView.cs`, `UI/NovelRunner.cs`. Test `Tests/Runtime/SaveLoad/SaveLoadHistoryTests.cs`, `Tests/Runtime/ScriptCompilerLocalizationTests.cs`, `Tests/PlayMode/LanguagePlayModeTests.cs`.

**Interfaces:**
- Consumes: Task 2.
- Produces: `HistoryEntry.LineId` (string, null in old saves); `public string NovelScript.SourceTextOf(string lineId)` (null when unknown); `SayLineCommand` and `ChoiceCommand` expose their source text by id; `HistoryView.Languages` and `internal Func<HistoryEntry, string> TextOf`.

- [ ] Tests:
  - `SourceTextOf_FindsLinesAndOptions`, `SourceTextOf_Unknown_IsNull`.
  - `History_RoundTrip_KeepsLineId`; `History_OldSaveWithoutLineId_Loads`.
  - PlayMode `History_ShowsTheCurrentLanguage_AndComesBack`: read two lines and a choice, switch, open history, rows are Russian including names and the choice; switch back, rows are source.
  - PlayMode `OldEntryWithoutAnId_KeepsItsText` (Review Focus 2).
  - PlayMode `LoadingASaveFromAnotherLanguage_ShowsTheCurrentOne` (Review Focus 2): save in source, switch, load; the line and history rows are Russian.
- [ ] Run; expect failures.
- [ ] Implement the row order from the spec's History section in the runner's `TextOf` delegate. `NovelScript.SourceTextOf` builds a `Dictionary` on first call.
- [ ] Run both modes; expect green. Commit `feat: history follows the language`.

### Task 4: Labels and the views that choose text

**Files:** Create `UI/Localization/LocalizedLabel.cs`, `UI/Localization/LanguageRoot.cs`. Modify `UI/SaveLoadView.cs`, `UI/Gallery/EndingsView.cs`, `UI/SettingsView.cs`, `UI/Flow/NovelFlow.cs`. Test `Tests/PlayMode/LanguagePlayModeTests.cs`, `Tests/UI/SettingsViewTests.cs`, `Tests/UI/EndingsViewTests.cs`, `Tests/UI/SaveLoadViewTests.cs`.

**Interfaces:**
- Consumes: Tasks 1, 2.
- Produces:
  - `public class LanguageRoot : MonoBehaviour { [SerializeField] internal NovelRunner runner; public NovelLanguages Languages { get; } }`
  - `public class LocalizedLabel : MonoBehaviour { [SerializeField] internal string key; [SerializeField] internal string sourceText; }`
  - `SaveLoadView.Languages`, `EndingsView.Languages` (internal, set by `NovelFlow.Start`).
  - `SettingsView.languageButton` (`Button`), `SettingsView.languageName` (`TMP_Text`), `Bind(NovelSettings settings, NovelLanguages languages = null)`.

- [ ] Tests:
  - PlayMode `Label_ChangesWithTheLanguage`, `Label_InAHiddenPanel_IsRightWhenShown`, `Label_Clone_FollowsTheLanguage`, `Label_WithNoRoot_ShowsItsSource`, `Label_Disabled_DoesNotListen` (destroy it, switch, no exception).
  - `EndingsView_ShowsTheTranslatedTitleAndHiddenText`.
  - `SaveLoadView_ShowsTranslatedSlotTextsAndStatus`, one case each for `empty` and `scriptMismatch`.
  - `SettingsView_LanguageButton_ShowsTheNameAndMovesOn_Wrapping`, `SettingsView_OneLanguage_HidesTheButton`, `SettingsView_NoLanguages_HidesTheButton`.
- [ ] Run; expect failures.
- [ ] Implement. `LocalizedLabel.OnEnable` finds `LanguageRoot` with `GetComponentInParent<LanguageRoot>(true)`, shows the text, subscribes; `OnDisable` unsubscribes. `NovelFlow.Start` sets the views' `Languages` and calls `settingsView.Bind(runner.Settings, runner.Languages)`; the `Storage` setter does too.
- [ ] Run both modes; expect green. Commit `feat: labels and views follow the language`.

### Task 5: The builder

**Files:** Create `Editor/Scene/CaptionText.cs`. Modify `Editor/Scene/NovelSetup.cs`, `Editor/Scene/NovelCaptions.cs`, `Editor/Scene/NovelUiKit.cs`, `Editor/Scene/NovelSceneBuilder.cs`, `Editor/Scene/DialogueBuilder.cs`, `Editor/Scene/TitleBuilder.cs`, `Editor/Scene/PanelBuilders.cs`, `Editor/Scene/BuiltScene.cs`, `UI/Layout/LayoutProfile.cs`. Test `Tests/Editor/Scene/NovelSceneBuilderTests.cs`, `Tests/UI/LayoutProfileTests.cs`.

**Interfaces:**
- Consumes: Tasks 2, 4.
- Produces:
  - `public readonly struct CaptionText { public string Text; public string Key; public static implicit operator CaptionText(string text); }` A plain string has a null key and no label.
  - `public CaptionText NovelUiKit.Caption(string field)`, for a `NovelCaptions` field name. Slot texts stay dynamic and have no labels.
  - `public void NovelUiKit.Localize(TMP_Text text, string key)`.
  - `NovelUiKit.Button`, `RowButton`, `CornerButton`, `Toggle`, `SettingsToggle`, `SettingsSlider`, `Panel`, `CloseButton`, `Text`, `BodyText` take `CaptionText` where they took a string label. Extensions keep compiling through the implicit conversion.
  - `NovelSetup`: `sourceLanguageCode`, `sourceLanguageName`, `languages`; `localization` removed. `NovelCaptions.language`.
  - `LayoutProfile.heights`: `[Serializable] struct AreaHeight { LayoutElement element; float normal; float compact; }`, applied with the buttons.

- [ ] Tests:
  - `EveryCaption_HasALabelWithItsKey`: for each string field of `NovelCaptions` except `option`, `endingHidden` and, with no languages, `language`, some `LocalizedLabel` in the scene has `ui.<field>` and `sourceText` equal to the caption.
  - `Title_AndSubtitle_HaveLabels` with keys `title`, `subtitle`.
  - `OptionButtons_HaveNoLabels`, since `ChoiceView` writes them.
  - `Canvas_HasALanguageRoot_OnTheRunner`.
  - `Runner_GetsTheSetupsLanguages`.
  - `LanguageRow_AbsentWithNoEntries`, `LanguageRow_PresentWithEntries`.
  - `ExtensionText_ThroughLocalize_HasALabel`, `ExtensionText_PlainString_HasNone`.
  - `SettingsRows_AreInAScroll`, and their area listed in `LayoutProfile.heights`.
  - `Validate` cases: repeated code, code equal to the source, empty code, empty name, no file, entries with no source code, no source name; `Validate` passes with no entries and empty source fields.
  - `LayoutProfile_AppliesAreaHeights` in both profiles.
- [ ] Run; expect failures.
- [ ] Implement. Call sites become `kit.Button("MenuButton", chrome, kit.Caption(nameof(NovelCaptions.menu)))`. `SettingsMaxHeight = 720f`: heading, close button and gaps leave that on a 20:9 phone in the compact profile. Area heights are the rows' total in each profile, capped at it. Fill `language` in `NovelCaptions.Russian()` (`Язык`) and `English()` (`Language`). `EmptyFields` leaves out `language` when the setup has no entries.
- [ ] Run EditMode and PlayMode in the package; expect green. Run the game's EditMode: `BlueHeronSceneExtension` still compiles. Commit `feat: the builder tags captions and wires languages`.

### Task 6: Translation template

**Files:** Create `Editor/Localization/TranslationTemplate.cs`. Modify `Runtime/Parsing/LineIdEntry.cs`, `Runtime/Parsing/ScriptCompiler.cs`. Test `Tests/Editor/Localization/TranslationTemplateTests.cs`.

**Interfaces:**
- Consumes: Task 5 (`NovelSetup`, `NovelCaptions`).
- Produces: `LineIdEntry.Text`; `public static string TranslationTemplate.Build(NovelSetup setup, string existingJson)` (null with one error for a script that does not compile); `internal static int TranslationTemplate.StaleKeys`, reported by the menu; menu `NovelForge/Export Translation Template`.

- [ ] Tests:
  - `Order_IsTitleThenUiThenNamesThenEndingsThenLines`: `JObject` property order.
  - `NewKey_TakesTheSourceText`; `ExistingTranslation_Stays`.
  - `StaleKey_StaysAtTheEnd_AndIsCounted`.
  - `Empty_ExistingJson_IsFine`, `BrokenExistingJson_LogsOneErrorAndGivesNull`: the menu then rewrites nothing, so a hand-made file with a typo is not lost.
  - `NoCompile_LogsOneErrorAndGivesNull`.
  - `SaveLoadFields_UseTheirOwnPrefix`: `ui.saveLoad.empty`.
  - `Lines_IncludeChoiceOptionsAndNarration`.
  - `Output_IsLfAndReadableByLocalizationTable`.
- [ ] Run; expect failures.
- [ ] Implement with `JObject` and `Formatting.Indented`, replacing `\r\n` by `\n`. The menu finds the setup with `NovelSceneBuilder.FindSetup`, asks with `EditorUtility.SaveFilePanelInProject`, reads an existing file, writes with `UTF8Encoding(false)`, imports it.
- [ ] Run EditMode; expect green. Commit `feat: export a translation template`.

### Task 7: Demo, game, documentation, version

**Files:** Modify `Samples~/GettingStarted/Demo Setup.asset`, `Samples~/GettingStarted/Demo Theme.asset`, `Samples~/GettingStarted/Localization/ru.json`, `Samples~/GettingStarted/GettingStarted.unity`, `USAGE.md`, `README.md`, `docs/backlog.md`, `package.json`. Create `Samples~/GettingStarted/Fonts/` with PT Serif Regular and Bold, `OFL-PTSerif.txt`, two SDF assets. Test `Tests/Editor/Scene/DemoSceneTests.cs`. In BlueHeron modify `Assets/BlueHeron/BlueHeron Theme.asset`, `Assets/BlueHeron/Scenes/Main.unity`, and add to `Tests/EditMode/SceneWiringTests.cs`.

**Interfaces:**
- Consumes: Tasks 1–6.

- [ ] Tests in `DemoSceneTests`, reading text as the others do: `EveryLineId_IsInRuJson`, by compiling `Story.nfscript` with ids; `RuJson_HasEveryCaptionKey`, `RuJson_HasNamesAndEnding`, `Setup_ListsRussian`, `Theme_HasFonts`, `Scene_RunnerHasTheEntry`, `Scene_HasNoMonoScriptStubs` (existing).
- [ ] In BlueHeron `SceneWiringTests`: `HasNoLanguageRow`: the `LanguageButton` is absent. `Theme_FillsTheLanguageCaption`.
- [ ] Run; expect failures.
- [ ] In a copy at `BlueHeron/Assets/DemoTemp`, through one temporary editor script: make the font assets with `NovelFontAssets.GetOrCreate`; set the demo theme's fonts and `language`; set the setup's source fields and entry; export the template over `ru.json`; rebuild the scene; set `language` in the game's theme and rebuild its scene. Translate the remaining strings in `ru.json` by hand. Copy the scene, setup, theme, fonts and `ru.json` back; delete the copy and the script.
- [ ] Hand check on Windows, recording the outcome in the commit message: in the same copy, a one-scene build of the demo with `Language` `ru` in its `settings.json`, run with `-nf-shots`; look at `title`, `scene`, `history`. Back up and restore `LocalLow` if the build's company and product match the game's.
- [ ] USAGE: replace the single-file text in «Локализация» with languages, keys, the template, first launch, the limits from the spec, and the `NovelSetup.localization` removal. Add the language row to «Экраны в коде». Tick the backlog item, stating what the hand check saw; add a section `Из «Смены языка»` for deferred minors. Set `package.json` to `0.8.0`.
- [ ] Run all four suites; expect green. Commit in each repository: `feat: package 0.8.0: the demo in Russian, documentation` and `chore: the game on package 0.8.0`.
- [ ] Final whole-branch review on opus; fix Critical and Important findings with a red-green test; rerun all four suites.

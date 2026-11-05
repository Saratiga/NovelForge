# Scene and UI: new-novel wizard, screen flow, gallery, screen effects, stable line ids — Design

Source: fifth of six sub-projects from the backlog sections «Из разработки «Синей Цапли»» and «Возможности, которых нет в
пакете (2026-10-24)»: wizard, library build from folders, UI components, screen effects. Stable line ids were added on
review of the toolkit; they are unrelated to the scene and form a separate task.

## Goal

An author opens an empty Unity project, runs one command and presses Play: title, story, pause menu, saves, settings,
history, endings and gallery work. They add art by dropping files into folders and restyle the game through one asset.

«Синяя Цапля» still carries 2029 lines of this infrastructure: `GameFlow` (408), `BlueHeronSceneBuilder` (742),
`ContentLibraryBuilder` (150), the layout components, and more. Every new game would copy them.

Done when:

- a fresh project reaches an ending through the wizard's scene with no manual edit;
- «Синяя Цапля» runs on the package's flow and builder, its copies are deleted, and its test suites are green;
- the GettingStarted demo is rebuilt by the same builder with another theme and English captions;
- the package is 0.6.0, the game is tagged v1.3, and the user has decided on the merge.

Out of scope: paging in the gallery viewer, portrait orientation, switching language in game, a font size setting, draft
export and the screenshot mode (sub-project 6), conditions on choice options and other DSL extensions.

## Decisions taken in brainstorming

1. The scene is generated, never edited by hand. The look lives in a theme asset; rebuilding is always safe, so new
   package panels reach existing games. A hand edit to the scene is lost on the next rebuild.
2. The default game has title, story, pause menu, saves, settings, history, endings and a CG gallery.
3. Approach: a builder split into modules, and a flow with a stack of panels instead of an enum of screens. Endings,
   gallery and a game's own panels all connect the same way.
4. The demo is rebuilt with the builder and `DemoFlow.cs` is deleted, so the builder has two consumers.
5. Landscape only. The stage is laid out for it.

## 1. Assets

Both live in `NovelForge.Editor`. Their values are baked into the scene, so neither reaches a build.

`NovelSetup` (Create → NovelForge → Novel Setup):

- title, subtitle, `scriptId`, script;
- character, background and audio libraries; optional localization JSON;
- theme, scene path;
- manual save slots (default 6);
- stage size: reference height in units (default 10.8) and background width in units (default 19.2, «Цапля» uses 25.6);
- endings: a list of `{ id, title }`, where `id` is a name from `end`.

`NovelTheme` (Create → NovelForge → Novel Theme):

- colours: ink, paper, muted, accent, button, panel, dim;
- fonts: body and bold `TMP_FontAsset`;
- sizes: body, name and button height, each for the normal and compact profile; heading sizes;
- optional sprites: title background, button, panel. Without one, the element is a solid colour;
- captions: every visible string of the screens, including the `SaveLoadView` texts. `NovelCaptions.Russian()` and
  `NovelCaptions.English()` fill them.

## 2. Scene builder (`Editor/Scene/`)

`BlueHeronSceneBuilder` splits by what it builds:

- `NovelUiKit`: themed primitives (button, text, column, panel, toggle, slider, corner button).
- `StageBuilder`: camera, background and CG renderers, actor slots, effect renderers, audio.
- `DialogueBuilder`: dialogue box, choices, reading controls, history.
- `PanelBuilders`: menu, save/load, settings, endings, gallery.
- `TitleBuilder`: title screen.
- `NovelSceneBuilder.Build(NovelSetup)`: composes them, saves the scene and adds it to Build Settings.

Object names stay as they are in «Синяя Цапля»: tests address objects by name.

Menu **NovelForge → Rebuild Scene** builds from the only `NovelSetup` in the project, or from the selected one when
there are several. It asks to save an open modified scene and refuses a setup with no script or theme, naming the field.

A build warns about each `end` name in the script that is missing from the endings list; such an ending would otherwise
never show on the screen.

`EventSystem` gets `StandaloneInputModule` when the Input Manager is on, otherwise `InputSystemUIInputModule`.
`NovelForge.Editor` gains the same `NOVELFORGE_INPUT_SYSTEM` define as `NovelForge.UI`.

Extension: `INovelSceneExtension.Extend(BuiltScene scene)`. The builder finds implementations through `TypeCache`, so
the package's own menu item includes a game's additions. `BuiltScene` exposes the kit, the canvas roots, the flow, and
`AddPanel(name, heading, opener)`, where `opener` places a button on the title or in the pause menu.

## 3. Screen flow (`UI/Flow/`)

`NovelPanel`, a component on each panel root, reports `Opened` and `Closed`. `NovelFlow` holds two base states, title and
story, and a stack of panels over them:

- `NewGame()`, `Continue()`, `ReturnToTitle()`, `Open(NovelPanel)`, `Close()`, `Back()`, `ToggleUi()`;
- `IsPlaying`, `TopPanel`, `UiHidden`, `Saves`, `Storage`.

`GameScreen` and `BackNavigation` disappear. The rules hold for every panel:

- Over the story: `Time.timeScale` is 0, auto and skip stop, the story layer takes no clicks, history closes, the story
  keys are off. Music keeps playing.
- Over the title: the title is hidden. The camera's clear colour shows behind a dimmed panel.
- With an empty stack over the story: time runs, the layer takes clicks, the keys are on.
- `OnDestroy` restores `Time.timeScale`.

`Back()` (Esc and the Android back button) goes in order: history, hidden interface, top panel, pause menu, quit from
the title.

Behaviour carried over from `GameFlow` unchanged:

- Save and load go through one `NovelSaves`; a load checks the slot before touching the running story, so the load panel
  can be cancelled.
- `Continue()` takes the latest of all slots. One that cannot load opens the slot list with its warning.
- Leaving a running story from the menu autosaves first. `runner.OnFinished` returns to the title.
- A failed `Prepare` returns to the title with an error.
- `runner.HasStartRequest` skips the title.
- A failed quick load opens the menu and the load panel.
- On Android the exit button hides and the screen autorotates between the landscape sides only.

Changes:

- Hide-interface (button, `H`, reveal area) moves into `NovelFlow`.
- `H` and Esc read `DesktopKeys`, which gains `HDown()`, so they work on the Input System too. `GameFlow` reads `Input`
  directly.
- The choice blocker moves into `ChoiceView` as an optional field, raised while buttons show and lowered on selection and
  `ResetView`. The per-frame polling in `GameFlow.LateUpdate` goes away.
- All panels sit in one full-screen root with their content inside a safe area. Settings and endings are outside the safe
  area today.

## 4. Layout components (`UI/Layout/`)

- `SafeAreaFitter`: moved as is.
- `StageFitter` and `StageLayout`: stage size becomes serialized fields filled from `NovelSetup`.
- `LayoutProfile`: sizes become serialized fields filled from `NovelTheme`.

Their tests move to the package with them.

## 5. Endings and gallery (`UI/Gallery/`)

`EndingsView` shows one row per configured ending: the title once reached in any playthrough, otherwise the theme's hidden
caption (`???`). Rows are created from a template. An empty list means no panel and no button.

`GalleryView` lists every CG of the `BackgroundLibrary` in library order, in a scrolling grid. `BackgroundLibrary` gains a
public read-only list of its CG entries.

- A CG with `PlayerProgress.HasSeenCg` shows its sprite and opens on click. Any other shows a placeholder and takes no
  clicks.
- The full-screen viewer is itself a `NovelPanel`, so a click or Back returns to the grid.
- `NovelFlow` hides the gallery button when the library has no CG, so adding the first CG needs no rebuild.

In «Синяя Цапля» the button sits beside «Финалы». Progress already written by players applies at once.

## 6. Content build (`Editor/Content/`)

Menu **NovelForge → Rebuild Content** fills the libraries of the `NovelSetup` from folders under its content root, the
folder that holds the setup asset. Libraries and character definitions the setup does not name yet are created in
`Content/` there.

```
Art/Characters/<id>_<emotion>.png   split at the first underscore
Art/Backgrounds/<id>.png|jpg
Art/CG/<id>.png|jpg
Audio/Music/<id>.ogg|wav|mp3
Audio/Sfx/<id>.ogg|wav|mp3
```

- Existing assets update in place and keep their GUIDs.
- A missing folder leaves its list unchanged, with a warning: it is almost always a rename.
- Character ids come from file names; `CharacterRoster` goes away. A new id creates a `CharacterDefinition` with a warning.
  An existing definition keeps its display name and colour. A definition with no sprites stays in the library with no
  poses, because a speaker may have no sprite.

Import rules move from `BlueHeronAssetPostprocessor` to the package, unchanged: characters are bottom-centre sprites with
alpha, backgrounds and CG centred, 100 PPU, no mips, compressed HQ; music streams, effects decompress on load and go mono,
Normalize off. They apply under a content root that holds the marker file `.novelforge-content`. Unity ignores dot files
and the check needs no `AssetDatabase` call, so it is safe in a preprocessor. Assets elsewhere in the project are not
touched. The game keeps its icon rule.

## 7. New novel wizard

Window **NovelForge → New Novel**. Fields: name (folder `Assets/<Name>` and `scriptId`), title, captions language, regular
and bold TTF.

With Russian captions and no font it warns that the default TMP font has no Cyrillic and text will show as squares; the
author can go on. An existing folder is refused and nothing is overwritten.

The wizard:

1. creates the folders and the marker;
2. imports TMP Essential Resources when missing;
3. creates dynamic font assets from the TTFs (generalised from the game's `FontAssetBuilder`);
4. writes a starter script: narration, a line, a choice, two `end`s;
5. creates the libraries, a `ScriptCheckProfile`, the theme and the setup, with both `end` names in the endings list;
6. builds the scene and opens it.

`NewNovelWizard.Create(options)` is public, so tests and batch runs call it without the window.

## 8. Screen effects

```
fade out [colour] [seconds]
fade in [seconds]
flash [colour] [seconds]
shake [strength] [seconds]
```

Colour is `black`, `white` or `#RRGGBB`. Defaults: `fade` black, `flash` white, 0.5 seconds, `shake` strength 0.02 (a
fraction of the visible height). A bad argument is a compile error through the registry's "rejected arguments" message.
`fade` without `in` or `out` is one too. The names join `CommandRegistry.BuiltinNames`, so a custom command with one of
these names is reported the way the other built-ins are.

`IScreenEffectsPresenter` joins the presenter interfaces and `StoryContext`, and `ScreenEffectsPresenter` implements it.
`NovelRunner` gains an optional `effects` field. With no presenter a command does nothing, so `StoryWalker`'s instant stubs
need no change beyond the compile.

- Fade: a full-screen renderer above the CG (order 30), listed in `StageFitter`'s cover renderers. It belongs to the stage
  while the UI is on an overlay canvas, so the dialogue box stays visible and narration on black works. The save thumbnail
  shows it, as it shows the stage.
- Flash: a second renderer (order 31), so a flash during a fade leaves the fade alone.
- Both use a white sprite the presenter creates in `Awake`.
- Shake: moves the stage camera and zooms in for the duration by enough that background edges stay off screen. At the end
  the camera returns and `StageFitter.Refit()` runs, which also covers a window resized mid-shake. A cut-off shake (`Prepare`,
  `OnDisable`) restores the camera the same way.

Saves: `SceneState` gains an optional `Fade` colour, set by the command before it runs, as `ShowCgCommand` does. `Replay`
applies it at once, so a save after `fade out` loads on a black screen. Old saves have none and load as before;
`SchemaVersion` does not change. `flash` and `shake` are not saved. `ResetView` clears the renderers.

Skip and replay use the runner's existing instant fade time. `IDeltaTimeSource` is the time source, as in other presenters,
so a pause menu stops an effect.

«Синяя Цапля» uses the effects in two or three places in the script; no line of text changes.

## 9. Stable line ids

An automatic id is `<label>_<ordinal>`, counted over every line of the label. A new line shifts the ids after it, and
translations and read marks silently move to other lines.

Compiler: a first pass collects every explicit `@id` in the script. An automatic id skips numbers that are taken, by an
explicit id or by an earlier automatic one. Without this, a new line among stamped lines fails with `Duplicate localization
id`. Any script that compiles today has no such collision, so its ids stay the same. Two identical explicit ids remain an
error.

`Stamp Line Ids` (a button in Check Script and **NovelForge → Stamp Line Ids** on the selected script):

- writes each line's current id into the text, leaving lines with an `@id` alone: dialogue before the trailing position
  word, narration at the end, a choice option before `->`;
- refuses a script that does not compile;
- keeps line endings and comments.

Translations and `read_lines.json` stay valid because the ids do not change.

`NovelScript.SegmentHash` ignores `@id` tags. It hashes command source text, so stamping would otherwise make every
existing save report `ScriptChanged`. A save made on a script that already had `@id` tags reports it once; `USAGE.md` says
so.

`ScriptChecker` gains `UnstampedLine`, off by default, on through `requireLineIds` in `ScriptCheckProfile`. «Синяя Цапля»
stamps its script and turns the check on.

## 10. Migration

«Синяя Цапля» deletes `GameFlow`, `BackNavigation`, `EndingsView`, `SafeAreaFitter`, `StageFitter`, `StageLayout`,
`LayoutProfile`, `ContentLibraryBuilder`, `ContentNaming`, `CharacterRoster` and most of `BlueHeronSceneBuilder` and
`BlueHeronAssetPostprocessor`. It keeps its `NovelSetup` and theme assets, its font builder with the PT Mono fallback,
`ShotTour` (now on `NovelFlow`), and its art and audio tools. Its `BlueHeron/*` menus either call the package or go away.

The demo: copied into `BlueHeron/Assets`, rebuilt there, copied back. A batch run in `TestProject~` cannot resolve uGUI
classes and would save broken references, so its scene is never saved from there. The copied-back scene is checked for
`--- !u!115` stubs. `DemoFlow.cs` is deleted, and `Tests/PlayMode/SaveLoadPlayModeTests.cs` and
`Tests/Editor/Checks/DemoStoryTests.cs` are updated. `USAGE.md`'s «Сборка сцены с нуля» shrinks to the wizard plus a short
note on wiring by hand.

## 11. Testing

Package:

- EditMode: builder wiring on an unsaved scene, setup validation, content build on temp folders, wizard refusals, effect
  argument parsing, `SceneState.Fade` round trip, id skipping, stamping (ids identical before and after, `SegmentHash`
  unchanged, idempotent), `UnstampedLine`.
- PlayMode, on a scene assembled in code: panel stack and Back order, time scale, hide-interface, blocker in `ChoiceView`,
  gallery locked and seen states, fade and flash values, shake restoring the camera.

«Синяя Цапля»:

- `GameFlowPlayModeTests` (38 tests) and `SceneWiringTests` (14) move to the new API one by one, with no test weakened or
  dropped unless its subject is gone, and that is listed in the task's report. They are the proof that behaviour survived.
- `CONTENT_COMPLETE=1 bash tools/run-tests.sh EditMode` and `bash tools/run-tests.sh PlayMode`.
- Windows build and `ShotTour` screenshots. The Android build runs too; the emulator starts on the user's request and
  closes right after.

Fresh project: a clean Unity project in a temp folder, the package through `file:`, `NewNovelWizard.Create`, and a run from
title to ending. If batch mode hits the uGUI problem there, this runs in an open Editor through the `unity` CLI.

A reviewer runs after every task, and a final review covers the branch.

## 12. Order

1. Stable line ids: compiler, `SegmentHash`, stamping, check. Independent of the rest.
2. Layout components moved to the package.
3. `NovelFlow`, `NovelPanel`, `ChoiceView` blocker.
4. `EndingsView`, `GalleryView`.
5. Screen effects.
6. `NovelSetup`, `NovelTheme`, builder modules.
7. Content build and import rules.
8. Wizard.
9. «Синяя Цапля» moves over: scene, flow, content, ids, effects.
10. Demo rebuild, documentation, fresh-project check, version 0.6.0.

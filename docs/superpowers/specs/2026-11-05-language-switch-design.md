# Language switch in game — Design

Source: backlog section «Из «Сцены и UI»», item «Смена языка в игре: у раннера один `localizationJson`».

## Goal

A player picks a language in the settings panel and everything they can read changes at once: lines, choice options,
character names, button and panel captions, ending titles, the novel's title, and the lines already in the history. An author
adds a language by adding one JSON file and one row in the setup.

Done when:

- the GettingStarted demo, written in English, plays fully in Russian after a switch on the title, in the pause menu and after
  loading a save, and its `ru.json` holds every key;
- a novel with no extra languages looks and plays as it does now, with no language row in its settings;
- «Синяя Цапля», which has only Russian, is rebuilt on the package and its test suites are green;
- the package is 0.8.0, and the merge is left to the user.

Out of scope: a font per language (fallbacks in the TMP font asset cover it), right-to-left text, plural forms, audio or CG per
language, translating text that custom commands or game code show, translating `set` string variables.

## Decisions taken in brainstorming

1. Everything visible changes, not only the story text.
2. A switch in the middle of the story applies at once: the line and options on screen, and the history.
3. One flat JSON file per language holds everything. Unity's Localization package and a language asset were rejected: the first is
   a new dependency and a new format, the second splits one translation between two places.
4. The first launch takes the system's language when it has a translation, otherwise the script's language. The player's
   choice is stored in `settings.json`.

## Data

`NovelSetup` gets:

```csharp
public string sourceLanguageCode;   // "en": the language of the script, library names, setup and theme captions
public string sourceLanguageName;   // "English": shown in the settings panel
public LanguageEntry[] languages;   // the translations
```

`LanguageEntry` lives in `Runtime/Localization`, serializable: `code` (`"ru"`), `name` (`"Русский"`, written in that language) and
`file` (`TextAsset`). These replace `NovelSetup.localization`, which is removed; nothing but the demo's empty field uses it.
`NovelRunner.localizationJson` stays for scenes made without the builder and means one fixed table, as it does today. When
`languages` holds entries, `localizationJson` is ignored.

`NovelSceneBuilder.Validate` refuses, naming the problem: a repeated code, a code equal to the source code, an empty code or name, an entry
with no file, and entries with no source code or name. With no entries the source fields may stay empty.

The file stays flat. An explicit `@id` holds no dot, and an automatic id holds one only under a label with a dot in its name, so these keys do not meet a line id in practice:

```json
{
  "title": "Демо",
  "subtitle": "",
  "ui.newGame": "Новая игра",
  "ui.saveLoad.empty": "Пусто",
  "name.alice": "Алиса",
  "ending.demo": "Финал",
  "greet1": "Привет! Я Алиса."
}
```

`ui.<field>` is any string field of `NovelCaptions`, and `ui.saveLoad.<field>` any field of `SaveLoadView.Texts`. A missing key shows the
source text and warns once per key per language. A file that is not valid JSON warns once and that language shows the source
text. `NovelCaptions` gets one new field, `language`, the caption of the settings row (`Язык`, `Language`).

### Translation template

**NovelForge → Export Translation Template**, on the selected or only `NovelSetup`, asks for a language file and writes it: `title`,
`subtitle`, `ui.*`, `name.*`, `ending.*`, then the script's lines in script order. A key with a translation in the existing file
keeps it, a new key gets the source text. Keys the script no longer has stay at the end, and the console reports how many. Line text
comes from the compiler: `LineIdEntry` gets a `Text` property. In code: `TranslationTemplate.Build(NovelSetup setup, string existingJson)`
returns the JSON. A script that does not compile logs one error and writes nothing.

## Runtime

### NovelLanguages

`Runtime/Localization/NovelLanguages.cs`, built by the runner from its serialized source code, source name and entries:

```csharp
public IReadOnlyList<LanguageOption> Available  // source first, then the entries; LanguageOption is Code and Name
public string CurrentCode
public LocalizationTable CurrentTable           // null for the source language
public event Action Changed
public void Select(string code)                 // an unknown code is ignored; the same code changes nothing
public string Text(string key, string sourceText)
```

Tables load on first use and stay. `LocalizationTable` gets `WarnMissingOnce(string key)`, used by `Text`, `SayLineCommand` and
`ChoiceCommand`, so one missing key warns once rather than on each showing.

`LanguageCodes.FromSystem(SystemLanguage)` maps Unity's enum to two-letter codes, and `Unknown` to null. Codes compare without regard to
case and on the part before `-`, so `pt-BR` matches a system's `pt`.

### Choosing the language

`SettingsData.Language` and `NovelSettings.Language` hold the player's pick, null until they make one. An old `settings.json` reads as
null. `NovelRunner.Languages` is built on first access and selects: the stored code if available, else the system's code if available,
else the source. A stored code whose language was removed falls through the same way and stays stored, so it applies again if the
language comes back. When `NovelSettings.Language` changes, the runner selects it.

### What follows a switch

The runner subscribes to `Languages.Changed`:

- `Context.Localization` becomes `CurrentTable`, or the fixed `localizationJson` table when there are no entries.
- A running story repeats its current command by the same path `Reload` takes. `Reload`'s second half moves to a private
  `RestartAt(compiled, index, stack)`, and the switch calls it with the same script and position. Music keeps playing, the scene replays
  instantly, the line types again, and options show again.
- A run that is prepared but not begun, or one that has ended, only takes the new table.

### Fixed captions

`UI/Localization/LocalizedLabel.cs`, on a `TMP_Text`, holds `key` and `sourceText`. `UI/Localization/LanguageRoot.cs`, on the canvas, holds
the runner. A label in `OnEnable` finds the root among its parents, shows `Text(key, sourceText)` and subscribes to `Changed`; in `OnDisable` it
unsubscribes. So hidden panels and clones of templates need no list and are right whenever they appear. A label with no root
in its parents shows its source text.

`NovelUiKit` gets `Localize(TMP_Text text, string key)`, public, so an extension's texts can take part, and `CaptionKey`, which the
builder uses to tag each caption it places. Every caption in the generated scene gets a label, plus `title` and `subtitle` on the title screen.

### Text chosen at run time

Each takes its key from the runner's `Languages`, which is passed the way `Reading` is:

| Where | Key |
| --- | --- |
| `DialoguePresenter`, speaker's name | `name.<id>`, source `DisplayName` |
| `HistoryView`, speaker's name | `name.<id>`, source `DisplayName` |
| `HistoryView`, row text | see below |
| `EndingsView` | `ending.<id>` for titles, `ui.endingHidden` for hidden ones |
| `SaveLoadView` | `ui.saveLoad.<field>` |

`DialogueBoxView` needs no change: the presenter hands it the translated name.

### History

`HistoryEntry` gets `LineId`, optional. `SayLineCommand` and `ChoiceCommand` fill it. `Text` stays as what was shown. A row shows:

1. with `LineId` and a table holding it, the translation;
2. with `LineId` and the source language or a missing key, `NovelScript.SourceTextOf(lineId)`;
3. otherwise `Text`: an entry from an old save, or from a line the script no longer has.

`NovelScript.SourceTextOf` builds its map from the commands on first call. Rows are rebuilt on each opening, so a switch needs nothing more. Saves
grow by the ids only, and the schema version stays: a missing field reads as null.

Read marks in `read_lines.json` and segment hashes use ids and source lines, so a switch does not touch them.

### Settings panel

`SettingsView` gets an optional `languageButton` and `languageName`. The button shows the current language's name and moves to the next in
`Available`, wrapping, and sets `NovelSettings.Language`. It hides with fewer than two languages. The panel's rows move into
`NovelUiKit.Scroll`: seven rows in the compact profile do not fit a phone.

## Limits, written into USAGE

- The line on screen types again after a switch, once the panels close. Time is stopped under them. A `sfx` or `wait` that was the current
  command runs again, as with live reload.
- Fonts: the theme's font must hold every language's letters, or list a fallback in its TMP font asset.
- Only generated scenes translate captions. In a scene made by hand, a game adds `LanguageRoot` and `LocalizedLabel` itself.

## Demo

`Samples~/GettingStarted` gets PT Serif Regular and Bold with their OFL licence and dynamic TMP font assets from `NovelFontAssets`, since the default TMP
font has no Cyrillic. `Demo Setup` gets `en`, `English` and one entry for `Localization/ru.json`, and that file gets every key from the template. The scene is
rebuilt in a copy inside BlueHeron, as before.

## Testing

- Unit: `NovelLanguages` (selection, fallbacks, broken JSON, one warning per key), `LanguageCodes`, `NovelSettings.Language` with an old file, `TranslationTemplate`
  (order, kept translations, stale keys, no compile), `NovelScript.SourceTextOf`, `Validate`.
- PlayMode, through `FlowFixture`: a switch on the title changes a label; a switch over a line shows the line in the new language and does not advance; over a choice
  the options change and picking still goes to the right label; history shows new-language rows, and back; an old-save entry with no id keeps its text; a hidden panel
  shows the new language when opened; a loaded save shows the current language; the stored pick survives a new runner; the first launch takes the system's code through a seam.
- Builder: every caption has a label with its key; the language row is absent with no entries; `Validate` cases.
- Demo: every template key is in `ru.json`; the scene has the runner's entry.
- Game: the existing suites; no language row in its scene.
- By hand: a build cannot run from `Samples~`, so the Russian demo is seen once in a copy inside BlueHeron, through `NovelShotTour` in a Windows build, with the language stored in
  its `settings.json`.

## Compatibility

`NovelSetup.localization` goes away. `NovelCaptions.language` is empty in existing themes: the builder's warning about empty captions names it, and it matters only with two
languages or more. «Синяя Цапля» fills it in its theme.

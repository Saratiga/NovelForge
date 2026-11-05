# Portrait orientation — Design

Source: backlog section «Из «Сцены и UI»», item «Портретная ориентация: сцена рассчитана на альбомную».

## Goal

An author sets one field and rebuilds: the novel is a portrait game for phones. Every screen fits and every button is a comfortable tap on the phones people
actually hold, and an existing landscape novel does not move by one unit.

Target phones, from [StatCounter's mobile table for August 2026](https://gs.statcounter.com/screen-resolution-stats/mobile/worldwide), in logical pixels:

| Resolution | Share | Ratio |
| --- | --- | --- |
| 414×896 | 13.63% | 19.5:9 |
| 360×800 | 9.25% | 20:9 |
| 390×844 | 6.81% | 19.5:9 |
| 393×873 | 5.27% | 20:9 |
| 384×832 | 4.35% | 19.5:9 |
| 360×780 | 3.17% | 19.5:9 |

Fallbacks that must still work: 360×640 (16:9) and 360×840 (21:9).

Done when:

- the layout test passes on all eight sizes, with and without a safe area of 6% at the top and 3% at the bottom;
- a portrait copy of the demo is seen through `NovelShotTour` on Windows at 360×800, 414×896 and 360×640, and once on the emulator `bh_phone` at 1080×2400: notch, taps and the Back button;
- every rectangle of a landscape scene is unchanged, by test;
- «Синяя Цапля» stays landscape, is rebuilt and its suites are green;
- the package is 0.9.0, and the merge is left to the user.

Out of scope: rotating at run time, a different layout of actors for portrait, two sets of art in one novel, tablets as a target (they get the same layout scaled).

## Decisions taken in brainstorming

1. Orientation is chosen per novel, in the setup. The scene is built for it and the game holds it.
2. One table of numbers per orientation. Duplicate builders and responsive layouts were rejected: the scene is generated for one orientation, so nothing needs to adapt at run time.
3. The target is the tall phones above, not 1080×1920.

## Data

`NovelSetup.orientation`: `NovelOrientation.Landscape`, the default, or `Portrait`. `NewNovelOptions.orientation` and a popup in the wizard feed it. For a portrait novel the wizard also sets the
stage to `stageHeightUnits = 19.2`, `backgroundWidthUnits = 10.8`, for portrait art.

`NovelTheme.portrait`: a `LayoutProfile.Sizes` of `body = 48`, `name = 42`, `button = 144`. In a portrait scene both the normal and the compact profile use it: a physical size check adds nothing when
the width is always 1080 units.

Why those numbers: on a phone 360 logical pixels wide, 1080 units are 3 units per dp. So 144 units are the 48 dp a finger needs and 48 units are 16 dp of body text. On 414 they are larger still.

## Canvas

`CanvasScaler` in portrait: `ScaleWithScreenSize`, reference 1080×2400, `matchWidthOrHeight = 0`. Width is always 1080 units; height is 2340 on 19.5:9, 2400 on 20:9, 1920 on 16:9 and 2520 on 21:9. Spare height
goes to the stage above the dialogue box. A landscape scene keeps 1920×1080 and 0.5.

## Layout

`Editor/Scene/NovelLayoutMetrics.cs` holds what are now constants scattered through the builders, one instance per orientation, reached as `kit.Metrics`. `NovelUiKit` takes the orientation when it is made.

| Where | Landscape, as now | Portrait |
| --- | --- | --- |
| Dialogue box height, bottom | 300, 24 | 560, 24 |
| Dialogue box side margin | 40 | 24 |
| Dialogue text inset | 60 sides, 64 top | 48 sides, 64 top |
| Name plate | 360×60 | 480×84 |
| Reading row | right-aligned, 5×200, gap 12, on the box's top edge | 1032 wide, gap 8, centred, above the box |
| Reading row caption | 26 | 36, on up to two lines |
| Menu and hide buttons | 180 and 120 wide, height 72 | 216 and 144 wide, height 144 |
| Options | anchor y 0.55, width 1100 | anchor y 0.62, width 984 |
| Title | width 1400, y 0.72 | width 984, y 0.78, size capped by autosize |
| Title column | y 0.32, width 560 | y 0.42, width 760 |
| Title corner buttons | bottom corners, 280 wide | bottom row, three evenly across 1032 |
| Panel column | width 1400 | width 1032 |
| Slot grid | 3 columns of 440×140 | 1 column of 984×176 |
| Slot picture | 208×117 | 250×141 |
| Gallery grid | 4 of 320×180, gap 24 | 2 of 480×270, gap 24 |
| Settings rows, ending rows | width 1000 | width 984 |
| Settings slider, its caption | beside each other | caption above, slider below, row 216 tall |
| History margins | 160 sides, 140 top and bottom | 48 sides, 200 top, 48 bottom |
| Viewer arrows | 120 wide | 144 wide, height 240, at the sides |

Scroll areas hold what does not fit: `ListMaxHeight` and `SettingsMaxHeight` come from the metrics, computed for the shortest fallback, 1920 units less heading, back button and gaps: 1400 units.

A portrait scene keeps `LayoutProfile`, with both profiles from `theme.portrait`. A title longer than its box shrinks through TMP autosize, floor 72.

## Stage

`StageFitter` already covers any ratio and is unchanged. Landscape art in a portrait novel is cropped around its centre. Actor slots stay at their fractions of the visible width: on a narrow screen two actors overlap, and USAGE says so.

## Device

`NovelFlow.orientation` is set by the builder. On Android the flow allows rotation only within that orientation: both portrait directions, or both landscape ones, replacing today's fixed landscape. The builder does not touch `PlayerSettings`; USAGE lists what to set for a portrait game: default orientation, and on desktop a window size.

## Testing

- `NovelLayoutMetrics` tests: landscape holds today's numbers, by value.
- Landscape guard: a builder test records the anchored rectangles of a landscape scene's named objects against a checked-in table, so the refactor moves nothing. It is written first, against the code as it is.
- Portrait fit test, on all eight sizes, with and without the safe area: the scene's canvas is switched to world space at that size so layout can run in edit mode, safe area anchors are applied by `SafeAreaFitter.ToAnchors`, and every screen is shown in turn. Each active button and text must lie inside the safe area, each scroll area must stay inside its panel, each button's shorter side must be at least 48 dp at that size, and no two sibling buttons may overlap.
- Text fit: with `theme.portrait` and the Russian captions, the longest captions (`Пропускать непрочитанное`, `Скорость авточтения`, `Быстр. сохр.`, `В главное меню`) fit their rows at their size, through TMP's preferred size in a test that has a font with Cyrillic. Without one in `TestProject~`, this check moves to the hand check.
- Flow: on an Android build the flag is compile-time, so the choice of allowed directions is a pure function tested on both orientations.
- By hand: `NovelShotTour` screenshots and one emulator run, as above; the emulator closes right after.

## Compatibility

A new field with a default: existing setups are landscape. `NovelTheme.portrait` has its default in existing themes.

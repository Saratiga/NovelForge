# Text Effects Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Inline text effects in dialogue and narration: `[wave]…[/wave]` and `[shake]…[/shake]` animate the wrapped characters with a vertex wave / deterministic jitter while the line is on screen. Markers are zero-width, never reach the text mesh as raw markup, and are validated by the script checks.

**Architecture:** The lexer recognizes `[name]`/`[/name]` in prose as new `EffectStart`/`EffectEnd` tokens; the parser turns them into a third `TextTemplate.Parts` element (`TextEffectMarker`), and `TextTemplate.Parse` (translations) recognizes the same markers over a raw string via one shared helper (`TextEffectSyntax`). `TextTemplate.ResolveText` resolves a template into a `ResolvedText` (visible text + `TextEffectSpan` ranges) that flows through `IDialoguePresenter.ShowLine` into `DialogueBoxView`, which types the visible text and animates the active spans' vertices each frame (`TextEffectAnimation` — pure math).

**Tech Stack:** Unity 6000.6, C#, NUnit EditMode/PlayMode tests. No new packages, no new DSL commands, no save schema change (effects are screen-only).

**Spec:** `docs/superpowers/specs/2026-11-30-text-effects-design.md` — the plan argues from the spec; the implementer reads both.

## Global Constraints

- Tests run with `unity test --mode EditMode` (PlayMode only where a task says so); all must pass before a commit.
- New `.cs` files come with the `.meta` Unity generates on first import; commit both. Never write `.meta` by hand.
- Public API additions are exactly: `TextEffectSyntax` (static), `TextEffectMarker`, `TextEffectSpan`, `ResolvedText`, `TextTemplate.ResolveText(EvalContext)`, three `ScriptIssueKind` values (`UnbalancedTextEffect`, `NestedTextEffect`, `UnknownTextEffect`), `TextEffectAnimation.Sample`. One signature change: `IDialoguePresenter.ShowLine` takes `ResolvedText` instead of `string`. No other new public members.
- Markers never throw at parse or resolve time: an unclosed open runs to end of line, a stray close is ignored, an unknown name is re-emitted as literal text. Only the script checks warn.
- `ResolvedText.Text` contains **no** markers — history, saves, rollback and auto/skip timing see the visible text only.
- Log prefixes stay `NovelForge: `.

Order: **1 → 2 → 3 → 4 → 5**, then **6 ∥ 7** (both need Task 4's live rendering), **8** last.

---

### Task 1: Effect model and ResolvedText (Runtime)

**Files:**
- Create: `Runtime/Parsing/TextEffectSyntax.cs` (holds `TextEffectSyntax`, `TextEffectMarker`, `TextEffectSpan`, `ResolvedText`)
- Modify: `Runtime/Parsing/TextTemplate.cs`
- Test: `Tests/Runtime/TextEffectSyntaxTests.cs` (new), `Tests/Runtime/TextTemplateResolveTextTests.cs` (new)

**Interfaces:**
- Produces (used by Tasks 2–4):

```csharp
// Recognizes "[name]" / "[/name]": '[' , optional '/', a name [a-zA-Z_][a-zA-Z0-9_]*, ']'.
// 'length' spans the whole marker; 'isOpen' is false for "[/name]".
public static class TextEffectSyntax
{
    public static bool TryParseMarker(string s, int index, out int length, out string name, out bool isOpen);
    public static bool IsKnownEffect(string name);   // "wave", "shake" (Ordinal)
    public static string MarkerName(string markerText); // "[wave]" -> "wave", "[/shake]" -> "shake"
}

// One marker between literal and interpolation parts of a template.
public readonly struct TextEffectMarker
{
    public string Name { get; }
    public bool IsOpen { get; }
    public string Text => IsOpen ? "[" + Name + "]" : "[/" + Name + "]";
}

// A run of visible characters wrapped by one effect. Start/Length are indices into
// ResolvedText.Text (visible characters only).
public readonly struct TextEffectSpan
{
    public string Name { get; }
    public int Start { get; }
    public int Length { get; }
}

// A resolved display text: the visible characters and the effect ranges over them.
public sealed class ResolvedText
{
    public string Text { get; }
    public IReadOnlyList<TextEffectSpan> Effects { get; }
    public ResolvedText(string text, IReadOnlyList<TextEffectSpan> effects);
}
```

`TextTemplate` gains `ResolveText`; `Resolve` (string) stays and re-emits markers literally, so `Resolve` output is "plain text with the marker brackets" (choice options use it and never carry effects).

```csharp
public ResolvedText ResolveText(EvalContext ctx)
{
    var text = new StringBuilder();
    var spans = new List<TextEffectSpan>();
    var open = new List<(string Name, int Start)>();
    foreach (object part in Parts)
    {
        switch (part)
        {
            case string literal:
                text.Append(literal);
                break;
            case IExpression expression:
                text.Append(ValueOps.ValueToString(expression.Evaluate(ctx)));
                break;
            case TextEffectMarker marker:
                if (!TextEffectSyntax.IsKnownEffect(marker.Name))
                {
                    text.Append(marker.Text);          // an unknown effect stays visible text
                }
                else if (marker.IsOpen)
                {
                    open.Add((marker.Name, text.Length));
                }
                else
                {
                    for (int i = open.Count - 1; i >= 0; i--)
                    {
                        if (open[i].Name == marker.Name)
                        {
                            spans.Add(new TextEffectSpan(marker.Name, open[i].Start, text.Length - open[i].Start));
                            open.RemoveAt(i);
                            break;
                        }
                    }
                }
                break;
        }
    }
    foreach (var (name, start) in open)
        spans.Add(new TextEffectSpan(name, start, text.Length - start));   // unclosed runs to the end
    return new ResolvedText(text.ToString(), spans);
}
```

`TextTemplate.Parse` recognizes markers: in its literal loop, before the `{` branch, add

```csharp
if (c == '[' && TextEffectSyntax.TryParseMarker(text, i, out int len, out string name, out bool isOpen))
{
    FlushLiteral(parts, literal);
    parts.Add(new TextEffectMarker(name, isOpen));
    i += len;
    continue;
}
```

`Resolve` handles the new part:

```csharp
else if (part is TextEffectMarker marker)
    text.Append(marker.Text);
```

- [ ] **Step 1: Write the failing tests**

`Tests/Runtime/TextEffectSyntaxTests.cs`:

```csharp
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class TextEffectSyntaxTests
    {
        [TestCase("[wave]", "wave", true)]
        [TestCase("[/wave]", "wave", false)]
        [TestCase("[shake]", "shake", true)]
        [TestCase("[x2]", "x2", true)]
        public void TryParseMarker_Recognizes(string s, string name, bool isOpen)
        {
            Assert.That(TextEffectSyntax.TryParseMarker(s, 0, out int len, out string n, out bool o), Is.True);
            Assert.That(len, Is.EqualTo(s.Length));
            Assert.That(n, Is.EqualTo(name));
            Assert.That(o, Is.EqualTo(isOpen));
        }

        [TestCase("[ wave ]")]
        [TestCase("[1,2]")]
        [TestCase("[wave")]
        [TestCase("wave]")]
        [TestCase("[]")]
        [TestCase("[/]")]
        [TestCase("[wa ve]")]
        public void TryParseMarker_Rejects(string s) =>
            Assert.That(TextEffectSyntax.TryParseMarker(s, 0, out _, out _, out _), Is.False);

        [Test]
        public void TryParseMarker_MidString_FindsOnlyTheMarker()
        {
            Assert.That(TextEffectSyntax.TryParseMarker("say [wave] hi", 4, out int len, out string n, out _), Is.True);
            Assert.That(len, Is.EqualTo(6));
            Assert.That(n, Is.EqualTo("wave"));
        }

        [TestCase("wave", true)]
        [TestCase("shake", true)]
        [TestCase("foo", false)]
        public void IsKnownEffect(string name, bool known) =>
            Assert.That(TextEffectSyntax.IsKnownEffect(name), Is.EqualTo(known));

        [TestCase("[wave]", "wave")]
        [TestCase("[/shake]", "shake")]
        public void MarkerName(string text, string name) =>
            Assert.That(TextEffectSyntax.MarkerName(text), Is.EqualTo(name));
    }
}
```

`Tests/Runtime/TextTemplateResolveTextTests.cs`:

```csharp
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class TextTemplateResolveTextTests
    {
        private static EvalContext Ctx => new();

        [Test]
        public void Parse_RecognizesMarkersAroundText()
        {
            var t = TextTemplate.Parse("[wave]Hello[/wave]");

            Assert.That(t.Parts, Has.Count.EqualTo(3));
            Assert.That(t.Parts[0], Is.TypeOf<TextEffectMarker>());
            Assert.That(t.Parts[2], Is.TypeOf<TextEffectMarker>());
            Assert.That(((string)t.Parts[1]), Is.EqualTo("Hello"));
        }

        [Test]
        public void ResolveText_ProducesVisibleTextAndSpan()
        {
            var resolved = TextTemplate.Parse("[wave]Hello[/wave]").ResolveText(Ctx);

            Assert.That(resolved.Text, Is.EqualTo("Hello"));
            Assert.That(resolved.Effects, Has.Count.EqualTo(1));
            Assert.That(resolved.Effects[0].Name, Is.EqualTo("wave"));
            Assert.That(resolved.Effects[0].Start, Is.EqualTo(0));
            Assert.That(resolved.Effects[0].Length, Is.EqualTo(5));
        }

        [Test]
        public void ResolveText_InterpolationInsideTheEffect_IsPartOfIt()
        {
            var ctx = Ctx;
            ctx.Variables.Set("n", 3d);
            var resolved = TextTemplate.Parse("[wave]{n} lives[/wave]").ResolveText(ctx);

            Assert.That(resolved.Text, Is.EqualTo("3 lives"));
            Assert.That(resolved.Effects[0].Start, Is.EqualTo(0));
            Assert.That(resolved.Effects[0].Length, Is.EqualTo(7));
        }

        [Test]
        public void ResolveText_UnknownEffect_StaysLiteralText()
        {
            var resolved = TextTemplate.Parse("[foo]bar[/foo]").ResolveText(Ctx);

            Assert.That(resolved.Text, Is.EqualTo("[foo]bar[/foo]"));
            Assert.That(resolved.Effects, Is.Empty);
        }

        [Test]
        public void ResolveText_UnclosedEffect_RunsToTheEnd()
        {
            var resolved = TextTemplate.Parse("[wave]abc").ResolveText(Ctx);

            Assert.That(resolved.Text, Is.EqualTo("abc"));
            Assert.That(resolved.Effects[0].Start, Is.EqualTo(0));
            Assert.That(resolved.Effects[0].Length, Is.EqualTo(3));
        }

        [Test]
        public void ResolveText_StrayClose_IsIgnored()
        {
            var resolved = TextTemplate.Parse("abc[/wave]").ResolveText(Ctx);

            Assert.That(resolved.Text, Is.EqualTo("abc"));
            Assert.That(resolved.Effects, Is.Empty);
        }

        [Test]
        public void Resolve_ReEmitsMarkersLiterally()
        {
            Assert.That(TextTemplate.Parse("[wave]Hi[/wave]").Resolve(Ctx), Is.EqualTo("[wave]Hi[/wave]"));
        }
    }
}
```

(If `EvalContext.Variables` has no `Set`/if the ctx is built differently, follow the existing `TextTemplateParseTests`/`ScriptCompilerLocalizationTests` ctx construction.)

- [ ] **Step 2: Run tests to verify they fail**

Run: `unity test --mode EditMode`
Expected: FAIL — compile error, no `TextEffectSyntax`/`ResolveText`.

- [ ] **Step 3: Implement**

Create `Runtime/Parsing/TextEffectSyntax.cs` with the four types. Modify `Runtime/Parsing/TextTemplate.cs` per the interface block (add `using System.Collections.Generic;` if absent — it already builds `List<object>`).

- [ ] **Step 4: Run tests to verify they pass**

Run: `unity test --mode EditMode`
Expected: PASS (+18 tests).

- [ ] **Step 5: Commit**

```bash
git add Runtime/Parsing Tests/Runtime
git commit -m "feat: text effect model and ResolvedText"
```

---

### Task 2: Lexer and parser markers (Runtime)

**Files:**
- Modify: `Runtime/Parsing/DslToken.cs`
- Modify: `Runtime/Parsing/DslLexer.cs`
- Modify: `Runtime/Parsing/DslParser.cs`
- Test: `Tests/Runtime/TextEffectParsingTests.cs` (new)

**Interfaces:**
- Consumes: `TextEffectSyntax`, `TextEffectMarker` (Task 1).
- Produces: `TokenKind.EffectStart`, `TokenKind.EffectEnd` (internal lexer vocabulary — not part of the DSL surface).

- [ ] **Step 1: Write the failing tests**

Create `Tests/Runtime/TextEffectParsingTests.cs`. Use the compiler the way `ScriptCompilerChoiceAndIntegrationTests` does (compile a script, then walk statements to reach a `SayStatement`); assert the template's parts:

```csharp
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class TextEffectParsingTests
    {
        private static TextTemplate Say(string source)
        {
            var parsed = new DslParser().Parse(source);
            // find the first SayStatement and return its .Text — mirror how the parser tests read
            // statements; return null when the line did not compile.
            foreach (var s in parsed.Statements)
                if (s is SayStatement say) return say.Text;
            return null;
        }

        [Test]
        public void Dialogue_MarkerTokensBecomeParts()
        {
            var template = Say("alice: [wave]Hi[/wave]\n");

            Assert.That(template, Is.Not.Null);
            Assert.That(template.Parts, Has.Count.EqualTo(3));
            Assert.That(template.Parts[0], Is.TypeOf<TextEffectMarker>());
            Assert.That(template.Parts[2], Is.TypeOf<TextEffectMarker>());
        }

        [Test]
        public void Dialogue_NoSpaceAroundMarker_StillSplits()
        {
            var template = Say("alice: [wave]Hi[/wave]\n");
            var resolved = template.ResolveText(new EvalContext());

            Assert.That(resolved.Text, Is.EqualTo("Hi"));
        }

        [Test]
        public void Narration_MarkerWorks()
        {
            var template = Say("> [shake]Run[/shake]\n");

            Assert.That(template.Parts[0], Is.TypeOf<TextEffectMarker>());
            Assert.That(template.Parts[2], Is.TypeOf<TextEffectMarker>());
        }

        [Test]
        public void Interpolation_ListLiteralInsideBraces_IsNotAMarker()
        {
            // {[1,2]} stays a list expression, not an effect marker.
            var template = Say("alice: {[1,2]}\n");
            Assert.That(template.ResolveText(new EvalContext()).Text, Does.Contain("1"));
        }

        [Test]
        public void TrailingIdTag_AfterAMarker_IsStillStripped()
        {
            var parsed = new DslParser().Parse("alice: [wave]Hi[/wave] @greet\n");
            // the SayStatement's id is "greet" and the marker is still a part of the text.
            // Assert via the statement (SayStatement exposes its id; if not, add the accessor in
            // the test by casting and reading the internal field through InternalsVisibleTo is
            // overkill — instead assert ResolveText has no "@greet").
            var say = (SayStatement)System.Linq.Enumerable.First(parsed.Statements, s => s is SayStatement);
            Assert.That(say.Text.ResolveText(new EvalContext()).Text, Is.EqualTo("Hi"));
        }
    }
}
```

(Implementer: `SayStatement` may not expose the id publicly — the last test asserts the visible text only, which is enough to show the `@greet` was stripped and the marker stayed in the text. Adjust namespaces to match the existing compiler tests.)

- [ ] **Step 2: Run tests to verify they fail**

Run: `unity test --mode EditMode`
Expected: FAIL — compile error, no `EffectStart`/`EffectEnd`.

- [ ] **Step 3: Implement**

`Runtime/Parsing/DslToken.cs` — add to the enum:

```csharp
InterpolationStart,
InterpolationEnd,
EffectStart,
EffectEnd
```

`Runtime/Parsing/DslLexer.cs` — in `ScanProseToken`, before the final `ScanProseWord()` call:

```csharp
if (c == '[' && TextEffectSyntax.TryParseMarker(_source, _pos, out int markerLength, out _, out bool isOpen))
{
    Emit(isOpen ? TokenKind.EffectStart : TokenKind.EffectEnd, _pos, markerLength);
    _pos += markerLength;
    return;
}
```

(`ScanCodeToken` is untouched, so `{...}` bodies and `set x = [...]` keep list literals.)

`Runtime/Parsing/DslParser.cs` — in `BuildProseTemplate`, after the `InterpolationStart` branch:

```csharp
if (token.Kind == TokenKind.EffectStart || token.Kind == TokenKind.EffectEnd)
{
    FlushLiteral(parts, literal);
    bool isOpen = token.Kind == TokenKind.EffectStart;
    parts.Add(new TextEffectMarker(TextEffectSyntax.MarkerName(token.Text), isOpen));
    source.Append(token.Text);
    previous = token;
    hasPrevious = true;
    continue;
}
```

The gap rule stays `token.Kind != TokenKind.InterpolationEnd`, so whitespace before a marker is appended to the literal (part of the visible text inside the effect) — `[wave] Hello` keeps its space, `[wave]Hello` does not.

- [ ] **Step 4: Run tests to verify they pass**

Run: `unity test --mode EditMode`
Expected: PASS (+5 tests), the existing DSL suite green.

- [ ] **Step 5: Commit**

```bash
git add Runtime/Parsing Tests/Runtime
git commit -m "feat: parse text effect markers in prose"
```

---

### Task 3: Thread ResolvedText through the dialogue path

**Files:**
- Modify: `Runtime/Commands/Presenters/IDialoguePresenter.cs`
- Modify: `Runtime/Commands/Builtin/SayLineCommand.cs`
- Modify: `UI/DialoguePresenter.cs`
- Modify: `Editor/Checks/StoryWalker.cs` (the `CountingDialogue` presenter)
- Modify: `Tests/Runtime/Doubles/RecordingDialoguePresenter.cs`
- Modify: `Tests/Runtime/Doubles/OrderRecordingPresenter.cs`
- Modify: `Tests/PlayMode/ReloadPlayModeTests.cs`, `Tests/PlayMode/StartRequestPlayModeTests.cs` (their `Dialogue` presenter)
- Test: `Tests/Runtime/SayLineCommandTextTests.cs` (new)

**Interfaces:**
- Consumes: `ResolvedText` (Task 1), markers produced by the parser (Task 2).
- Produces: `IDialoguePresenter.ShowLine(string characterId, ResolvedText text, bool alreadyRead, float voiceSeconds)` — a breaking signature change; `DialogueBoxView` still offers a `string` overload so direct callers and existing tests keep compiling.

`SayLineCommand` changes:
- private `ResolveText` returns `ResolvedText` (calls `_template.ResolveText(ctx)` / `TranslationTemplate(translated).ResolveText(ctx)`);
- `context.Dialogue.ShowLine(_characterId, text, alreadyRead, voiceSeconds)` passes the `ResolvedText`;
- history stores the visible text: `Text = text.Text`.

- [ ] **Step 1: Write the failing test**

Create `Tests/Runtime/SayLineCommandTextTests.cs`:

```csharp
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class SayLineCommandTextTests
    {
        [Test]
        public void SayLine_WithAnEffect_RecordsHistoryWithoutMarkers()
        {
            var dialogue = new RecordingDialoguePresenter();
            var reading = new ReadingState();
            var context = new StoryContext { Dialogue = dialogue, Reading = reading };
            var line = new SayLineCommand("alice", TextTemplate.Parse("[wave]Hi[/wave]"), null, null, "greet");

            CoroutineTestUtil.RunToCompletion(line.Execute(context, null));

            Assert.That(dialogue.Calls, Has.Count.EqualTo(1));
            Assert.That(dialogue.Calls[0].text, Is.EqualTo("Hi"));
            Assert.That(reading.History, Has.Count.EqualTo(1));
            Assert.That(reading.History[0].Text, Is.EqualTo("Hi"));
        }
    }
}
```

(Check the doubles first: `ReadingState` constructor and `StoryContext` shape — mirror the existing `RestPointHookTests`/`SayLineCommand` tests.)

- [ ] **Step 2: Run tests to verify they fail**

Run: `unity test --mode EditMode`
Expected: FAIL — compile error, `IDialoguePresenter.ShowLine` still takes `string` (and the `ResolvedText` call does not match).

- [ ] **Step 3: Implement**

`Runtime/Commands/Presenters/IDialoguePresenter.cs`:

```csharp
IEnumerator ShowLine(string characterId, ResolvedText text, bool alreadyRead, float voiceSeconds);
```

`Runtime/Commands/Builtin/SayLineCommand.cs`:
- change `private string ResolveText(StoryContext context)` → `private ResolvedText ResolveText(StoryContext context)` with `.ResolveText(ContextOf(context))` in both branches;
- `yield return context.Dialogue.ShowLine(_characterId, text, alreadyRead, voiceSeconds);` (unchanged call site, new type);
- `context.Reading.AddHistory(new HistoryEntry { …, Text = text.Text, LineId = _lineId });`.

`UI/DialoguePresenter.cs` — `ShowLine(string characterId, ResolvedText text, …)` and pass `text` straight to `dialogueBox.ShowText(displayName, nameColor, text, alreadyRead, voiceSeconds)` (the `ResolvedText` overload arrives in Task 4; for now the compiler needs it, so implement the `ResolvedText` overload in Task 4 — see the note in Task 4 Step 3, and if you want a green tree mid-task, keep the `string` overload delegating until Task 4).

`Editor/Checks/StoryWalker.cs` `CountingDialogue.ShowLine` — change the parameter type to `ResolvedText`; the counting body ignores text.

Doubles and play-mode presenters — change `ShowLine` parameter to `ResolvedText text`; where they record text, record `text.Text`.

- [ ] **Step 4: Run tests to verify they pass**

Run: `unity test --mode EditMode`
Expected: PASS — the new test plus the whole runtime/UI suite (the `DialogueBoxView.ShowText(string)` overload keeps the box tests compiling until Task 4 changes them; if the `DialoguePresenter` now calls a `ResolvedText` overload that does not exist yet, implement that overload together with Task 4 and commit Tasks 3+4 together if the tree does not compile in between).

- [ ] **Step 5: Commit**

```bash
git add Runtime/Commands UI Editor/Checks Tests
git commit -m "feat: dialogue carries resolved text with effects"
```

---

### Task 4: DialogueBoxView typing and vertex animation (UI)

**Files:**
- Create: `UI/TextEffectAnimation.cs`
- Modify: `UI/DialogueBoxView.cs`
- Test: `Tests/UI/TextEffectAnimationTests.cs` (new), extend `Tests/UI/DialogueBoxViewTests.cs`

**Interfaces:**
- Consumes: `ResolvedText`, `TextEffectSpan` (Task 1), `IDialoguePresenter` (Task 3).
- Produces: `TextEffectAnimation.Sample(string name, int charIndex, float time, float fontSize) -> Vector2` (pure); `DialogueBoxView.ShowText(string speakerName, Color nameColor, ResolvedText text, bool alreadyRead = false, float voiceSeconds = 0f)` overload.

`TextEffectAnimation` (pure, deterministic, no TMP):

```csharp
public static Vector2 Sample(string name, int charIndex, float time, float fontSize)
{
    // wave: a travelling vertical sine; shake: deterministic high-frequency jitter.
    // Amplitude scales with the font size; constants are fixed for the MVP.
    float amp = fontSize * (name == "wave" ? 0.04f : 0.06f);
    switch (name)
    {
        case "wave":
            return new Vector2(0f, Mathf.Sin(time * 6f + charIndex * 0.6f) * amp);
        case "shake":
            return new Vector2(
                Mathf.Sin(time * 17f + charIndex * 12.9898f) * amp,
                Mathf.Cos(time * 13f + charIndex * 78.233f) * amp);
        default:
            return Vector2.zero;
    }
}
```

`DialogueBoxView`:
- Add the `ResolvedText` overload; the existing `ShowText(..., string text, ...)` becomes a thin wrapper: `ShowText(speakerName, nameColor, new ResolvedText(text, System.Array.Empty<TextEffectSpan>()), alreadyRead, voiceSeconds)`.
- The real `ShowText(..., ResolvedText resolved, ...)` types/measures `resolved.Text` (replace every `text` reference in the existing body with a local `string visible = resolved.Text`), and before each `bodyText.text = …` assignment updates the active spans:
  - `private IReadOnlyList<TextEffectSpan> _activeEffects;` and `private int _shownChars;` and `private float _effectTime;`
  - after the typing reveal sets `bodyText.text`, set `_activeEffects = resolved.Effects; _shownChars = shown;` (and on the instant/skip/complete paths `_shownChars = visible.Length`).
- `ResetView` also clears `_activeEffects = null; _shownChars = 0; _effectTime = 0f;`.
- Add `LateUpdate` that, when `_activeEffects` is non-empty and `_shownChars > 0`, forces the mesh and shifts the vertices of characters `< _shownChars` inside any span:

```csharp
private void LateUpdate()
{
    if (bodyText == null || _activeEffects == null || _activeEffects.Count == 0 || _shownChars <= 0)
        return;

    bodyText.ForceMeshUpdate();
    TMP_TextInfo info = bodyText.textInfo;
    for (int i = 0; i < info.characterCount && i < _shownChars; i++)
    {
        if (!info.characterInfo[i].isVisible)
            continue;
        Vector2 offset = Vector2.zero;
        foreach (TextEffectSpan span in _activeEffects)
            if (i >= span.Start && i < span.Start + span.Length)
                offset += TextEffectAnimation.Sample(span.Name, i - span.Start, _effectTime, bodyText.fontSize);
        if (offset == Vector2.zero)
            continue;
        int vertex = info.characterInfo[i].vertexIndex;
        int material = info.characterInfo[i].materialReferenceIndex;
        for (int v = 0; v < 4; v++)
            info.meshInfo[material].vertices[vertex + v] += (Vector3)offset;
    }
    _effectTime += Time.deltaTime;
    bodyText.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
}
```

- [ ] **Step 1: Write the failing tests**

`Tests/UI/TextEffectAnimationTests.cs`:

```csharp
using NUnit.Framework;
using UnityEngine;

namespace NovelForge.UI.Tests
{
    public class TextEffectAnimationTests
    {
        [Test]
        public void Wave_ChangesWithTimeAndCharIndex_AndIsVertical()
        {
            var a = TextEffectAnimation.Sample("wave", 0, 0f, 100f);
            var b = TextEffectAnimation.Sample("wave", 0, 0.5f, 100f);
            var c = TextEffectAnimation.Sample("wave", 1, 0f, 100f);

            Assert.That(a.x, Is.EqualTo(0f));
            Assert.That(a.y, Is.Not.EqualTo(b.y));
            Assert.That(a.y, Is.Not.EqualTo(c.y));
        }

        [Test]
        public void Shake_IsDeterministic_AndHasBothAxes()
        {
            var a = TextEffectAnimation.Sample("shake", 3, 0.7f, 100f);
            var b = TextEffectAnimation.Sample("shake", 3, 0.7f, 100f);

            Assert.That(a, Is.EqualTo(b));
            Assert.That(a.x, Is.Not.EqualTo(0f));
            Assert.That(a.y, Is.Not.EqualTo(0f));
        }

        [Test]
        public void UnknownName_ReturnsZero()
        {
            Assert.That(TextEffectAnimation.Sample("nope", 0, 0f, 100f), Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void AmplitudeScalesWithFontSize()
        {
            Assert.That(TextEffectAnimation.Sample("wave", 0, 0f, 200f).y,
                Is.EqualTo(TextEffectAnimation.Sample("wave", 0, 0f, 100f).y * 2f).Within(1e-4f));
        }
    }
}
```

Extend `Tests/UI/DialogueBoxViewTests.cs` (the existing string-overload tests keep passing through the wrapper):

```csharp
[Test]
public void ShowText_WithEffects_TypesVisibleTextWithoutMarkers()
{
    var input = new FakeAdvanceInputSource { Pending = true };
    var view = CreateView(new FakeDeltaTimeSource { DeltaTime = 1f }, input);
    view.secondsPerCharacter = 0f;
    var resolved = TextTemplate.Parse("[wave]Hi[/wave]").ResolveText(new EvalContext());

    CoroutineTestUtil.RunToCompletion(view.ShowText("Alice", Color.white, resolved));

    Assert.AreEqual("Hi", view.bodyText.text);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `unity test --mode EditMode`
Expected: FAIL — no `TextEffectAnimation`, no `ResolvedText` overload on `ShowText`.

- [ ] **Step 3: Implement**

Per the interface block. Keep the existing `ShowText(..., string, ...)` body unchanged except that it now delegates; move the typing/auto logic into the `ResolvedText` overload using a local `visible` string. Note the `bodyText.text = text;` in the missing-advance-input branch and the final `bodyText.text = text;` after typing must also update `_shownChars`.

- [ ] **Step 4: Run tests to verify they pass**

Run: `unity test --mode EditMode`
Expected: PASS (+5 tests), the existing box/reading tests green through the `string` overload.

- [ ] **Step 5: Commit**

```bash
git add UI Tests/UI
git commit -m "feat: dialogue types and animates text effects"
```

---

### Task 5: Script checks for effect markers (Editor)

**Files:**
- Modify: `Editor/Checks/ScriptIssue.cs`
- Modify: `Editor/Checks/ScriptLineChecks.cs`
- Test: `Tests/Editor/Checks/ScriptLineChecksTests.cs` (extend; create if the checks live elsewhere)

**Interfaces:**
- Consumes: `TextTemplate.Parts` with markers (Task 2), `TextEffectSyntax.IsKnownEffect` (Task 1).
- Produces: three new `ScriptIssueKind` values: `UnbalancedTextEffect`, `NestedTextEffect`, `UnknownTextEffect` (all warnings, not added to `IsError`).

Rules (spec §Проверки), computed over each `SayStatement`'s template parts in `StructuralChecker.WalkTemplate` (which already has the statement line):
- walk parts, keep a stack of open marker names;
- open marker of an unknown name → `UnknownTextEffect` once per name;
- open marker whose stack already has a different name → `NestedTextEffect`;
- close marker with no matching open name → `UnbalancedTextEffect`;
- at end of the template, any open marker left → `UnbalancedTextEffect`.

- [ ] **Step 1: Write the failing tests**

Extend `Tests/Editor/Checks/ScriptLineChecksTests.cs` (the file that already tests the structural checks):

```csharp
[Test]
public void TextEffect_UnclosedOpen_Warns()
{
    var issues = ScriptLineChecks.Structural("alice: [wave]hi\n");
    Assert.That(issues, Has.Some.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.UnbalancedTextEffect));
}

[Test]
public void TextEffect_StrayClose_Warns()
{
    var issues = ScriptLineChecks.Structural("alice: hi[/wave]\n");
    Assert.That(issues, Has.Some.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.UnbalancedTextEffect));
}

[Test]
public void TextEffect_MismatchedPair_Warns()
{
    var issues = ScriptLineChecks.Structural("alice: [wave]hi[/shake]\n");
    Assert.That(issues, Has.Some.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.UnbalancedTextEffect));
}

[Test]
public void TextEffect_Nested_Warns()
{
    var issues = ScriptLineChecks.Structural("alice: [wave][shake]hi[/shake][/wave]\n");
    Assert.That(issues, Has.Some.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.NestedTextEffect));
}

[Test]
public void TextEffect_UnknownName_Warns()
{
    var issues = ScriptLineChecks.Structural("alice: [foo]hi[/foo]\n");
    Assert.That(issues, Has.Some.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.UnknownTextEffect));
}

[Test]
public void TextEffect_Balanced_DoesNotWarn()
{
    var issues = ScriptLineChecks.Structural("alice: [wave]hi[/wave]\n");
    Assert.That(issues, Is.Empty);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `unity test --mode EditMode`
Expected: FAIL — compile error, no such `ScriptIssueKind` values (and no warnings emitted).

- [ ] **Step 3: Implement**

`Editor/Checks/ScriptIssue.cs` — add the three values after `OffStage`.

`Editor/Checks/ScriptLineChecks.cs` — extend `StructuralChecker.WalkTemplate` to walk the parts (it currently only walks `IExpression`s); add a private `CheckTextEffects(TextTemplate, int line)` that implements the stack rules and appends issues. `WalkTemplate` already receives the line, so call `CheckTextEffects(template, line)` there.

- [ ] **Step 4: Run tests to verify they pass**

Run: `unity test --mode EditMode`
Expected: PASS (+6 tests).

- [ ] **Step 5: Commit**

```bash
git add Editor/Checks Tests/Editor
git commit -m "feat: script checks for text effect markers"
```

---

### Task 6: PlayMode — effects on a live scene

**Files:**
- Create: `Tests/PlayMode/TextEffectsPlayModeTests.cs`

**Interfaces:**
- Consumes: everything above. Setup mirrors `Tests/PlayMode/SaveLoadPlayModeTests.cs` (hand-wired scene: `DialogueBoxView` with `ManualAdvance`, real presenters, real frames).

- [ ] **Step 1: Write the tests**

Scenarios, each a `[UnityTest]`:
1. **Effects_TypeTheVisibleText** — story `label start\nalice: [wave]Hi[/wave]\nend good\n`; begin and advance to the line; the box shows `Hi` (never `[wave]`), and after a few frames `bodyText.textInfo.characterInfo[0].vertexIndex` vertices moved from their resting positions (capture one vertex before and after a frame).
2. **Effects_SkipAndAuto_FinishOnTheVisibleLength** — with skip on, a `[shake]`-wrapped line completes instantly (no stuck wait on the marker length).
3. **Effects_SaveRoundTrip_StoresNoMarkers** — save mid-story on an effected line, load; the history/dialogue text is `Hi`, not `[wave]Hi[/wave]`.

- [ ] **Step 2: Run PlayMode**

Run: `unity test --mode PlayMode`
Expected: PASS, the whole PlayMode suite green.

- [ ] **Step 3: Commit**

```bash
git add Tests/PlayMode
git commit -m "test: text effects on a live scene"
```

---

### Task 7: Documentation and changelog

**Files:**
- Modify: `CHANGELOG.md`
- Modify: `USAGE.md`

- [ ] **Step 1: USAGE.md**

In «Чтение»: текстовые эффекты реплики и нарратива — `[wave]текст[/wave]` и `[shake]текст[/shake]`; маркеры нулевой ширины, в текст не попадают; работают с `{expr}` внутри; в переводе эффект можно добавить/убрать/передвинуть; вложенность и параметры не поддержаны; предупреждения проверок (незакрытый/чужой/вложенный/неизвестный маркер). В «Сохранения и данные»: эффекты экранные, в сейвы/историю не пишутся, формат сейвов не менялся.

- [ ] **Step 2: CHANGELOG.md**

Under `## [Не выпущено]` → `### Добавлено`:

```markdown
- Текстовые эффекты реплики: `[wave]…[/wave]` и `[shake]…[/shake]` качают/трясут обёрнутые буквы, пока строка на экране; маркеры в текст не попадают, работают с `{expr}` и в переводах. Проверка сценария предупреждает о незакрытом, чужом, вложенном и неизвестном маркере.
```

Under `### Изменено`:

```markdown
- Ломается публичное API: `IDialoguePresenter.ShowLine` принимает `ResolvedText` (видимый текст + диапазоны эффектов) вместо `string`.
```

- [ ] **Step 3: Full test run**

Run: `unity test --mode EditMode` and `unity test --mode PlayMode`
Expected: PASS.

- [ ] **Step 4: Commit**

```bash
git add CHANGELOG.md USAGE.md
git commit -m "docs: text effects"
```

---

## Self-Review (чек-лист перед handoff)

1. **Spec coverage:** синтаксис/модель → T1/T2; печать по видимым символам + анимация → T4; проверки → T5; живое поведение и сейвы → T6; документация → T7; границы (не выбор/имя, ruby отдельно, без параметров/вложенности) соблюдены во всех задачах.
2. **No interface drift beyond the stated change:** `IDialoguePresenter.ShowLine` — единственная сломанная сигнатура; `DialogueBoxView.ShowText` сохраняет `string`-перегрузку; `IChoicePresenter` и сейвы не трогаются.
3. **Consistency:** `ResolvedText.Text` — видимый текст без маркеров везде (история, сейвы, откат, авто/skip); `TextEffectSyntax` — единственный источник правил разбора маркеров, им пользуются лексер, `TextTemplate.Parse` и проверки.
4. **Риски:** `ForceMeshUpdate()` в `LateUpdate` при активных эффектах — приемлемо для длины реплики (≤ `maxLineLength`), вне эффектов ранний выход и никаких затрат; ведущий пробел у `[wave] Hello` остаётся частью эффекта (косметика, TMP его на строке не покажет); `[door]`-образный литерал с известным именем (`[wave]`) в прозе станет эффектом, а не текстом — известное следствие выбранного синтаксиса, задокументировать в USAGE (`\[`-эскейпа нет, писать иначе).

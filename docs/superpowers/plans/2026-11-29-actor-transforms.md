# Трансформы актёров и анимации движения — план реализации

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Дать автору произвольные x/y/scale/z для актёров, постановку без реплики (`show`) и анимированное движение (`move`), по спеке [../specs/2026-11-29-actor-transforms-design.md](../specs/2026-11-29-actor-transforms-design.md).

**Architecture:** Трансформ — часть `ActorState` (сцена переключается с ключей-слотов на ключи-персонажи); новый `ActorPresenter` (`Runtime/Actors`, интерфейс `IActorPresenter` в `StoryContext`) владеет views актёров и пересчитывает доли сцены в мировые координаты по `ActorLayout`, который пушит `StageFitter` при каждом refit. Твины — корутины с smoothstep в `ActorView`, как существующие фейды.

**Tech Stack:** Unity 6000.6, C#, NUnit EditMode/PlayMode. Без новых пакетов.

## Global Constraints

- Тесты: `unity test --mode EditMode` (PlayMode только где указано); все зелёные перед каждым коммитом.
- Новые `.cs` файлы: `.meta` генерирует Unity при первом импорте; коммитим оба. `.meta` руками не писать.
- Комментарии в коде — английский, в стиле проекта (поясняют почему, не что). Документация (USAGE, CHANGELOG) — русский.
- Ошибки автора в рантайме — `Debug.LogError` с префиксом `NovelForge: ` и продолжение работы; исключения через границы корутин не летят.
- Числа из DSL парсятся с `CultureInfo.InvariantCulture` (точка — разделитель).
- Ломаем публичное API (пакет 0.x): `IDialoguePresenter` худеет до одного метода, `StageFitter.Configure` меняет сигнатуру. Каждый такой слом — пункт в CHANGELOG.
- Коммиты: conventional, lowercase (`feat: ...`, `test: ...`, `refactor: ...`, `docs: ...`).

---

### Task 1: ActorPlacement, поля трансформа в ActorState, SetTransform/AnimateTo в ActorView

**Files:**
- Create: `Runtime/Commands/ActorPlacement.cs`
- Modify: `Runtime/Commands/SceneState.cs` (ActorState: новые поля, Clone; CopyFrom через Clone)
- Modify: `Runtime/Actors/ActorView.cs` (SetTransform, AnimateTo, счётчик поколений)
- Test: `Tests/Runtime/ActorPlacementTests.cs` (новый), `Tests/Runtime/ActorViewTests.cs` (дополнить), `Tests/Runtime/SceneStateTests.cs` (дополнить)

**Interfaces:**
- Produces:
  - `ActorPlacement` — поля `float? X, Y, Scale; int? Z`; константы `LeftX=0.22f, CenterX=0.5f, RightX=0.78f`; `static bool IsPreset(string)`, `static float? PresetX(string)`, `static ActorPlacement ForPosition(string)`, `bool IsEmpty`, `void ApplyTo(ActorState)`.
  - `ActorState.X/Y/Scale/Z` (умолчания: CenterX, 0, 1, 0), `ActorState Clone()`.
  - `ActorView.SetTransform(Vector3 position, float scale, int sortingOrder)`, `ActorView.AnimateTo(Vector3 position, float scale, int sortingOrder, float seconds)`.

- [ ] **Step 1: Падающие тесты — ActorPlacement**

`Tests/Runtime/ActorPlacementTests.cs`:

```csharp
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class ActorPlacementTests
    {
        [Test]
        public void ForPosition_PresetsMapToClassicSlotFractions()
        {
            Assert.AreEqual(0.22f, ActorPlacement.ForPosition("left").X.Value, 0.0001f);
            Assert.AreEqual(0.5f, ActorPlacement.ForPosition("center").X.Value, 0.0001f);
            Assert.AreEqual(0.78f, ActorPlacement.ForPosition("right").X.Value, 0.0001f);
            Assert.IsNull(ActorPlacement.ForPosition(null));
            Assert.IsNull(ActorPlacement.ForPosition("above"));
        }

        [Test]
        public void ApplyTo_OnlySetFieldsOverrideTheState()
        {
            var state = new ActorState { CharacterId = "alice", X = 0.3f, Scale = 1.5f };
            new ActorPlacement { Y = 0.2f, Z = 4 }.ApplyTo(state);

            Assert.AreEqual(0.3f, state.X, "X not in the placement stays");
            Assert.AreEqual(0.2f, state.Y);
            Assert.AreEqual(1.5f, state.Scale, "Scale not in the placement stays");
            Assert.AreEqual(4, state.Z);
        }

        [Test]
        public void IsEmpty_TrueOnlyWithoutAnyField()
        {
            Assert.IsTrue(new ActorPlacement().IsEmpty);
            Assert.IsFalse(new ActorPlacement { Scale = 1f }.IsEmpty);
        }
    }
}
```

- [ ] **Step 2: Падающие тесты — ActorView.SetTransform/AnimateTo**

Дополнить `Tests/Runtime/ActorViewTests.cs`:

```csharp
        [Test]
        public void SetTransform_AppliesPositionScaleAndOrderAtOnce()
        {
            var view = CreateView(new FakeDeltaTimeSource { DeltaTime = 1f });

            view.SetTransform(new Vector3(3f, -1f, 0f), 2f, 15);

            Assert.AreEqual(new Vector3(3f, -1f, 0f), view.transform.position);
            Assert.AreEqual(2f, view.transform.localScale.x, 0.001f);
            Assert.AreEqual(15, view.spriteRenderer.sortingOrder);
        }

        [Test]
        public void AnimateTo_SmoothstepsPositionAndScale_ZAppliesAtStart()
        {
            var view = CreateView(new FakeDeltaTimeSource { DeltaTime = 0.05f });
            view.SetTransform(Vector3.zero, 1f, 10);

            var routine = view.AnimateTo(new Vector3(10f, 0f, 0f), 3f, 12, 0.2f);
            routine.MoveNext();   // t = 0.25 -> smoothstep = 0.15625

            Assert.AreEqual(12, view.spriteRenderer.sortingOrder, "z applies at the start of the move");
            Assert.AreEqual(10f * 0.15625f, view.transform.position.x, 0.001f);
            Assert.AreEqual(1f + 2f * 0.15625f, view.transform.localScale.x, 0.001f);

            CoroutineTestUtil.RunToCompletion(routine);
            Assert.AreEqual(10f, view.transform.position.x, 0.001f);
            Assert.AreEqual(3f, view.transform.localScale.x, 0.001f);
        }

        [Test]
        public void AnimateTo_InterruptedByNewerMove_EndsWithoutTouchingTheTransform()
        {
            var view = CreateView(new FakeDeltaTimeSource { DeltaTime = 0.05f });
            view.SetTransform(Vector3.zero, 1f, 10);
            var first = view.AnimateTo(new Vector3(10f, 0f, 0f), 1f, 10, 1f);
            first.MoveNext();
            float midX = view.transform.position.x;

            CoroutineTestUtil.RunToCompletion(view.AnimateTo(new Vector3(-4f, 0f, 0f), 1f, 10, 0.2f));

            Assert.IsFalse(first.MoveNext(), "the interrupted tween ends at once");
            Assert.AreEqual(-4f, view.transform.position.x, 0.001f);
            Assert.Greater(midX, 0f, "sanity: the first tween had moved the view before the interrupt");
        }

        [Test]
        public void SetTransform_InterruptsARunningTween()
        {
            var view = CreateView(new FakeDeltaTimeSource { DeltaTime = 0.05f });
            view.SetTransform(Vector3.zero, 1f, 10);
            var tween = view.AnimateTo(new Vector3(10f, 0f, 0f), 1f, 10, 1f);
            tween.MoveNext();

            view.SetTransform(new Vector3(2f, 0f, 0f), 1f, 10);

            Assert.IsFalse(tween.MoveNext(), "the instant placement cuts the tween");
            Assert.AreEqual(2f, view.transform.position.x, 0.001f);
        }

        [Test]
        public void AnimateTo_ZeroSeconds_SnapsToTarget()
        {
            var view = CreateView(new FakeDeltaTimeSource { DeltaTime = 0.05f });
            view.SetTransform(Vector3.zero, 1f, 10);

            CoroutineTestUtil.RunToCompletion(view.AnimateTo(new Vector3(5f, 1f, 0f), 2f, 11, 0f));

            Assert.AreEqual(new Vector3(5f, 1f, 0f), view.transform.position);
            Assert.AreEqual(2f, view.transform.localScale.x, 0.001f);
            Assert.AreEqual(11, view.spriteRenderer.sortingOrder);
        }
```

- [ ] **Step 3: Падающий тест — CopyFrom копирует трансформ**

Дополнить `Tests/Runtime/SceneStateTests.cs`:

```csharp
        [Test]
        public void CopyFrom_CopiesActorTransformsDetached()
        {
            var source = new SceneState();
            source.Actors["alice"] = new ActorState { CharacterId = "alice", Emotion = "happy", X = 0.3f, Y = 0.1f, Scale = 1.5f, Z = 2 };

            var copy = new SceneState();
            copy.CopyFrom(source);
            source.Actors["alice"].X = 0.9f;

            Assert.AreEqual(0.3f, copy.Actors["alice"].X, 0.0001f);
            Assert.AreEqual(0.1f, copy.Actors["alice"].Y, 0.0001f);
            Assert.AreEqual(1.5f, copy.Actors["alice"].Scale, 0.0001f);
            Assert.AreEqual(2, copy.Actors["alice"].Z);
        }
```

- [ ] **Step 4: Прогнать — убедиться, что падают**

Run: `unity test --mode EditMode`
Expected: FAIL — `ActorPlacement`, `SetTransform`, `AnimateTo`, `ActorState.X` не существуют (ошибки компиляции).

- [ ] **Step 5: Реализация**

`Runtime/Commands/ActorPlacement.cs`:

```csharp
namespace NovelForge.Runtime
{
    // The transform a line or a 'show'/'move' command asks for. Every field is optional: null
    // keeps the actor's current value, or the default (centre, floor, auto-fit, order 0) for an
    // actor not yet on screen.
    public class ActorPlacement
    {
        // The x fractions of the three classic slots.
        public const float LeftX = 0.22f;
        public const float CenterX = 0.5f;
        public const float RightX = 0.78f;

        public float? X;
        public float? Y;
        public float? Scale;
        public int? Z;

        public bool IsEmpty => X == null && Y == null && Scale == null && Z == null;

        public static bool IsPreset(string name) => name == "left" || name == "center" || name == "right";

        // The preset's x, or null for anything else.
        public static float? PresetX(string name) => name switch
        {
            "left" => LeftX,
            "center" => CenterX,
            "right" => RightX,
            _ => null,
        };

        // A line's trailing position word as a placement; null when the line has none.
        public static ActorPlacement ForPosition(string position)
        {
            float? x = PresetX(position);
            return x == null ? null : new ActorPlacement { X = x };
        }

        // Applies the set fields over the state's current ones.
        public void ApplyTo(ActorState state)
        {
            if (X != null) state.X = X.Value;
            if (Y != null) state.Y = Y.Value;
            if (Scale != null) state.Scale = Scale.Value;
            if (Z != null) state.Z = Z.Value;
        }
    }
}
```

`Runtime/Commands/SceneState.cs` — ActorState и CopyFrom:

```csharp
    public class ActorState
    {
        public string CharacterId;
        public string Emotion;
        // Fraction of the visible stage width; the classic slots were 0.22/0.5/0.78.
        public float X = ActorPlacement.CenterX;
        // Floor offset as a fraction of the stage height.
        public float Y;
        // Multiplier over the auto-fit scale.
        public float Scale = 1f;
        // Sorting order offset between actors.
        public int Z;

        public ActorState Clone() => new()
        {
            CharacterId = CharacterId,
            Emotion = Emotion,
            X = X,
            Y = Y,
            Scale = Scale,
            Z = Z,
        };
    }
```

В `CopyFrom` заменить тело цикла копирования актёров на:

```csharp
            foreach (var pair in other.Actors)
            {
                if (pair.Value != null)
                    Actors[pair.Key] = pair.Value.Clone();
            }
```

`Runtime/Actors/ActorView.cs` — добавить поле и два метода (using UnityEngine уже есть):

```csharp
        // Bumped by every placement or move; a tween from an older generation stops at its next step.
        private int _animationGeneration;

        public void SetTransform(Vector3 position, float scale, int sortingOrder)
        {
            _animationGeneration++;
            transform.position = position;
            transform.localScale = new Vector3(scale, scale, 1f);
            if (spriteRenderer != null)
                spriteRenderer.sortingOrder = sortingOrder;
        }

        // Smoothstep tween of position and scale; the sorting order applies at the start, so the
        // actor does not pop behind someone mid-move. A newer move or placement takes over.
        public IEnumerator AnimateTo(Vector3 position, float scale, int sortingOrder, float seconds)
        {
            int generation = ++_animationGeneration;
            if (spriteRenderer == null)
            {
                Debug.LogError("NovelForge: ActorView is missing spriteRenderer — skipping.");
                yield break;
            }

            spriteRenderer.sortingOrder = sortingOrder;
            if (seconds <= 0f)
            {
                transform.position = position;
                transform.localScale = new Vector3(scale, scale, 1f);
                yield break;
            }

            Vector3 fromPosition = transform.position;
            float fromScale = transform.localScale.x;
            float t = 0f;
            while (t < seconds)
            {
                t += TimeSource.DeltaTime;
                float k = Mathf.Clamp01(t / seconds);
                k = k * k * (3f - 2f * k);   // smoothstep
                if (generation != _animationGeneration)
                    yield break;
                transform.position = Vector3.LerpUnclamped(fromPosition, position, k);
                float s = Mathf.LerpUnclamped(fromScale, scale, k);
                transform.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
        }
```

- [ ] **Step 6: Прогнать — зелёные**

Run: `unity test --mode EditMode`
Expected: PASS (весь прогон, не только новые тесты).

- [ ] **Step 7: Commit**

```bash
git add Runtime/Commands/ActorPlacement.cs* Runtime/Commands/SceneState.cs* Runtime/Actors/ActorView.cs* Tests/Runtime/ActorPlacementTests.cs* Tests/Runtime/ActorViewTests.cs* Tests/Runtime/SceneStateTests.cs*
git commit -m "feat: actor placement type and transform tweens on ActorView"
```

---

### Task 2: ActorLayout, IActorPresenter, ActorPresenter, StoryContext.Actors

**Files:**
- Create: `Runtime/Actors/ActorLayout.cs`
- Create: `Runtime/Commands/Presenters/IActorPresenter.cs`
- Create: `Runtime/Actors/ActorPresenter.cs`
- Modify: `Runtime/Commands/StoryContext.cs` (+свойство Actors)
- Test: `Tests/Runtime/ActorPresenterTests.cs` (новый), `Tests/Runtime/Doubles/RecordingActorPresenter.cs` (новый)

**Interfaces:**
- Consumes: `ActorPlacement`, `ActorState.Clone()` (Task 1).
- Produces:
  - `ActorLayout` (struct): `float LeftEdge, FloorY, VisibleWidth, VisibleHeight, BaseScale`.
  - `IActorPresenter`: `IEnumerator ShowActor(ActorState state)`, `IEnumerator MoveActor(string characterId, ActorState target, float seconds)`, `void BeginMove(string characterId, ActorState target, float seconds)`, `IEnumerator HideActor(string characterId)`, `IEnumerator HideAllActors()`, `void ResetView()`.
  - `ActorPresenter : MonoBehaviour, IActorPresenter` — `internal CharacterLibrary library`, `internal Transform actorsRoot`, `internal IDeltaTimeSource TimeSource`, `void ApplyLayout(ActorLayout)`.
  - `StoryContext.Actors` (`IActorPresenter`, settable).

- [ ] **Step 1: Падающие тесты ActorPresenter**

`Tests/Runtime/ActorPresenterTests.cs`:

```csharp
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class ActorPresenterTests
    {
        private readonly List<GameObject> _spawned = new();
        private readonly List<Object> _assets = new();
        private ActorPresenter _presenter;
        private Transform _root;

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                Object.DestroyImmediate(go);
            _spawned.Clear();
            foreach (var asset in _assets)
                Object.DestroyImmediate(asset);
            _assets.Clear();
        }

        private static ActorLayout Layout => new()
        {
            LeftEdge = -8f,
            FloorY = 0f,
            VisibleWidth = 16f,
            VisibleHeight = 9f,
            BaseScale = 2f,
        };

        private void CreatePresenter(IDeltaTimeSource time = null)
        {
            var go = new GameObject("Stage");
            _spawned.Add(go);
            _root = new GameObject("Actors").transform;
            _root.SetParent(go.transform);
            _presenter = go.AddComponent<ActorPresenter>();
            _presenter.library = Library();
            _presenter.actorsRoot = _root;
            _presenter.TimeSource = time ?? new FakeDeltaTimeSource { DeltaTime = 1f };
            _presenter.ApplyLayout(Layout);
        }

        private CharacterLibrary Library()
        {
            var texture = new Texture2D(4, 4);
            var happy = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero);
            var sad = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero);
            _assets.Add(texture);
            _assets.Add(happy);
            _assets.Add(sad);
            var alice = ScriptableObject.CreateInstance<CharacterDefinition>();
            alice.id = "alice";
            alice.poses = new[]
            {
                new CharacterDefinition.Pose { emotion = "happy", sprite = happy },
                new CharacterDefinition.Pose { emotion = "sad", sprite = sad },
            };
            var library = ScriptableObject.CreateInstance<CharacterLibrary>();
            library.characters = new[] { alice };
            _assets.Add(alice);
            _assets.Add(library);
            return library;
        }

        private static ActorState State(string id, string emotion, float x) =>
            new() { CharacterId = id, Emotion = emotion, X = x };

        private Transform View(string characterId) => _root.Find(characterId);

        [Test]
        public void ShowActor_CreatesAViewAtTheLayoutPosition()
        {
            CreatePresenter();

            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", "happy", 0.25f)));

            Transform view = View("alice");
            Assert.IsNotNull(view, "the view appears under the actors root");
            Assert.AreEqual(-8f + 0.25f * 16f, view.position.x, 0.001f);
            Assert.AreEqual(0f, view.position.y, 0.001f);
            Assert.AreEqual(2f, view.localScale.x, 0.001f);
            Assert.AreEqual(10, view.GetComponent<SpriteRenderer>().sortingOrder);
            Assert.AreEqual(1f, view.GetComponent<SpriteRenderer>().color.a, 0.001f, "faded in (fast test clock)");
        }

        [Test]
        public void ShowActor_ZShiftsTheSortingOrder()
        {
            CreatePresenter();
            var state = State("alice", "happy", 0.5f);
            state.Z = 5;

            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(state));

            Assert.AreEqual(15, View("alice").GetComponent<SpriteRenderer>().sortingOrder);
        }

        [Test]
        public void ShowActor_YOffsetsFromTheFloor()
        {
            CreatePresenter();
            var state = State("alice", "happy", 0.5f);
            state.Y = 0.5f;

            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(state));

            Assert.AreEqual(4.5f, View("alice").position.y, 0.001f);
        }

        [Test]
        public void ShowActor_WithoutEmotionAndNotOnScreen_LogsErrorAndCreatesNothing()
        {
            CreatePresenter();

            LogAssert.Expect(LogType.Error, "NovelForge: 'show alice' without an emotion — nothing to show yet.");
            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", null, 0.3f)));

            Assert.IsNull(View("alice"));
        }

        [Test]
        public void ShowActor_PlacementOnlyOnShownActor_KeepsTheSprite()
        {
            CreatePresenter();
            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", "happy", 0.25f)));
            Sprite sprite = View("alice").GetComponent<SpriteRenderer>().sprite;

            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", null, 0.75f)));

            Assert.AreEqual(-8f + 0.75f * 16f, View("alice").position.x, 0.001f);
            Assert.AreEqual(sprite, View("alice").GetComponent<SpriteRenderer>().sprite, "the sprite is untouched");
        }

        [Test]
        public void ShowActor_UnknownCharacter_LogsError()
        {
            CreatePresenter();

            LogAssert.Expect(LogType.Error, "NovelForge: no character registered for id 'bob' — skipping actor.");
            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("bob", "happy", 0.5f)));

            Assert.IsNull(View("bob"));
        }

        [Test]
        public void ShowActor_UnknownEmotion_LogsErrorAndLeavesActorUnchanged()
        {
            CreatePresenter();
            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", "happy", 0.25f)));

            LogAssert.Expect(LogType.Error, "NovelForge: character 'alice' has no sprite for emotion 'angry' — leaving actor unchanged.");
            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", "angry", 0.75f)));

            Assert.AreEqual(-8f + 0.25f * 16f, View("alice").position.x, 0.001f, "the transform stays too");
        }

        [Test]
        public void ApplyLayout_RepositionsShownActors()
        {
            CreatePresenter();
            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", "happy", 0.25f)));

            _presenter.ApplyLayout(new ActorLayout { LeftEdge = -4f, FloorY = 1f, VisibleWidth = 8f, VisibleHeight = 4.5f, BaseScale = 1f });

            Transform view = View("alice");
            Assert.AreEqual(-4f + 0.25f * 8f, view.position.x, 0.001f);
            Assert.AreEqual(1f, view.position.y, 0.001f);
            Assert.AreEqual(1f, view.localScale.x, 0.001f);
        }

        [Test]
        public void MoveActor_AnimatesToTheTarget()
        {
            CreatePresenter(new FakeDeltaTimeSource { DeltaTime = 0.05f });
            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", "happy", 0.25f)));
            var target = State("alice", "happy", 0.75f);
            target.Scale = 1.5f;

            CoroutineTestUtil.RunToCompletion(_presenter.MoveActor("alice", target, 0.2f));

            Assert.AreEqual(-8f + 0.75f * 16f, View("alice").position.x, 0.001f);
            Assert.AreEqual(3f, View("alice").localScale.x, 0.001f, "BaseScale 2 * 1.5");
        }

        [Test]
        public void MoveActor_ActorNotOnScreen_LogsError()
        {
            CreatePresenter();

            LogAssert.Expect(LogType.Error, "NovelForge: actor 'alice' is not on screen — 'show' it before 'move'.");
            CoroutineTestUtil.RunToCompletion(_presenter.MoveActor("alice", State("alice", null, 0.5f), 1f));
        }

        [Test]
        public void HideActor_FadesOutAndParksTheView_ShowAgainReusesIt()
        {
            CreatePresenter();
            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", "happy", 0.25f)));
            Transform view = View("alice");

            CoroutineTestUtil.RunToCompletion(_presenter.HideActor("alice"));

            Assert.IsFalse(view.gameObject.activeSelf, "the hidden view is parked, not destroyed");
            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", "sad", 0.5f)));
            Assert.AreSame(view, View("alice"), "the next show reuses the parked view");
            Assert.IsTrue(view.gameObject.activeSelf);
        }

        [Test]
        public void HideAllActors_ParksEveryView()
        {
            CreatePresenter();
            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", "happy", 0.25f)));

            CoroutineTestUtil.RunToCompletion(_presenter.HideAllActors());

            Assert.IsFalse(View("alice").gameObject.activeSelf);
        }

        [Test]
        public void ResetView_ParksEverythingAndForgetsTheStates()
        {
            CreatePresenter();
            CoroutineTestUtil.RunToCompletion(_presenter.ShowActor(State("alice", "happy", 0.25f)));

            _presenter.ResetView();

            Assert.IsFalse(View("alice").gameObject.activeSelf);
            // The forgotten state means a layout push does not resurrect the view.
            _presenter.ApplyLayout(Layout);
            Assert.IsFalse(View("alice").gameObject.activeSelf);
        }
    }
}
```

- [ ] **Step 2: Прогнать — ошибки компиляции**

Run: `unity test --mode EditMode`
Expected: FAIL — `ActorLayout`, `ActorPresenter` не существуют.

- [ ] **Step 3: Реализация**

`Runtime/Actors/ActorLayout.cs`:

```csharp
namespace NovelForge.Runtime
{
    // The world-space frame actor fractions resolve against. StageFitter pushes one on every
    // refit; the presenter applies it to the actors already on screen.
    public struct ActorLayout
    {
        public float LeftEdge;      // world x of the visible area's left edge
        public float FloorY;        // world y the actors' feet rest on
        public float VisibleWidth;
        public float VisibleHeight;
        public float BaseScale;     // visible height over the stage's reference height
    }
}
```

`Runtime/Commands/Presenters/IActorPresenter.cs`:

```csharp
using System.Collections;

namespace NovelForge.Runtime
{
    public interface IActorPresenter
    {
        // Puts the actor on screen in the state's transform at once: a line's tags, 'show', a replay.
        IEnumerator ShowActor(ActorState state);
        // Animates the actor to the target over seconds; z applies at the start of the move.
        IEnumerator MoveActor(string characterId, ActorState target, float seconds);
        // The same move without making the caller wait ('nowait'); the presenter drives it.
        void BeginMove(string characterId, ActorState target, float seconds);
        IEnumerator HideActor(string characterId);
        IEnumerator HideAllActors();
        void ResetView();
    }
}
```

`Runtime/Actors/ActorPresenter.cs`:

```csharp
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NovelForge.Runtime
{
    // Owns the actors on stage: creates a view per character on first show, places views from
    // their scene-fraction state against the layout StageFitter pushes, animates moves. Hidden
    // views are parked (deactivated), not destroyed, so the next show reuses them.
    public class ActorPresenter : MonoBehaviour, IActorPresenter
    {
        private const int BaseSortingOrder = 10;

        [SerializeField] internal CharacterLibrary library;
        [SerializeField] internal Transform actorsRoot;

        internal IDeltaTimeSource TimeSource = new UnityDeltaTimeSource();

        private readonly Dictionary<string, ActorView> _views = new();
        // The last transform applied per character, so a layout push can re-place everyone.
        private readonly Dictionary<string, ActorState> _states = new();
        private ActorLayout _layout;

        public void ApplyLayout(ActorLayout layout)
        {
            _layout = layout;
            foreach (var pair in _states)
            {
                if (_views.TryGetValue(pair.Key, out ActorView view) && view != null && view.gameObject.activeSelf)
                    view.SetTransform(WorldPosition(pair.Value), WorldScale(pair.Value), BaseSortingOrder + pair.Value.Z);
            }
        }

        public IEnumerator ShowActor(ActorState state)
        {
            if (state == null || string.IsNullOrEmpty(state.CharacterId))
                yield break;
            if (library == null)
            {
                Debug.LogError("NovelForge: ActorPresenter is missing library — skipping actor.");
                yield break;
            }
            if (!library.TryGetCharacter(state.CharacterId, out var character))
            {
                Debug.LogError($"NovelForge: no character registered for id '{state.CharacterId}' — skipping actor.");
                yield break;
            }

            bool onScreen = _views.TryGetValue(state.CharacterId, out ActorView existing) && existing != null && existing.gameObject.activeSelf;
            if (!onScreen && string.IsNullOrEmpty(state.Emotion))
            {
                Debug.LogError($"NovelForge: 'show {state.CharacterId}' without an emotion — nothing to show yet.");
                yield break;
            }

            Sprite sprite = null;
            if (!string.IsNullOrEmpty(state.Emotion) && !character.TryGetSprite(state.Emotion, out sprite))
            {
                Debug.LogError($"NovelForge: character '{state.CharacterId}' has no sprite for emotion '{state.Emotion}' — leaving actor unchanged.");
                yield break;
            }

            ActorView view = EnsureView(state.CharacterId);
            _states[state.CharacterId] = state.Clone();
            // The transform first, so a fade-in starts at the right spot.
            view.SetTransform(WorldPosition(state), WorldScale(state), BaseSortingOrder + state.Z);
            if (sprite != null)
                yield return view.ShowSprite(sprite);
        }

        public IEnumerator MoveActor(string characterId, ActorState target, float seconds)
        {
            if (!TryGetActiveView(characterId, out ActorView view))
            {
                Debug.LogError($"NovelForge: actor '{characterId}' is not on screen — 'show' it before 'move'.");
                yield break;
            }
            _states[characterId] = target.Clone();
            yield return view.AnimateTo(WorldPosition(target), WorldScale(target), BaseSortingOrder + target.Z, seconds);
        }

        public void BeginMove(string characterId, ActorState target, float seconds)
        {
            if (!TryGetActiveView(characterId, out ActorView view))
            {
                Debug.LogError($"NovelForge: actor '{characterId}' is not on screen — 'show' it before 'move'.");
                return;
            }
            _states[characterId] = target.Clone();
            StartCoroutine(view.AnimateTo(WorldPosition(target), WorldScale(target), BaseSortingOrder + target.Z, seconds));
        }

        public IEnumerator HideActor(string characterId)
        {
            // Hiding an actor that is not on screen is a no-op, like an empty slot before.
            if (!TryGetActiveView(characterId, out ActorView view))
                yield break;
            _states.Remove(characterId);
            yield return view.HideSprite();
            view.gameObject.SetActive(false);
        }

        // Steps every fade-out in the same frame, so all actors leave together.
        public IEnumerator HideAllActors()
        {
            var fades = new List<IEnumerator>();
            foreach (var pair in _views)
            {
                if (pair.Value != null && pair.Value.gameObject.activeSelf)
                    fades.Add(pair.Value.HideSprite());
            }
            _states.Clear();

            while (fades.Count > 0)
            {
                fades.RemoveAll(fade => !fade.MoveNext());
                if (fades.Count > 0)
                    yield return null;
            }

            foreach (var pair in _views)
            {
                if (pair.Value != null)
                    pair.Value.gameObject.SetActive(false);
            }
        }

        public void ResetView()
        {
            StopAllCoroutines();   // a 'nowait' move still in flight dies here
            foreach (var pair in _views)
            {
                if (pair.Value == null)
                    continue;
                pair.Value.ResetView();
                pair.Value.gameObject.SetActive(false);
            }
            _states.Clear();
        }

        private bool TryGetActiveView(string characterId, out ActorView view)
        {
            view = null;
            return _views.TryGetValue(characterId, out view) && view != null && view.gameObject.activeSelf;
        }

        private ActorView EnsureView(string characterId)
        {
            if (_views.TryGetValue(characterId, out ActorView view) && view != null)
            {
                view.gameObject.SetActive(true);
                return view;
            }
            var go = new GameObject(characterId);
            go.transform.SetParent(actorsRoot != null ? actorsRoot : transform, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.color = new Color(1f, 1f, 1f, 0f);
            renderer.sortingOrder = BaseSortingOrder;
            view = go.AddComponent<ActorView>();
            view.spriteRenderer = renderer;
            view.TimeSource = TimeSource;
            _views[characterId] = view;
            return view;
        }

        private Vector3 WorldPosition(ActorState state) => new(
            _layout.LeftEdge + state.X * _layout.VisibleWidth,
            _layout.FloorY + state.Y * _layout.VisibleHeight,
            0f);

        private float WorldScale(ActorState state) => _layout.BaseScale * state.Scale;
    }
}
```

`Runtime/Commands/StoryContext.cs` — после свойства `Dialogue`:

```csharp
        // Optional: without it the actor commands and a line's actor tags do nothing, as in the script checks.
        public IActorPresenter Actors { get; set; }
```

`Tests/Runtime/Doubles/RecordingActorPresenter.cs`:

```csharp
using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime.Tests
{
    public class RecordingActorPresenter : IActorPresenter
    {
        public readonly List<ActorState> ShowCalls = new();
        public readonly List<(string characterId, ActorState target, float seconds)> MoveCalls = new();
        public readonly List<(string characterId, ActorState target, float seconds)> BeginMoveCalls = new();
        public readonly List<string> HideCalls = new();
        public int HideAllCount;

        public IEnumerator ShowActor(ActorState state)
        {
            ShowCalls.Add(state.Clone());
            yield break;
        }

        public IEnumerator MoveActor(string characterId, ActorState target, float seconds)
        {
            MoveCalls.Add((characterId, target.Clone(), seconds));
            yield break;
        }

        public void BeginMove(string characterId, ActorState target, float seconds) =>
            BeginMoveCalls.Add((characterId, target.Clone(), seconds));

        public IEnumerator HideActor(string characterId)
        {
            HideCalls.Add(characterId);
            yield break;
        }

        public IEnumerator HideAllActors()
        {
            HideAllCount++;
            yield break;
        }

        public void ResetView() { }
    }
}
```

- [ ] **Step 4: Прогнать — зелёные**

Run: `unity test --mode EditMode`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Runtime/Actors/ActorLayout.cs* Runtime/Actors/ActorPresenter.cs* Runtime/Commands/Presenters/IActorPresenter.cs* Runtime/Commands/StoryContext.cs* Tests/Runtime/ActorPresenterTests.cs* Tests/Runtime/Doubles/RecordingActorPresenter.cs*
git commit -m "feat: ActorPresenter owns actor views and resolves scene fractions"
```

---

### Task 3: Командный слой — show/move, реплика и hide на трансформах, SceneState по персонажу

Самая ломкая задача: `IDialoguePresenter` худеет, ключи `SceneState.Actors` меняются со слотов на
id персонажей. Все сломы чинятся в этой же задаче — коммитим дважды (3.1 ядро, 3.2 новые команды).

**Files:**
- Modify: `Runtime/Commands/Presenters/IDialoguePresenter.cs` — один метод
- Modify: `Runtime/Commands/Builtin/SayLineCommand.cs` — placement вместо position
- Modify: `Runtime/Commands/Builtin/HideActorCommand.cs` — цель по персонажу/пресету
- Modify: `Runtime/Commands/SceneState.cs` — UpsertActor, Replay через context.Actors
- Modify: `Runtime/Parsing/ScriptCompiler.cs:428` — LowerSay передаёт `ActorPlacement.ForPosition(say.Position)`
- Modify: `Runtime/Parsing/CommandRegistry.cs` — BuiltinNames + регистрация show/move
- Create: `Runtime/Commands/Builtin/ShowActorCommand.cs`, `Runtime/Commands/Builtin/MoveActorCommand.cs`
- Modify: `UI/DialoguePresenter.cs` — ShowLine без emotion/position (остальное чистится в Task 5)
- Doubles: `Tests/Runtime/Doubles/RecordingDialoguePresenter.cs`, `Tests/Runtime/Doubles/OrderRecordingPresenter.cs`, `Editor/Checks/StoryWalker.cs` (CountingDialogue), `Tests/PlayMode/ReloadPlayModeTests.cs` (Dialogue), `Tests/PlayMode/StartRequestPlayModeTests.cs` (Dialogue)
- Tests: `Tests/Runtime/ActorCommandTests.cs` (новый), `Tests/Runtime/ContentCommandsTests.cs`, `Tests/Runtime/SceneStateTests.cs`, `Tests/Runtime/RestPointHookTests.cs`, `Tests/Runtime/VoiceLineCommandTests.cs`, `Tests/Runtime/Reading/ReadingCommandsTests.cs`, `Tests/Editor/CharacterUsageValidatorTests.cs`, `Tests/UI/DialoguePresenterTests.cs` (только вызовы ShowLine)

**Interfaces:**
- Consumes: `ActorPlacement`, `ActorState.Clone()`, `IActorPresenter`, `StoryContext.Actors`, `RecordingActorPresenter` (Tasks 1-2).
- Produces:
  - `SceneState.UpsertActor(string characterId, string emotion, ActorPlacement placement) -> ActorState`
  - `IDialoguePresenter.ShowLine(string characterId, string text, bool alreadyRead, float voiceSeconds)` — единственный метод.
  - `ShowActorCommand.CharacterId/Emotion`, `internal ActorPlacement Placement`, `internal static bool TryReadValue(string[] tokens, ref int i, string keyword, out float value)`
  - `MoveActorCommand.CharacterId/Seconds/NoWait`, `internal ActorPlacement Placement`
  - `HideActorCommand.Target`, `HideActorCommand.HidesAll`

- [ ] **Step 1: Падающие тесты ядра (SceneState, реплика, hide)**

Переписать затронутые тесты `Tests/Runtime/SceneStateTests.cs` (точечные замены; остальное в файле не трогаем):

```csharp
        private static StoryContext Run(string source)
        {
            var context = new StoryContext
            {
                Dialogue = new RecordingDialoguePresenter(),
                Actors = new RecordingActorPresenter(),
                Backgrounds = new RecordingBackgroundPresenter(),
                Audio = new RecordingAudioPresenter(),
            };
            ...
        }

        [Test]
        public void SayLine_WithEmotion_SetsActorAtPosition()
        {
            ActorState actor = Run("Alice: hi #happy left\n").Scene.Actors["Alice"];

            Assert.AreEqual("Alice", actor.CharacterId);
            Assert.AreEqual("happy", actor.Emotion);
            Assert.AreEqual(0.22f, actor.X, 0.0001f);
        }

        [Test]
        public void SayLine_WithoutPosition_StandsAtCenter()
        {
            Assert.AreEqual(0.5f, Run("Alice: hi #happy\n").Scene.Actors["Alice"].X, 0.0001f);
        }

        [Test]
        public void Hide_RemovesOnlyTheActorAtThatPreset()
        {
            SceneState scene = Run("Alice: hi #happy left\nBob: yo #sad right\nhide left\n").Scene;

            CollectionAssert.AreEquivalent(new[] { "Bob" }, scene.Actors.Keys);
        }

        [Test]
        public void Replay_AfterHide_DoesNotShowHiddenActor()
        {
            StoryContext played = Run("Alice: hi #happy left\nBob: yo #sad right\nhide left\n");
            var recorder = new OrderRecordingPresenter();
            var context = new StoryContext { Actors = recorder };
            context.Scene.CopyFrom(played.Scene);

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));

            CollectionAssert.AreEqual(new[] { "actor:Bob:sad" }, recorder.Log);
        }

        [Test]
        public void Replay_CallsPresentersInOrder_BgThenCgThenMusicThenActors()
        {
            var recorder = new OrderRecordingPresenter();
            var context = new StoryContext { Backgrounds = recorder, Audio = recorder, Actors = recorder };
            context.Scene.Background = "room";
            context.Scene.Cg = "sunset";
            context.Scene.Music = "theme";
            context.Scene.Actors["Alice"] = new ActorState { CharacterId = "Alice", Emotion = "happy", X = 0.22f };
            context.Scene.Actors["Bob"] = new ActorState { CharacterId = "Bob", Emotion = "sad" };

            CoroutineTestUtil.RunToCompletion(context.Scene.Replay(context));

            // Equal Z: the character id breaks the tie, so the replay order is stable.
            CollectionAssert.AreEqual(
                new[] { "bg:room", "cg:sunset", "music:theme", "actor:Alice:happy", "actor:Bob:sad" },
                recorder.Log);
        }

        [Test]
        public void Replay_WithDetachedRunner_HandsMusicOffInsteadOfWaiting()
        {
            // как было, но context = new StoryContext { Backgrounds = recorder, Audio = recorder, Actors = recorder }
            // и ожидание: new[] { "bg:room", "actor:Alice:happy" }, затем music через detached
        }
```

Тесты `HideAll_RemovesEveryActorIncludingUnpositioned`, `SayLine_WithoutEmotion_LeavesActorsUnchanged`,
`CopyFrom_IsDeep`, `CopyFrom_NullActorsOrEntries`, `Replay_EmptyScene`, `Replay_NullPresenters`,
`CopyFrom_Null_ClearsAll` остаются в силе; в ключах `"left"` меняем на id персонажей там, где ключ
важен семантически (`HideAll...`, `Narration_LeavesActorsUnchanged` → `new[] { "Alice" }`).

В `Tests/Runtime/ContentCommandsTests.cs`:

```csharp
        [Test]
        public void SayLine_DelegatesToDialoguePresenter()
        {
            var dialogue = new RecordingDialoguePresenter();
            var context = new StoryContext { Dialogue = dialogue, Actors = new RecordingActorPresenter() };
            var command = new SayLineCommand("Alice", TestTemplates.Literal("Привет!"), "happy", ActorPlacement.ForPosition("left"), "line_1");

            CoroutineTestUtil.RunToCompletion(command.Execute(context, new StoryPointer()));

            Assert.AreEqual(1, dialogue.Calls.Count);
            Assert.AreEqual(("Alice", "Привет!", false), dialogue.Calls[0]);
        }
```

Hide-тесты того же файла переписываем на новую семантику: актёра нет на экране — тихий no-op
(без вызовов презентера); презентер не подключён при найденном актёре — ошибка
`NovelForge: no IActorPresenter wired — skipping hide.`; `hide all` — `HideAllCount == 1`.
Механическое правило для остальных файлов: 4-й аргумент конструктора `SayLineCommand` был строкой
позиции — `"left"` становится `ActorPlacement.ForPosition("left")`, `null` остаётся `null`;
контекстам, где у реплики есть `#emotion`, добавляем `Actors = new RecordingActorPresenter()`
(иначе неожиданный error-лог уронит тест).

- [ ] **Step 2: Прогнать — ошибки компиляции по всем затронутым файлам**

Run: `unity test --mode EditMode`
Expected: FAIL компиляции (сигнатуры ещё старые).

- [ ] **Step 3: Реализация ядра**

`Runtime/Commands/Presenters/IDialoguePresenter.cs`:

```csharp
using System.Collections;

namespace NovelForge.Runtime
{
    public interface IDialoguePresenter
    {
        IEnumerator ShowLine(string characterId, string text, bool alreadyRead, float voiceSeconds);
    }
}
```

`Runtime/Commands/SceneState.cs`: комментарий у `Actors` — «Keyed by character id.»; добавить
метод (и гард на null-словарь, как в CopyFrom):

```csharp
        // Returns the character's state, creating it with the defaults when missing; the emotion and
        // the placement's set fields go over it. The state lives in Actors, so saves and rollback
        // records see the change at once.
        public ActorState UpsertActor(string characterId, string emotion, ActorPlacement placement)
        {
            Actors ??= new Dictionary<string, ActorState>();
            if (!Actors.TryGetValue(characterId, out ActorState state) || state == null)
            {
                state = new ActorState { CharacterId = characterId };
                Actors[characterId] = state;
            }
            if (!string.IsNullOrEmpty(emotion))
                state.Emotion = emotion;
            placement?.ApplyTo(state);
            return state;
        }
```

В `Replay` заменить блок актёров (`if (context.Dialogue == null) yield break;` и цикл по позициям) на:

```csharp
            if (context.Actors != null)
            {
                // Z first so a replay stacks the actors as saved; the id keeps the order stable.
                var actors = new List<ActorState>(Actors.Values);
                actors.Sort((a, b) => a.Z != b.Z ? a.Z.CompareTo(b.Z) : string.CompareOrdinal(a.CharacterId, b.CharacterId));
                foreach (ActorState actor in actors)
                    yield return context.Actors.ShowActor(actor);
            }
```

`Runtime/Commands/Builtin/SayLineCommand.cs`: поле `_position` → `_placement` (тип `ActorPlacement`),
конструктор `(string characterId, TextTemplate template, string emotion, ActorPlacement placement, string lineId)`.
Начало `Execute`:

```csharp
        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            // Actor tags upsert the actor: the emotion picks the sprite, the placement the transform.
            // A placement without an emotion only moves an actor already on screen — a new one has no
            // sprite to show, so the tags are ignored (a lone position word used to be a no-op too).
            if (_characterId != null && (_emotion != null || (_placement != null && context.Scene.Actors.ContainsKey(_characterId))))
            {
                ActorState state = context.Scene.UpsertActor(_characterId, _emotion, _placement);
                if (context.Actors == null)
                    Debug.LogError("NovelForge: no IActorPresenter wired — skipping actor.");
                else
                    yield return context.Actors.ShowActor(state);
            }
            // ... дальше без изменений до ShowLine ...
            yield return context.Dialogue.ShowLine(_characterId, text, alreadyRead, voiceSeconds);
```

`Runtime/Commands/Builtin/HideActorCommand.cs`:

```csharp
using System;
using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "hide <character>" fades that actor out; "hide left" still finds whoever stands at the
    // preset; "hide all" fades everyone. Hiding someone not on screen is a silent no-op, like
    // hiding an empty slot before.
    public class HideActorCommand : Command
    {
        public const string AllKeyword = "all";

        private readonly string _target;

        public HideActorCommand(string rawArgs)
        {
            string target = rawArgs?.Trim();
            if (string.IsNullOrEmpty(target))
                throw new ArgumentException("expected a character id, a position (e.g. 'left') or 'all'.");
            _target = target;
        }

        public string Target => _target;
        public bool HidesAll => _target == AllKeyword;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (HidesAll)
            {
                context.Scene.Actors.Clear();
                if (context.Actors == null)
                {
                    Debug.LogError("NovelForge: no IActorPresenter wired — skipping hide.");
                    yield break;
                }
                yield return context.Actors.HideAllActors();
                yield break;
            }

            string characterId = ResolveCharacterId(context);
            if (characterId == null)
                yield break;
            context.Scene.Actors.Remove(characterId);
            if (context.Actors == null)
            {
                Debug.LogError("NovelForge: no IActorPresenter wired — skipping hide.");
                yield break;
            }
            yield return context.Actors.HideActor(characterId);
        }

        // The exact character id wins; a preset name finds the actor standing at its x.
        private string ResolveCharacterId(StoryContext context)
        {
            if (context.Scene.Actors.ContainsKey(_target))
                return _target;
            float? presetX = ActorPlacement.PresetX(_target);
            if (presetX == null)
                return null;
            foreach (var pair in context.Scene.Actors)
            {
                if (Math.Abs(pair.Value.X - presetX.Value) < 0.001f)
                    return pair.Key;
            }
            return null;
        }
    }
}
```

`Runtime/Parsing/ScriptCompiler.cs` LowerSay:

```csharp
                Emit(new SayLineCommand(say.CharacterId, say.Text, say.Emotion, ActorPlacement.ForPosition(say.Position), lineId), say.Source);
```

`UI/DialoguePresenter.cs`: сигнатура ShowLine —
`public IEnumerator ShowLine(string characterId, string text, bool alreadyRead, float voiceSeconds)`;
из тела убрать ветку `if (!string.IsNullOrEmpty(emotion)) yield return ShowActorSprite(...)`
(и параметры emotion/position). Методы `ShowActor`/`HideActor`/`HideAllActors`, `PositionSlot` и
`positionSlots` пока остаются — их сносит Task 5.

Дублёры (компиляция):
- `RecordingDialoguePresenter`: убрать `ActorCalls`, `HideCalls`, `HideAllCount` и три метода актёров;
  `Calls` становится `List<(string characterId, string text, bool alreadyRead)>`, ShowLine новой сигнатуры.
- `OrderRecordingPresenter`: убрать из `IDialoguePresenter` актёрские методы, добавить
  `IActorPresenter` с логами `actor:{CharacterId}:{Emotion}` (ShowActor), `hide:{characterId}`,
  `hide:all`; ShowLine новой сигнатуры.
- `StoryWalker.CountingDialogue`, `ReloadPlayModeTests.Dialogue`, `StartRequestPlayModeTests.Dialogue`:
  ShowLine новой сигнатуры, актёрские методы удалить.

- [ ] **Step 4: Прогнать — зелёные; Commit**

Run: `unity test --mode EditMode` → PASS.

```bash
git add Runtime/ UI/DialoguePresenter.cs Editor/Checks/StoryWalker.cs Tests/
git commit -m "feat: scene actors keyed by character, slim IDialoguePresenter"
```

- [ ] **Step 5: Падающие тесты show/move**

Новый `Tests/Runtime/ActorCommandTests.cs`:

```csharp
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class ActorCommandTests
    {
        private static StoryContext ContextWith(IActorPresenter actors) =>
            new() { Actors = actors, Dialogue = new RecordingDialoguePresenter() };

        private sealed class SlowMovePresenter : IActorPresenter
        {
            public bool Finished;
            public IEnumerator ShowActor(ActorState state) { yield break; }
            public IEnumerator MoveActor(string characterId, ActorState target, float seconds)
            {
                yield return null;   // the tween takes a frame
                Finished = true;
            }
            public void BeginMove(string characterId, ActorState target, float seconds) { }
            public IEnumerator HideActor(string characterId) { yield break; }
            public IEnumerator HideAllActors() { yield break; }
            public void ResetView() { }
        }

        [Test]
        public void Show_ParsesAllFields()
        {
            var command = new ShowActorCommand("mc #happy at 0.35 scale 1.2 z 5");

            Assert.AreEqual("mc", command.CharacterId);
            Assert.AreEqual("happy", command.Emotion);
            Assert.AreEqual(0.35f, command.Placement.X.Value, 0.0001f);
            Assert.AreEqual(1.2f, command.Placement.Scale.Value, 0.0001f);
            Assert.AreEqual(5, command.Placement.Z.Value);
            Assert.IsNull(command.Placement.Y);
        }

        [Test]
        public void Show_ParsesPreset()
        {
            Assert.AreEqual(0.22f, new ShowActorCommand("mc #happy left").Placement.X.Value, 0.0001f);
        }

        [Test]
        public void Show_EmptyArgs_Throws()
        {
            Assert.Throws<ArgumentException>(() => new ShowActorCommand(""));
        }

        [Test]
        public void Show_UpsertsTheSceneAndDelegates()
        {
            var actors = new RecordingActorPresenter();
            var context = ContextWith(actors);

            CoroutineTestUtil.RunToCompletion(new ShowActorCommand("mc #happy at 0.35").Execute(context, new StoryPointer()));

            Assert.AreEqual(0.35f, context.Scene.Actors["mc"].X, 0.0001f);
            Assert.AreEqual("happy", context.Scene.Actors["mc"].Emotion);
            Assert.AreEqual(0.35f, actors.ShowCalls[0].X, 0.0001f);
        }

        [Test]
        public void Show_KeepsTheFieldsItDoesNotMention()
        {
            var context = ContextWith(new RecordingActorPresenter());
            CoroutineTestUtil.RunToCompletion(new ShowActorCommand("mc #happy at 0.3").Execute(context, new StoryPointer()));

            CoroutineTestUtil.RunToCompletion(new ShowActorCommand("mc scale 1.5").Execute(context, new StoryPointer()));

            Assert.AreEqual(0.3f, context.Scene.Actors["mc"].X, 0.0001f);
            Assert.AreEqual(1.5f, context.Scene.Actors["mc"].Scale, 0.0001f);
        }

        [Test]
        public void Move_ParsesPresetSecondsAndNowait()
        {
            var command = new MoveActorCommand("mc to right in 0.8 nowait");

            Assert.AreEqual("mc", command.CharacterId);
            Assert.AreEqual(0.78f, command.Placement.X.Value, 0.0001f);
            Assert.AreEqual(0.8f, command.Seconds, 0.0001f);
            Assert.IsTrue(command.NoWait);
        }

        [Test]
        public void Move_WithoutIn_Throws()
        {
            Assert.Throws<ArgumentException>(() => new MoveActorCommand("mc to right"));
        }

        [Test]
        public void Move_BlocksUntilTheTweenEnds()
        {
            var presenter = new SlowMovePresenter();
            var context = ContextWith(presenter);
            context.Scene.UpsertActor("mc", "happy", null);
            var move = new MoveActorCommand("mc to 0.6 in 0.5");

            IEnumerator run = move.Execute(context, new StoryPointer());
            CoroutineTestUtil.StepToTheFirstSuspension(run);
            Assert.IsFalse(presenter.Finished, "the script waits on the move");
            CoroutineTestUtil.RunToCompletion(run);
            Assert.IsTrue(presenter.Finished);
        }

        [Test]
        public void Move_Nowait_ReturnsAtOnceButSavesTheTarget()
        {
            var presenter = new RecordingActorPresenter();
            var context = ContextWith(presenter);
            context.Scene.UpsertActor("mc", "happy", null);

            CoroutineTestUtil.RunToCompletion(new MoveActorCommand("mc to 0.6 in 5 nowait").Execute(context, new StoryPointer()));

            Assert.AreEqual(1, presenter.BeginMoveCalls.Count);
            Assert.IsEmpty(presenter.MoveCalls);
            Assert.AreEqual(0.6f, context.Scene.Actors["mc"].X, 0.0001f,
                "the target is the saved state at once — a save or rollback lands at the destination");
        }

        [Test]
        public void Move_ActorNotShown_LogsErrorAndDoesNotThrow()
        {
            LogAssert.Expect(LogType.Error, "NovelForge: actor 'mc' is not on screen — 'show' it before 'move'.");
            Assert.DoesNotThrow(() => CoroutineTestUtil.RunToCompletion(
                new MoveActorCommand("mc to 0.5 in 1").Execute(ContextWith(new RecordingActorPresenter()), new StoryPointer())));
        }

        [Test]
        public void Hide_ByCharacterId_RemovesFromSceneAndDelegates()
        {
            var actors = new RecordingActorPresenter();
            var context = ContextWith(actors);
            context.Scene.UpsertActor("mc", "happy", new ActorPlacement { X = 0.3f });

            CoroutineTestUtil.RunToCompletion(new HideActorCommand("mc").Execute(context, new StoryPointer()));

            Assert.IsEmpty(context.Scene.Actors);
            Assert.AreEqual(new[] { "mc" }, actors.HideCalls);
        }

        [Test]
        public void Hide_ByPreset_FindsWhoeverStandsThere()
        {
            var actors = new RecordingActorPresenter();
            var context = ContextWith(actors);
            context.Scene.UpsertActor("mc", "happy", ActorPlacement.ForPosition("left"));

            CoroutineTestUtil.RunToCompletion(new HideActorCommand("left").Execute(context, new StoryPointer()));

            Assert.AreEqual(new[] { "mc" }, actors.HideCalls);
            Assert.IsEmpty(context.Scene.Actors);
        }

        [Test]
        public void Hide_NobodyThere_IsASilentNoOp()
        {
            var actors = new RecordingActorPresenter();
            var context = ContextWith(actors);

            CoroutineTestUtil.RunToCompletion(new HideActorCommand("left").Execute(context, new StoryPointer()));

            Assert.IsEmpty(actors.HideCalls);
        }

        [Test]
        public void SayLine_WithTransformTags_UpsertsAndShows()
        {
            var actors = new RecordingActorPresenter();
            var dialogue = new RecordingDialoguePresenter();
            var context = new StoryContext { Actors = actors, Dialogue = dialogue };
            var line = new SayLineCommand("alice", TestTemplates.Literal("Hi"), "happy",
                new ActorPlacement { X = 0.35f, Scale = 1.2f }, "id1");

            CoroutineTestUtil.RunToCompletion(line.Execute(context, new StoryPointer()));

            Assert.AreEqual(0.35f, context.Scene.Actors["alice"].X, 0.0001f);
            Assert.AreEqual(1.2f, context.Scene.Actors["alice"].Scale, 0.0001f);
            Assert.AreEqual("happy", actors.ShowCalls[0].Emotion);
            Assert.AreEqual(("alice", "Hi", false), dialogue.Calls[0]);
        }

        [Test]
        public void SayLine_PlacementWithoutEmotion_MovesOnlyAnActorOnScreen()
        {
            var actors = new RecordingActorPresenter();
            var context = ContextWith(actors);

            // Not on screen: the tags are ignored, like a lone position word before.
            CoroutineTestUtil.RunToCompletion(new SayLineCommand("alice", TestTemplates.Literal("Hi"), null,
                ActorPlacement.ForPosition("left"), null).Execute(context, new StoryPointer()));
            Assert.IsEmpty(context.Scene.Actors);
            Assert.IsEmpty(actors.ShowCalls);

            // On screen: the line moves it.
            context.Scene.UpsertActor("bob", "happy", null);
            CoroutineTestUtil.RunToCompletion(new SayLineCommand("bob", TestTemplates.Literal("Hi"), null,
                new ActorPlacement { X = 0.4f }, null).Execute(context, new StoryPointer()));
            Assert.AreEqual(0.4f, context.Scene.Actors["bob"].X, 0.0001f);
            Assert.AreEqual(1, actors.ShowCalls.Count);
        }

        [Test]
        public void Registry_CreatesShowAndMove()
        {
            var registry = CommandRegistry.CreateDefault();

            Assert.IsTrue(registry.TryCreate("show", "mc #happy left", out Command show));
            Assert.IsInstanceOf<ShowActorCommand>(show);
            Assert.IsTrue(registry.TryCreate("move", "mc to right in 1", out Command move));
            Assert.IsInstanceOf<MoveActorCommand>(move);
        }
    }
}
```

- [ ] **Step 6: Реализация show/move + регистрация**

`Runtime/Commands/Builtin/ShowActorCommand.cs`:

```csharp
using System;
using System.Collections;
using System.Globalization;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "show mc #happy at 0.35 scale 1.2 z 5" puts or updates an actor without a line. Fields left
    // out keep the actor's current values (the defaults for an actor not yet on screen).
    public class ShowActorCommand : Command
    {
        private readonly string _characterId;
        private readonly string _emotion;
        private readonly ActorPlacement _placement = new();

        public ShowActorCommand(string rawArgs)
        {
            string[] tokens = (rawArgs ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
                throw new ArgumentException("expected a character id (e.g. 'show mc #happy left').");
            _characterId = tokens[0];
            for (int i = 1; i < tokens.Length; i++)
            {
                string token = tokens[i];
                if (token.Length > 1 && token[0] == '#')
                    _emotion = token.Substring(1);
                else if (ActorPlacement.IsPreset(token))
                    _placement.X = ActorPlacement.PresetX(token);
                else if (TryReadValue(tokens, ref i, "at", out float at))
                    _placement.X = at;
                else if (TryReadValue(tokens, ref i, "y", out float y))
                    _placement.Y = y;
                else if (TryReadValue(tokens, ref i, "scale", out float scale))
                    _placement.Scale = scale;
                else if (TryReadValue(tokens, ref i, "z", out float z))
                    _placement.Z = (int)Math.Round(z);
                else
                    throw new ArgumentException($"unexpected '{token}' — want #emotion, left/center/right, or at/y/scale/z with a number.");
            }
        }

        public string CharacterId => _characterId;
        public string Emotion => _emotion;
        internal ActorPlacement Placement => _placement;

        // Shared with 'move': reads "<keyword> <number>" at i, advancing i past the number.
        internal static bool TryReadValue(string[] tokens, ref int i, string keyword, out float value)
        {
            value = 0f;
            if (tokens[i] != keyword)
                return false;
            if (i + 1 >= tokens.Length ||
                !float.TryParse(tokens[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                throw new ArgumentException($"'{keyword}' expects a number after it.");
            i++;
            return true;
        }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            ActorState state = context.Scene.UpsertActor(_characterId, _emotion, _placement);
            if (context.Actors == null)
            {
                Debug.LogError("NovelForge: no IActorPresenter wired — skipping show.");
                yield break;
            }
            yield return context.Actors.ShowActor(state);
        }
    }
}
```

`Runtime/Commands/Builtin/MoveActorCommand.cs`:

```csharp
using System;
using System.Collections;
using System.Globalization;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "move mc to right in 0.8" animates the actor to the target and holds the script until it
    // arrives; "nowait" lets the script go on. The target is written to the scene state at once,
    // so a save or a rollback during the move lands at the destination.
    public class MoveActorCommand : Command
    {
        private readonly string _characterId;
        private readonly ActorPlacement _placement = new();
        private readonly float _seconds;
        private readonly bool _noWait;

        public MoveActorCommand(string rawArgs)
        {
            string[] tokens = (rawArgs ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 3 || tokens[1] != "to")
                throw new ArgumentException("expected 'move <character> to <preset|x> [y <n>] [scale <n>] [z <n>] in <seconds> [nowait]'.");
            _characterId = tokens[0];
            float? seconds = null;
            for (int i = 2; i < tokens.Length; i++)
            {
                string token = tokens[i];
                if (ActorPlacement.IsPreset(token) && _placement.X == null)
                    _placement.X = ActorPlacement.PresetX(token);
                else if (ShowActorCommand.TryReadValue(tokens, ref i, "y", out float y))
                    _placement.Y = y;
                else if (ShowActorCommand.TryReadValue(tokens, ref i, "scale", out float scale))
                    _placement.Scale = scale;
                else if (ShowActorCommand.TryReadValue(tokens, ref i, "z", out float z))
                    _placement.Z = (int)Math.Round(z);
                else if (token == "in" && i + 1 < tokens.Length &&
                         float.TryParse(tokens[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float s))
                {
                    seconds = s;
                    i++;
                }
                else if (token == "nowait")
                    _noWait = true;
                else if (_placement.X == null &&
                         float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float x))
                    _placement.X = x;
                else
                    throw new ArgumentException($"unexpected '{token}' in 'move'.");
            }
            if (_placement.X == null)
                throw new ArgumentException("'move' needs a target after 'to': a preset or a number.");
            if (seconds == null)
                throw new ArgumentException("'move' needs 'in <seconds>'.");
            _seconds = seconds.Value;
        }

        public string CharacterId => _characterId;
        public float Seconds => _seconds;
        public bool NoWait => _noWait;
        internal ActorPlacement Placement => _placement;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (!context.Scene.Actors.TryGetValue(_characterId, out ActorState state) || state == null)
            {
                Debug.LogError($"NovelForge: actor '{_characterId}' is not on screen — 'show' it before 'move'.");
                yield break;
            }
            _placement.ApplyTo(state);
            if (context.Actors == null)
            {
                Debug.LogError("NovelForge: no IActorPresenter wired — skipping move.");
                yield break;
            }
            if (_noWait)
                context.Actors.BeginMove(_characterId, state, _seconds);
            else
                yield return context.Actors.MoveActor(_characterId, state, _seconds);
        }
    }
}
```

`Runtime/Parsing/CommandRegistry.cs`: в `BuiltinNames` добавить `"show", "move"`; в `CreateDefault`
после `hide`:

```csharp
            registry.Register("show", args => new ShowActorCommand(args));
            registry.Register("move", args => new MoveActorCommand(args));
```

- [ ] **Step 7: Прогнать — зелёные; Commit**

Run: `unity test --mode EditMode` → PASS.

```bash
git add Runtime/ Tests/
git commit -m "feat: show and move commands"
```

---

### Task 4: Парсер — теги трансформа в реплике, regex-путь, штампер id, подсветка

**Files:**
- Modify: `Runtime/Parsing/DslGrammar.cs` (+TransformTag, +TrailingTagsStart)
- Modify: `Runtime/Parsing/DslParser.cs` (AnalyzeProse: пары ключ-число; ProseText.Placement)
- Modify: `Runtime/Parsing/Statements.cs` (SayStatement.Position → Placement)
- Modify: `Runtime/Parsing/ScriptCompiler.cs` (LowerSay — say.Placement; ParseDialogueRest)
- Modify: `Editor/Checks/LineIdStamper.cs` (вставка @id перед всеми тегами)
- Modify: `Editor/DslSyntaxHighlighter.cs` (подсветка тегов)
- Tests: `Tests/Runtime/DslParserSmokeTests.cs`, `Tests/Runtime/DslGrammarTests.cs`, `Tests/Runtime/ScriptCompilerCoreTests.cs`, `Tests/Editor/Checks/LineIdStamperTests.cs`

**Interfaces:**
- Consumes: `ActorPlacement` (Task 1).
- Produces:
  - `DslGrammar.TransformTag` (Regex), `DslGrammar.TrailingTagsStart(string) -> int`
  - `SayStatement.Placement` (`ActorPlacement`, null без тегов) — заменяет `Position`
  - `ScriptCompiler.ParseDialogueRest(string) -> (string text, string emotion, ActorPlacement placement, string id)`

- [ ] **Step 1: Падающие тесты**

Дополнить `Tests/Runtime/DslParserSmokeTests.cs` (а существующие проверки `say.Position` перевести на
`say.Placement.X` — `Is.EqualTo("left")` → `Is.EqualTo(0.22f).Within(0.0001f)`, `Is.Null` → `Is.Null` для Placement):

```csharp
        [Test]
        public void Dialogue_TrailingTransformTags_BecomePlacement()
        {
            var say = (SayStatement)Parse("alice: Hi #happy at 0.35 y 0.1 scale 1.2 z 5").Statements[0];

            Assert.That(say.Text.SourceText, Is.EqualTo("Hi"));
            Assert.That(say.Emotion, Is.EqualTo("happy"));
            Assert.That(say.Placement.X, Is.EqualTo(0.35f).Within(0.0001f));
            Assert.That(say.Placement.Y, Is.EqualTo(0.1f).Within(0.0001f));
            Assert.That(say.Placement.Scale, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(say.Placement.Z, Is.EqualTo(5));
        }

        [Test]
        public void Dialogue_PresetBeforePairs_Combines()
        {
            var say = (SayStatement)Parse("alice: Hi left scale 1.2").Statements[0];

            Assert.That(say.Placement.X, Is.EqualTo(0.22f).Within(0.0001f));
            Assert.That(say.Placement.Scale, Is.EqualTo(1.2f).Within(0.0001f));
        }

        [Test]
        public void Dialogue_NoTags_HasNoPlacement()
        {
            Assert.IsNull(((SayStatement)Parse("alice: Hi").Statements[0]).Placement);
        }

        [Test]
        public void Dialogue_TrailingNumberWithoutAKeyword_StaysText()
        {
            var say = (SayStatement)Parse("alice: score 5").Statements[0];

            Assert.That(say.Text.SourceText, Is.EqualTo("score 5"));
            Assert.IsNull(say.Placement);
        }

        [Test]
        public void Dialogue_EscapedTagWord_StaysText()
        {
            var say = (SayStatement)Parse(@"alice: stand \at 5").Statements[0];

            Assert.That(say.Text.SourceText, Is.EqualTo("stand at 5"));
            Assert.IsNull(say.Placement);
        }

        [Test]
        public void Narration_KeepsTransformWordsAsText()
        {
            var say = (SayStatement)Parse("> at 5 scale 2").Statements[0];

            Assert.That(say.Text.SourceText, Is.EqualTo("at 5 scale 2"));
            Assert.IsNull(say.Placement);
        }
```

Дополнить `Tests/Runtime/DslGrammarTests.cs`:

```csharp
        [Test]
        public void TrailingTagsStart_CoversTransformPairsAndPosition()
        {
            Assert.AreEqual(2, DslGrammar.TrailingTagsStart("Hi at 0.5"));
            Assert.AreEqual(2, DslGrammar.TrailingTagsStart("Hi left"));
            Assert.AreEqual(2, DslGrammar.TrailingTagsStart("Hi scale 2 left"));
            Assert.AreEqual(2, DslGrammar.TrailingTagsStart("Hi"));
            Assert.AreEqual("Hi 5".Length, DslGrammar.TrailingTagsStart("Hi 5"));
        }
```

Дополнить `Tests/Runtime/ScriptCompilerCoreTests.cs`:

```csharp
        [Test]
        public void ParseDialogueRest_StripsTransformTags()
        {
            var (text, emotion, placement, id) = ScriptCompiler.ParseDialogueRest("Hi there #happy @l1 at 0.3 scale 2");

            Assert.AreEqual("Hi there", text);
            Assert.AreEqual("happy", emotion);
            Assert.AreEqual("l1", id);
            Assert.AreEqual(0.3f, placement.X.Value, 0.0001f);
            Assert.AreEqual(2f, placement.Scale.Value, 0.0001f);
        }
```

В `Tests/Editor/Checks/LineIdStamperTests.cs` — новый тест (id генерируется как `<label>_<номер>`,
в файле есть тесты с этой схемой):

```csharp
        [Test]
        public void Stamp_PutsTheIdBeforeTheTransformTags()
        {
            string stamped = LineIdStamper.Stamp("label start\nvera: Hi. #neutral at 0.3 scale 1.2\n");

            StringAssert.Contains("vera: Hi. #neutral @start_1 at 0.3 scale 1.2", stamped);
        }
```

- [ ] **Step 2: Прогнать — падают**

Run: `unity test --mode EditMode`
Expected: FAIL.

- [ ] **Step 3: Реализация**

`Runtime/Parsing/DslGrammar.cs`:

```csharp
        // One trailing transform tag: 'at 0.35', 'y 0.1', 'scale 1.2', 'z 5'. Numbers may be negative.
        public static readonly Regex TransformTag = new(@"(?<=^|\s)(at|y|scale|z)\s+(-?\d+(?:\.\d+)?)$", RegexOptions.Compiled);

        // Where the trailing transform tags and the position word begin (the whitespace before them
        // included), or text.Length when there are none: the place an '@id' tag goes.
        public static int TrailingTagsStart(string text)
        {
            int end = text.Length;
            for (;;)
            {
                Match tag = TransformTag.Match(text.Substring(0, end));
                if (!tag.Success)
                {
                    tag = TrailingPosition.Match(text.Substring(0, end));
                    if (!tag.Success)
                        return end;
                }
                end = tag.Index;
                while (end > 0 && char.IsWhiteSpace(text[end - 1]))
                    end--;
            }
        }
```

`Runtime/Parsing/Statements.cs` — SayStatement:

```csharp
    public sealed class SayStatement : Statement
    {
        public string CharacterId { get; }
        public TextTemplate Text { get; }
        public string Emotion { get; }
        // The trailing transform tags (a preset word counts as one), null when the line has none.
        public ActorPlacement Placement { get; }
        public string LineId { get; }

        public SayStatement(string characterId, TextTemplate text, string emotion, ActorPlacement placement, string lineId)
        {
            CharacterId = characterId;
            Text = text;
            Emotion = emotion;
            Placement = placement;
            LineId = lineId;
        }
    }
```

`Runtime/Parsing/DslParser.cs`: `ProseText.Position` → `public ActorPlacement Placement;`. В
`AnalyzeProse` добавить ветку пары до проверки идентификатора и переписать ветку позиции
(`using System.Globalization;` добавить, если нет):

```csharp
                // A transform pair '<at|y|scale|z> <number>', consumed from the end; the rightmost
                // tag for a field wins, an earlier duplicate stays text.
                if (allowPosition && token.Kind == TokenKind.Number && last >= 1
                    && result.TextTokens[last - 1].Kind == TokenKind.Identifier && !result.TextTokens[last - 1].Escaped)
                {
                    string keyword = result.TextTokens[last - 1].Text;
                    if (keyword == "at" || keyword == "y" || keyword == "scale" || keyword == "z")
                    {
                        float value = float.Parse(token.Text, NumberStyles.Float, CultureInfo.InvariantCulture);
                        result.Placement ??= new ActorPlacement();
                        bool consumed = true;
                        switch (keyword)
                        {
                            case "at" when result.Placement.X == null: result.Placement.X = value; break;
                            case "y" when result.Placement.Y == null: result.Placement.Y = value; break;
                            case "scale" when result.Placement.Scale == null: result.Placement.Scale = value; break;
                            case "z" when result.Placement.Z == null: result.Placement.Z = (int)Math.Round(value); break;
                            default: consumed = false; break;
                        }
                        if (!consumed)
                            break;
                        result.TextTokens.RemoveRange(last - 1, 2);
                        continue;
                    }
                }
```

а ветка пресета:

```csharp
                if (allowPosition && IsPosition(text) && (result.Placement == null || result.Placement.X == null))
                {
                    result.Placement ??= new ActorPlacement();
                    result.Placement.X = ActorPlacement.PresetX(text);
                    result.TextTokens.RemoveAt(last);
                    continue;
                }
```

(`IsPosition` — если больше нигде в файле не используется, удалить; grep перед удалением.)

`ParseDialogue`/`ParseNarration` передают `prose.Placement` в SayStatement (у narration — null).

`Runtime/Parsing/ScriptCompiler.cs`: LowerSay — `ActorPlacement.ForPosition(say.Position)` меняем на
`say.Placement`. `ParseDialogueRest` — новая сигнатура и разбор (вместо блока TrailingPosition):

```csharp
        internal static (string text, string emotion, ActorPlacement placement, string id) ParseDialogueRest(string rest)
        {
            string emotion = null;
            string id = null;
            string text = rest;

            var emotionMatch = DslGrammar.EmotionTag.Match(text);
            if (emotionMatch.Success)
            {
                emotion = emotionMatch.Groups[1].Value;
                text = text.Remove(emotionMatch.Index, emotionMatch.Length).TrimEnd();
            }

            var idMatch = DslGrammar.IdTag.Match(text);
            if (idMatch.Success)
            {
                id = idMatch.Groups[1].Value;
                text = text.Remove(idMatch.Index, idMatch.Length).TrimEnd();
            }

            // Known limitation, as with the position word: a line that legitimately ends in
            // 'at/y/scale/z <number>' is read as a tag — escape it ('\at') or rephrase.
            var placement = new ActorPlacement();
            for (;;)
            {
                Match tag = DslGrammar.TransformTag.Match(text);
                if (tag.Success)
                {
                    string field = tag.Groups[1].Value;
                    bool taken = field == "at" && placement.X != null
                              || field == "y" && placement.Y != null
                              || field == "scale" && placement.Scale != null
                              || field == "z" && placement.Z != null;
                    if (taken)
                        break;
                    float value = float.Parse(tag.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
                    switch (field)
                    {
                        case "at": placement.X = value; break;
                        case "y": placement.Y = value; break;
                        case "scale": placement.Scale = value; break;
                        case "z": placement.Z = (int)Math.Round(value); break;
                    }
                    text = text.Remove(tag.Index).TrimEnd();
                    continue;
                }
                Match position = DslGrammar.TrailingPosition.Match(text);
                if (position.Success)
                {
                    placement.X ??= ActorPlacement.PresetX(position.Groups[1].Value);
                    text = text.Remove(position.Index).TrimEnd();
                    continue;
                }
                break;
            }
            return (text.Trim(), emotion, placement.IsEmpty ? null : placement, id);
        }
```

(Убедиться, что в ScriptCompiler.cs есть `using System.Globalization;` — он там уже есть для TryParseLiteral.)

`Editor/Checks/LineIdStamper.cs` — блок позиции в `WithTag`:

```csharp
            if (!DslLinePatterns.NarrationLine.IsMatch(text))
            {
                int tags = DslGrammar.TrailingTagsStart(body);
                if (tags < body.Length)
                    return body.Insert(tags, tag) + lineEnd;
            }
            return body + tag + lineEnd;
```

`Editor/DslSyntaxHighlighter.cs` — в `AddProseSpans` заменить блок `allowPosition`:

```csharp
            if (allowPosition)
            {
                int end = text.Length;
                for (;;)
                {
                    Match tag = DslGrammar.TransformTag.Match(text.Substring(0, end));
                    if (!tag.Success)
                        break;
                    spans.Add((offset + tag.Index, tag.Length, KeywordColor));
                    end = tag.Index;
                }
                var posMatch = DslGrammar.TrailingPosition.Match(text.Substring(0, end));
                if (posMatch.Success)
                    spans.Add((offset + posMatch.Index, posMatch.Length, KeywordColor));
            }
```

(добавить `using System.Text.RegularExpressions;`, если нет).

- [ ] **Step 4: Прогнать — зелёные; Commit**

Run: `unity test --mode EditMode` → PASS (следим за `ScriptCompilerCoreTests.Narration_KeepsHashWordsAndTrailingPositionWordsAsText`
и `ScriptDraftExporterTests.Dialogue_AnEscapedTrailingPosition_StaysInTheText` — должны остаться зелёными).

```bash
git add Runtime/Parsing/ Editor/Checks/LineIdStamper.cs Editor/DslSyntaxHighlighter.cs Tests/
git commit -m "feat: transform tags in dialogue lines"
```

---

### Task 5: Сцена — StageFitter/StageBuilder/DialogueBuilder/NovelRunner/DialoguePresenter

**Files:**
- Modify: `UI/Layout/StageFitter.cs` — слоты уходят, пуш ActorLayout
- Modify: `Editor/Scene/StageBuilder.cs` — корень Actors + ActorPresenter, Result.Actors
- Modify: `Editor/Scene/DialogueBuilder.cs` — без positionSlots
- Modify: `Editor/Scene/NovelSceneBuilder.cs` — runner.actors
- Modify: `UI/NovelRunner.cs` — поле actors, wiring, ShareFadeTime, ResetStage
- Modify: `UI/DialoguePresenter.cs` — снос актёрской половины (PositionSlot, positionSlots, ShowActor/HideActor/HideAllActors/ShowActorSprite/TryFindSlot/CenterPosition)
- Tests: `Tests/PlayMode/StageFitterTests.cs`, `Tests/UI/DialoguePresenterTests.cs`, `Tests/UI/NovelRunnerReadingTests.cs`, `Tests/Editor/Scene/NovelSceneBuilderTests.cs`, `Tests/PlayMode/FlowFixture.cs`, `Tests/PlayMode/RollbackPlayModeTests.cs`, `Tests/PlayMode/SaveLoadPlayModeTests.cs`

**Interfaces:**
- Consumes: `ActorPresenter.ApplyLayout(ActorLayout)` (Task 2), `IActorPresenter` в `StoryContext` (Task 3).
- Produces:
  - `StageFitter.Configure(Camera camera, SpriteRenderer[] covers, ActorPresenter actors, float referenceHeightUnits = 10.8f, float backgroundWidthUnits = 19.2f)`
  - `NovelRunner.actors` (`internal ActorPresenter`), `StageBuilder.Result.Actors` (`ActorPresenter`)

- [ ] **Step 1: Падающий тест StageFitter**

`Tests/PlayMode/StageFitterTests.cs`: сетап и тесты слотов (`_left`, `new[] { 0.22f }`) уходят —
слотов больше нет. В `SetUp` вместо `_left` создаём презентер:

```csharp
        private ActorPresenter _actors;
        private Transform _actorsRoot;

        // в SetUp, до Configure:
        _actorsRoot = new GameObject("Actors").transform;
        _actorsRoot.SetParent(_root.transform);
        _actors = _root.AddComponent<ActorPresenter>();
        _actors.library = Library();   // один персонаж 'alice' с позой 'happy', по образцу Task 2
        _actors.actorsRoot = _actorsRoot;

        _fitter.Configure(_camera, new[] { _cg }, _actors, 10.8f, 25.6f);
```

(Внимание: PlayMode-ассембли не ссылается на NovelForge.Runtime.Tests — `CoroutineTestUtil` и
`FakeDeltaTimeSource` здесь недоступны. `ShowActor` качаем вручную: трансформ применяется до первого
yield фейда, поэтому достаточно `var e = _actors.ShowActor(state); while (e.MoveNext()) { }` —
альфа при этом не докручивается, и это нормально: мы проверяем позиции.)

Новый тест (заменяет `RefitFollowsAspectChange` и другие слот-тесты):

```csharp
        [UnityTest]
        public IEnumerator Refit_PushesTheLayoutIntoTheActorPresenter()
        {
            _camera.aspect = 16f / 9;
            var show = _actors.ShowActor(new ActorState { CharacterId = "alice", Emotion = "happy", X = 0.25f });
            while (show.MoveNext()) { }
            _fitter.Refit();

            float visibleHeight = 2f * _camera.orthographicSize;
            float visibleWidth = visibleHeight * _camera.aspect;
            Transform view = _actorsRoot.Find("alice");
            Assert.That(view.position.x, Is.EqualTo(-visibleWidth / 2f + 0.25f * visibleWidth).Within(1e-3f));
            Assert.That(view.position.y, Is.EqualTo(-_camera.orthographicSize).Within(1e-3f));
            Assert.That(view.localScale.x, Is.EqualTo(visibleHeight / 10.8f).Within(1e-3f));

            // An aspect change re-places the actor in the same fraction.
            _camera.aspect = 4f / 3;
            _fitter.Refit();
            visibleHeight = 2f * _camera.orthographicSize;
            visibleWidth = visibleHeight * _camera.aspect;
            Assert.That(view.position.x, Is.EqualTo(-visibleWidth / 2f + 0.25f * visibleWidth).Within(1e-3f));
            _camera.ResetAspect();
            yield return null;
        }
```

(`Library()` — хелпер в этом файле по образцу `ActorPresenterTests.Library()` из Task 2, но спрайты и
SO паркуются в `_root`-ветку или уничтожаются в TearDown. Тесты cover-скейлинга фона/CG остаются —
в их `Configure`-вызовах слот-аргументы заменяются на `_actors`.)

- [ ] **Step 2: Реализация сцены**

`UI/Layout/StageFitter.cs`: убрать `actorSlots`/`actorFractions`; добавить
`[SerializeField] internal ActorPresenter actors;` (`using NovelForge.Runtime;` уже нужен namespace —
проверить и добавить). `Configure`:

```csharp
        public void Configure(Camera camera, SpriteRenderer[] covers, ActorPresenter actors,
            float referenceHeightUnits = 10.8f, float backgroundWidthUnits = 19.2f)
        {
            stageCamera = camera;
            coverRenderers = covers ?? new SpriteRenderer[0];
            this.actors = actors;
            this.referenceHeightUnits = referenceHeightUnits;
            this.backgroundWidthUnits = backgroundWidthUnits;
            _lastAspect = float.NaN;
        }
```

В `Refit` вместо цикла по слотам:

```csharp
            if (actors != null)
            {
                actors.ApplyLayout(new ActorLayout
                {
                    LeftEdge = center.x - visibleWidth / 2f,
                    FloorY = center.y - ortho,
                    VisibleWidth = visibleWidth,
                    VisibleHeight = visibleHeight,
                    BaseScale = visibleHeight / referenceHeightUnits,
                });
            }
```

`Editor/Scene/StageBuilder.cs`: удалить `Positions`/`Fractions`; `Result.Actors` — `ActorPresenter`;
блок слотов заменить на:

```csharp
            var actorsRoot = new GameObject("Actors").transform;
            actorsRoot.SetParent(stage.transform);
            var actors = stage.AddComponent<ActorPresenter>();
            actors.library = setup.characters;
            actors.actorsRoot = actorsRoot;
```

в wiring фиттера: `fitter.actors = actors;` (строки `actorSlots`/`actorFractions` удалить).
Result: `return new Result { Camera = camera, Backgrounds = backgrounds, Actors = actors, Audio = audio, Effects = effects };`

`Editor/Scene/DialogueBuilder.cs`: удалить присвоение `dialogue.positionSlots` (3 строки).

`Editor/Scene/NovelSceneBuilder.cs` после `runner.backgrounds = stage.Backgrounds;`:

```csharp
            runner.actors = stage.Actors;
```

`UI/NovelRunner.cs`:
- поле после `dialogue`: `[SerializeField] internal ActorPresenter actors;`
- в `Context = new StoryContext { ... }` после `Dialogue = dialogue,`:
  `Actors = actors != null ? actors : null,` (та же оговорка про fake null, что у effects)
- `ResetStage`: `if (actors != null) actors.ResetView();`
- `ShareFadeTime`: цикл по `dialogue.positionSlots` заменить на `if (actors != null) actors.TimeSource = _fadeTime;`

`UI/DialoguePresenter.cs`: снести `PositionSlot`, `positionSlots`, `CenterPosition`, `ShowActor`,
`HideActor`, `HideAllActors`, `ShowActorSprite`, `TryFindSlot`; `ResetView` — только dialogueBox.

- [ ] **Step 3: Починить компиляцию тестов**

- `Tests/UI/DialoguePresenterTests.cs`: удалить тесты актёров (всё, что зовёт `ShowActor`/`HideActor`/
  `HideAllActors`/`positionSlots`) — их покрывает `ActorPresenterTests`; вызовы `ShowLine` — новая сигнатура.
- `Tests/UI/NovelRunnerReadingTests.cs`: вместо `positionSlots` — подключить ActorPresenter:

```csharp
            var actorsRoot = new GameObject("Actors").transform;
            actorsRoot.SetParent(runner.transform);
            var actors = runner.gameObject.AddComponent<ActorPresenter>();
            actors.library = characters;   // та же библиотека, что у dialogue.library в этом тесте
            actors.actorsRoot = actorsRoot;
            runner.actors = actors;
```

  Тест про `TimeSource` (:85) теперь: после `Prepare` показать актёра через
  `context.Scene.UpsertActor` + `actors.ShowActor(...)` и проверить
  `actorsRoot.Find("<id>").GetComponent<ActorView>().TimeSource` — `Is.SameAs(shared)`.
- `Tests/Editor/Scene/NovelSceneBuilderTests.cs:264`: заменить на
  `Assert.IsNotNull(runner.actors, "the runner gets the actor presenter");`
- `Tests/PlayMode/FlowFixture.cs`: удалить строку `dialogue.positionSlots = ...` (:115).
- `Tests/PlayMode/RollbackPlayModeTests.cs` и `SaveLoadPlayModeTests.cs`: вместо `_actor` + `positionSlots`:

```csharp
            var actorsRoot = Track(new GameObject("Actors")).transform;
            actorsRoot.SetParent(root.transform);
            _actors = root.AddComponent<ActorPresenter>();
            _actors.library = characters;
            _actors.actorsRoot = actorsRoot;
            _actors.ApplyLayout(new ActorLayout { LeftEdge = -8f, FloorY = 0f, VisibleWidth = 16f, VisibleHeight = 9f, BaseScale = 1f });
            // ...
            _runner.actors = _actors;
```

  Обращения к `_actor.spriteRenderer` — через `actorsRoot.Find("Alice").GetComponent<ActorView>().spriteRenderer`.
- `Tests/PlayMode/ScreenEffectsPlayModeTests.cs`, `Tests/UI/ScreenEffectsPresenterTests.cs`: вызовы
  `Configure` арности 3-4 совместимы (третий аргумент был `slots`, теперь `actors` — передать `null`).

- [ ] **Step 4: Прогнать EditMode и PlayMode — зелёные; Commit**

Run: `unity test --mode EditMode`, затем `unity test --mode PlayMode` → PASS.

```bash
git add UI/ Editor/Scene/ Tests/
git commit -m "feat: stage actors driven by ActorPresenter, slots removed"
```

---

### Task 6: Формат сохранений v4 — миграция слотов в трансформы

**Files:**
- Modify: `Runtime/SaveLoad/JsonSaveStorage.cs` (CurrentSchemaVersion 4, MigrateFromV3, цепочка v2→v3→v4)
- Tests: `Tests/Runtime/SaveLoad/SaveV4MigrationTests.cs` (новый), `Tests/Runtime/SaveLoad/SaveV3MigrationTests.cs` (ожидания версии)

**Interfaces:**
- Consumes: `ActorState` с полями трансформа (Task 1), `ActorPlacement.PresetX` (Task 1).
- Produces: `JsonSaveStorage.CurrentSchemaVersion == 4`; сейвы v2 и v3 загружаются.

- [ ] **Step 1: Падающие тесты**

`Tests/Runtime/SaveLoad/SaveV4MigrationTests.cs`:

```csharp
using System.IO;
using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class SaveV4MigrationTests
    {
        private string _directory;
        private JsonSaveStorage _storage;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "NovelForgeV4Tests-" + TestContext.CurrentContext.Test.ID);
            _storage = new JsonSaveStorage(_directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, true);
        }

        [Test]
        public void Load_V3Save_ActorsBecomeCharacterKeyedWithTransforms()
        {
            File.WriteAllText(Path.Combine(_directory, "slot1.json"),
                "{\"SchemaVersion\":3,\"ScriptId\":\"story\",\"Position\":{\"Label\":null,\"Offset\":0}," +
                "\"Scene\":{\"Actors\":{" +
                "\"left\":{\"CharacterId\":\"alice\",\"Emotion\":\"happy\"}," +
                "\"\":{\"CharacterId\":\"bob\",\"Emotion\":\"sad\"}" +
                "}}}");

            SaveLoadResult result = _storage.Load("slot1");

            Assert.AreEqual(SaveLoadStatus.Success, result.Status);
            Assert.AreEqual(JsonSaveStorage.CurrentSchemaVersion, result.Data.SchemaVersion);
            Assert.AreEqual(2, result.Data.Scene.Actors.Count);
            Assert.AreEqual(0.22f, result.Data.Scene.Actors["alice"].X, 0.0001f);
            Assert.AreEqual(0f, result.Data.Scene.Actors["alice"].Y, 0.0001f);
            Assert.AreEqual(1f, result.Data.Scene.Actors["alice"].Scale, 0.0001f);
            Assert.AreEqual(0, result.Data.Scene.Actors["alice"].Z);
            Assert.AreEqual(0.5f, result.Data.Scene.Actors["bob"].X, 0.0001f,
                "the position-less actor defaults to centre");
        }

        [Test]
        public void Load_V3Save_SameCharacterInTwoSlots_KeepsTheLater()
        {
            File.WriteAllText(Path.Combine(_directory, "slot1.json"),
                "{\"SchemaVersion\":3,\"ScriptId\":\"story\",\"Position\":{\"Label\":null,\"Offset\":0}," +
                "\"Scene\":{\"Actors\":{" +
                "\"left\":{\"CharacterId\":\"alice\",\"Emotion\":\"happy\"}," +
                "\"right\":{\"CharacterId\":\"alice\",\"Emotion\":\"sad\"}" +
                "}}}");

            SaveLoadResult result = _storage.Load("slot1");

            Assert.AreEqual(SaveLoadStatus.Success, result.Status);
            Assert.AreEqual(1, result.Data.Scene.Actors.Count,
                "a character cannot stand in two places in v4");
            Assert.AreEqual(0.78f, result.Data.Scene.Actors["alice"].X, 0.0001f);
        }

        [Test]
        public void Load_V2Save_MigratesThroughToV4()
        {
            File.WriteAllText(Path.Combine(_directory, "slot1.json"),
                "{\"SchemaVersion\":2,\"ScriptId\":\"story\",\"Position\":{\"Label\":null,\"Offset\":0}," +
                "\"CallStack\":[]," +
                "\"Scene\":{\"Actors\":{\"right\":{\"CharacterId\":\"alice\",\"Emotion\":null}}}}");

            SaveLoadResult result = _storage.Load("slot1");

            Assert.AreEqual(SaveLoadStatus.Success, result.Status);
            Assert.AreEqual(JsonSaveStorage.CurrentSchemaVersion, result.Data.SchemaVersion);
            Assert.AreEqual(0.78f, result.Data.Scene.Actors["alice"].X, 0.0001f);
        }
    }
}
```

В `SaveV3MigrationTests.cs`: ожидания `Is.EqualTo(3)` версии — на `JsonSaveStorage.CurrentSchemaVersion`
(сейвы v2 теперь мигрируют до v4; сама проверка миграции кадров стека не меняется).

- [ ] **Step 2: Прогнать — падают**

Run: `unity test --mode EditMode`
Expected: FAIL — версия 4 отвергается как несовместимая.

- [ ] **Step 3: Реализация**

`Runtime/SaveLoad/JsonSaveStorage.cs`:

```csharp
        public const int CurrentSchemaVersion = 4;
```

Цепочка в `Load` (вместо одного `if (schemaVersion == 2)`):

```csharp
                int schemaVersion = root.Value<int?>("SchemaVersion") ?? 0;
                if (schemaVersion == 2)
                {
                    MigrateFromV2(root);
                    schemaVersion = 3;
                }
                if (schemaVersion == 3)
                {
                    MigrateFromV3(root);
                    schemaVersion = CurrentSchemaVersion;
                }
```

В `MigrateFromV2` последняя строка: `root["SchemaVersion"] = 3;` (было CurrentSchemaVersion).

Новая миграция:

```csharp
        // v3 keyed actors by the slot they stood in and stored no transform. v4 keys them by the
        // character id (a character in two slots keeps the later entry) and fills the transform
        // with the slot's x and the defaults.
        private static void MigrateFromV3(JObject root)
        {
            if (root["Scene"]?["Actors"] is JObject actors)
            {
                var moved = new JObject();
                foreach (var property in actors.Properties())
                {
                    if (property.Value is not JObject actor)
                        continue;
                    string characterId = actor.Value<string>("CharacterId");
                    if (string.IsNullOrEmpty(characterId))
                        continue;
                    actor["X"] = ActorPlacement.PresetX(property.Name) ?? ActorPlacement.CenterX;
                    actor["Y"] = 0f;
                    actor["Scale"] = 1f;
                    actor["Z"] = 0;
                    moved[characterId] = actor;
                }
                root["Scene"]["Actors"] = moved;
            }
            root["SchemaVersion"] = CurrentSchemaVersion;
        }
```

- [ ] **Step 4: Прогнать — зелёные; Commit**

Run: `unity test --mode EditMode` → PASS (включая `SaveLoadRoundTripTests`, `JsonSaveStorageTests`).

```bash
git add Runtime/SaveLoad/ Tests/Runtime/SaveLoad/
git commit -m "feat: save schema v4 migrates actor slots to transforms"
```

---

### Task 7: Проверки редактора — show/move, OffStage, эмоции show

**Files:**
- Modify: `Editor/Checks/ScriptIssue.cs` (+ScriptIssueKind.OffStage)
- Modify: `Editor/Checks/ScriptLineChecks.cs` (проверка персонажа в show/move + x вне 0..1)
- Modify: `Editor/CharacterUsageValidator.cs` (эмоции из show)
- Tests: `Tests/Editor/Checks/ScriptLineChecksTests.cs`, `Tests/Editor/CharacterUsageValidatorTests.cs`

**Interfaces:**
- Consumes: `ShowActorCommand.CharacterId/Emotion` (Task 3), `ScriptCompiler.ParseDialogueRest(...).placement` (Task 4), `ActorPlacement.PresetX` (Task 1).
- Produces: `ScriptIssueKind.OffStage`.

- [ ] **Step 1: Падающие тесты**

В `Tests/Editor/Checks/ScriptLineChecksTests.cs` (хелперы `Find(source)` и
`Where(issues, kind)` уже есть в файле):

```csharp
        [Test]
        public void Show_UnknownCharacter_IsMissingContent() =>
            Assert.That(Where(Find("show bob #happy"), ScriptIssueKind.MissingContent),
                Is.EqualTo(new[] { "line 1: show 'bob'" }));

        [Test]
        public void Move_UnknownCharacter_IsMissingContent() =>
            Assert.That(Where(Find("move bob to left in 1"), ScriptIssueKind.MissingContent),
                Is.EqualTo(new[] { "line 1: move 'bob'" }));

        [Test]
        public void Dialogue_AtOutsideTheStage_IsOffStage() =>
            Assert.That(Where(Find("vera: Hi #neutral at 1.4"), ScriptIssueKind.OffStage),
                Has.Length.EqualTo(1));

        [Test]
        public void Move_ToNegativeX_IsOffStage() =>
            Assert.That(Where(Find("vera: Hi #neutral\nmove vera to -0.2 in 1"), ScriptIssueKind.OffStage),
                Has.Length.EqualTo(1));

        [Test]
        public void Dialogue_AtInsideRange_NoIssue() =>
            Assert.That(Where(Find("vera: Hi #neutral at 0.3"), ScriptIssueKind.OffStage), Is.Empty);
```

(В фикстуре файла персонаж `vera` уже есть с позами `neutral`/`sad`; `bob` отсутствует.)

В `Tests/Editor/CharacterUsageValidatorTests.cs` (хелперы `CreateCharacter(id, poses)` и
`CreateScript(commands)` уже есть в файле):

```csharp
        [Test]
        public void Validate_EmotionUsedOnlyByShow_AppearsInNeitherList()
        {
            var character = CreateCharacter("alice", ("happy", CreateSprite()));
            var script = CreateScript(new ShowActorCommand("alice #happy"));

            CharacterUsageValidator.Result result = CharacterUsageValidator.Validate(character, new[] { script });

            Assert.IsEmpty(result.UsedButNotDefined);
            Assert.IsEmpty(result.DefinedButUnused);
        }
```

- [ ] **Step 2: Прогнать — падают**

Run: `unity test --mode EditMode` → FAIL.

- [ ] **Step 3: Реализация**

`Editor/Checks/ScriptIssue.cs` — в конец enum:

```csharp
        // A transform tag puts an actor beyond the visible width (x outside 0..1). Legal — walking
        // off stage needs it — but worth a note.
        OffStage,
```

`Editor/Checks/ScriptLineChecks.cs`. В `CheckContent` сразу после раннего выхода для `>`/`"`:

```csharp
            CheckStageX(number, text, issues, file);
```

Замена `id` для show/move и новые ветки switch:

```csharp
            string contentId = word is "show" or "move" ? FirstToken(id) : id;
            bool? found = word switch
            {
                "bg" when backgrounds != null => id.Length > 0 && backgrounds.TryGetBackgroundSprite(id, out _),
                "cg" when backgrounds != null => id == "hide" || (id.Length > 0 && backgrounds.TryGetCgSprite(id, out _)),
                "music" when audio != null => id == "stop" || (id.Length > 0 && audio.TryGetMusicClip(id, out _)),
                "sfx" when audio != null => id.Length > 0 && audio.TryGetSfxClip(id, out _),
                "voice" when audio != null => id.Length > 0 && audio.TryGetVoiceClip(id, out _),
                "show" or "move" when characters != null => contentId.Length > 0 && characters.TryGetCharacter(contentId, out _),
                _ => null,
            };
            if (found == false)
            {
                issues.Add(new ScriptIssue(number, ScriptIssueKind.MissingContent, $"{word} '{contentId}'", file));
                return;
            }
```

Новые члены класса:

```csharp
        private static string FirstToken(string args)
        {
            int space = args.IndexOf(' ');
            return space < 0 ? args : args.Substring(0, space);
        }

        // The x an 'at'/'to' tag asks for, when it leaves the stage: legal (walking off stage), but a note.
        private static void CheckStageX(int number, string text, List<ScriptIssue> issues, string file)
        {
            float? x = null;
            int space = text.IndexOf(' ');
            string word = space < 0 ? text : text.Substring(0, space);
            string rest = space < 0 ? string.Empty : text.Substring(space + 1).Trim();

            Match dialogue = DslLinePatterns.DialogueLine.Match(text);
            if (dialogue.Success)
                x = ScriptCompiler.ParseDialogueRest(dialogue.Groups[2].Value).placement?.X;
            else if (word == "show")
                x = TrailingPlacementX(rest);
            else if (word == "move")
            {
                Match to = Regex.Match(rest, @"\bto\s+(-?\d+(?:\.\d+)?)");
                if (to.Success)
                    x = float.Parse(to.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            if (x is < 0f or > 1f)
                issues.Add(new ScriptIssue(number, ScriptIssueKind.OffStage,
                    $"x {xTagText} is outside the stage width 0..1", file));
        }

        // The x of a 'show' line's trailing tags: the last 'at <n>' or preset in the trailing run.
        private static float? TrailingPlacementX(string args)
        {
            string rest = FirstToken(args).Length == args.Length ? string.Empty : args.Substring(FirstToken(args).Length).Trim();
            float? x = null;
            for (;;)
            {
                Match tag = DslGrammar.TransformTag.Match(rest);
                if (tag.Success)
                {
                    if (tag.Groups[1].Value == "at" && x == null)
                        x = float.Parse(tag.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
                    rest = rest.Remove(tag.Index).TrimEnd();
                    continue;
                }
                Match preset = DslGrammar.TrailingPosition.Match(rest);
                if (preset.Success)
                {
                    x ??= ActorPlacement.PresetX(preset.Groups[1].Value);
                    rest = rest.Remove(preset.Index).TrimEnd();
                    continue;
                }
                return x;
            }
        }
```

(Импорты `System.Globalization` / `System.Text.RegularExpressions` добавить, если их нет; `xTagText` —
`x.Value.ToString(CultureInfo.InvariantCulture)`.) Если где-то в Editor есть switch по `ScriptIssueKind`
без default — добавить ветку (grep `ScriptIssueKind.` перед правкой).

`Editor/CharacterUsageValidator.cs` — в цикле по командам:

```csharp
                    if (command is SayLineCommand say && say.CharacterId == character.Id && say.Emotion != null)
                        usedEmotions.Add(say.Emotion);
                    else if (command is ShowActorCommand show && show.CharacterId == character.Id && show.Emotion != null)
                        usedEmotions.Add(show.Emotion);
```

- [ ] **Step 4: Прогнать — зелёные; Commit**

Run: `unity test --mode EditMode` → PASS.

```bash
git add Editor/ Tests/Editor/
git commit -m "feat: script checks for show/move and off-stage x"
```

---

### Task 8: PlayMode live-тест — постановка, move, rollback на живой сцене

**Files:**
- Test: `Tests/PlayMode/ActorTransformPlayModeTests.cs` (новый)

**Interfaces:**
- Consumes: всё выше; фикстура по образцу `RollbackPlayModeTests` (Task 5 обновил её под ActorPresenter).

- [ ] **Step 1: Тест**

```csharp
using System;
using System.Collections;
using System.Collections.Generic;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NovelForge.PlayMode.Tests
{
    // A hand-wired scene (no StageFitter: the layout is pushed by hand) plays a story with actor
    // transforms through real frames: a line's 'at', a blocking 'move', a background 'nowait' move
    // and a rollback that puts the actor back.
    public class ActorTransformPlayModeTests
    {
        private class ManualAdvance : IAdvanceInputSource
        {
            public bool Pending;
            public bool ConsumeAdvanceRequest()
            {
                if (!Pending) return false;
                Pending = false;
                return true;
            }
        }

        private readonly List<Object> _spawned = new();
        private NovelRunner _runner;
        private ManualAdvance _advance;
        private DialogueBoxView _dialogueBox;
        private ActorPresenter _actors;
        private Transform _actorsRoot;
        private NovelScriptAsset _script;

        [SetUp]
        public void SetUp()
        {
            var alice = ScriptableObject.CreateInstance<CharacterDefinition>();
            alice.id = "Alice";
            alice.displayName = "Alice";
            alice.poses = new[] { new CharacterDefinition.Pose { emotion = "happy", sprite = CreateSprite() } };
            var characters = ScriptableObject.CreateInstance<CharacterLibrary>();
            characters.characters = new[] { alice };
            _spawned.AddRange(new Object[] { alice, characters });

            GameObject root = Track(new GameObject("ActorTransformPlayModeScene"));

            _dialogueBox = root.AddComponent<DialogueBoxView>();
            _dialogueBox.nameText = Track(new GameObject("Name")).AddComponent<TextMeshProUGUI>();
            _dialogueBox.bodyText = Track(new GameObject("Body")).AddComponent<TextMeshProUGUI>();
            _dialogueBox.secondsPerCharacter = 0f;
            _advance = new ManualAdvance();
            _dialogueBox.AdvanceInput = _advance;

            var dialogue = root.AddComponent<DialoguePresenter>();
            dialogue.library = characters;
            dialogue.dialogueBox = _dialogueBox;

            _actorsRoot = Track(new GameObject("Actors")).transform;
            _actorsRoot.SetParent(root.transform);
            _actors = root.AddComponent<ActorPresenter>();
            _actors.library = characters;
            _actors.actorsRoot = _actorsRoot;
            // Left edge -8, width 16: x 0.25 -> -4, x 0.75 -> 4.
            _actors.ApplyLayout(new ActorLayout { LeftEdge = -8f, FloorY = 0f, VisibleWidth = 16f, VisibleHeight = 9f, BaseScale = 1f });

            _runner = root.AddComponent<NovelRunner>();
            _runner.dialogue = dialogue;
            _runner.actors = _actors;
            PlayModeStorages.UseMemory(_runner);
            _script = ScriptableObject.CreateInstance<NovelScriptAsset>();
            _script.name = "transforms";
            _spawned.Add(_script);
            _runner.script = _script;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object obj in _spawned)
                if (obj != null)
                    Object.Destroy(obj);
            _spawned.Clear();
        }

        private float AliceX => _actorsRoot.Find("Alice").position.x;

        private T Track<T>(T obj) where T : Object
        {
            _spawned.Add(obj);
            return obj;
        }

        private Sprite CreateSprite()
        {
            var texture = Track(new Texture2D(4, 4));
            return Track(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero));
        }

        private static IEnumerator WaitUntilOrTimeout(Func<bool> condition, float timeoutSeconds = 5f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator LineTagsAndMove_PlaceTheActor_RollbackRestores()
        {
            _script.Source =
                "label start\n" +
                "Alice: Hi #happy at 0.25 @one\n" +
                "move Alice to 0.75 in 0.2\n" +
                "Alice: There @two\n" +
                "end good\n";
            _runner.Play();

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Hi");
            Assert.AreEqual("Hi", _dialogueBox.bodyText.text, "the first line");
            Assert.AreEqual(-4f, AliceX, 0.05f, "the 'at' tag placed Alice");

            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "There");
            Assert.AreEqual(4f, AliceX, 0.05f, "the blocking move finished before the next line");

            Assert.IsTrue(_runner.Rollback(), "the rollback moves the story");
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Hi");
            Assert.AreEqual(-4f, AliceX, 0.05f, "the rollback put Alice back");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator MoveNowait_DoesNotHoldTheScript()
        {
            _script.Source =
                "label start\n" +
                "Alice: Hi #happy at 0.25 @one\n" +
                "move Alice to 0.75 in 5 nowait\n" +
                "Alice: There @two\n" +
                "end good\n";
            _runner.Play();

            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "Hi");
            _advance.Pending = true;
            yield return WaitUntilOrTimeout(() => _dialogueBox.bodyText.text == "There");

            Assert.Less(AliceX, 3.9f, "the five-second move still runs while the story went on");
        }
    }
}
```

- [ ] **Step 2: Прогнать PlayMode — зелёные; Commit**

Run: `unity test --mode PlayMode` → PASS.

```bash
git add Tests/PlayMode/ActorTransformPlayModeTests.cs*
git commit -m "test: actor transforms on a live scene"
```

---

### Task 9: Документация — USAGE, CHANGELOG, план улучшений

**Files:**
- Modify: `USAGE.md`
- Modify: `CHANGELOG.md`
- Modify: `docs/improvement-plan-2026-11-26.md`

- [ ] **Step 1: USAGE.md**

Строка «Реплика» таблицы «Синтаксис DSL» — заменить на:

```
| Реплика | `<CharacterId>: <текст> [#emotion] [@id] [позиция]` | `#emotion` выбирает спрайт-позу; `@id` — явный id локализации и голосового клипа. Позиция — в конце строки: слово `left`/`right`/`center` (x = 0,22/0,5/0,78 видимой ширины) или `at <x>`, плюс необязательные `y <доля высоты>`, `scale <множитель>`, `z <порядок>`. Без тегов позиции актёр остаётся, где стоял; новый встаёт в центр. |
```

Новые строки таблицы после «Убрать персонажа»:

```
| Поставить персонажа | `show <id> [#emotion] [позиция]` | Появление без реплики: fade-in на месте. Уже стоящему мгновенно меняет указанные поля (эмоцию и/или позицию). Позиция — как у реплики. `show` без `#emotion` для персонажа не на экране — ошибка в консоли: показывать нечего. |
| Движение персонажа | `move <id> to <позиция> [y <n>] [scale <n>] [z <n>] in <сек> [nowait]` | Плавно (smoothstep) двигает актёра; скрипт ждёт конца движения, с `nowait` — идёт дальше, а движение играет в фоне. Повторный `move` на том же актёре прерывает предыдущий. `move` для актёра не на экране — ошибка в консоли. |
```

Строка «Убрать персонажа» — заменить на:

```
| Убрать персонажа | `hide <id>` / `hide <left\|right\|center>` / `hide all` | Гасит актёра за `fadeSeconds`. Пресет находит стоящего на нём актёра. Кого нет на экране — пропуск без ошибки. `hide all` гасит всех одновременно. |
```

Абзацы под таблицей: пункт «Реплика с `#emotion` без позиции ставит актёра в центр…» заменить на:

```
- Актёр остаётся на экране и на месте до `hide`, `show` или тегов позиции: реплика без тегов его не двигает. Реплика с тегами позиции, но без `#emotion`, двигает только актёра уже на экране.
```

В раздел «Строки» добавить пункт:

```
- Теги `at`/`y`/`scale`/`z` с числом распознаются только последними токенами реплики (через пробел), как `#эмоция` и позиция. Реплика, честно кончающаяся словом `at 5`, будет прочитана как тег — экранируйте (`\at`) или перефразируйте. `z` округляется до целого.
```

Про формат сохранений (найти по «v3»): обновить до v4 с примечанием «сохранения v2/v3 загружаются и пересохраняются как v4».

- [ ] **Step 2: CHANGELOG.md**

В «[Не выпущено]» → «Добавлено»:

```
- Трансформы актёров: реплика и команды принимают позицию `at <x>` (доля ширины сцены), `y`, `scale` и `z` (порядок); слоты `left`/`center`/`right` работают как пресеты x = 0,22/0,5/0,78.
- Команда `show <id> [#emotion] [позиция]` — постановка и перестановка актёра без реплики.
- Команда `move <id> to <позиция> in <сек> [nowait]` — плавное движение актёра; без `nowait` скрипт ждёт конца.
```

В «[Не выпущено]» новый подраздел «Изменено»:

```
### Изменено
- Актёры адресуются персонажем, а не слотом: реплика без позиции больше не возвращает актёра в центр; `hide <слот>` находит стоящего на нём актёра; один персонаж не стоит в двух местах сразу.
- Формат сохранений v3 → v4: актёры хранятся с трансформом и ключом по персонажу. Сохранения v2/v3 загружаются и пересохраняются как v4.
- Ломается публичное API: `IDialoguePresenter` оставляет только `ShowLine(characterId, text, alreadyRead, voiceSeconds)` (акторы переехали в `IActorPresenter`); `StageFitter.Configure` вместо слотов принимает `ActorPresenter`.
```

- [ ] **Step 3: docs/improvement-plan-2026-11-26.md**

В раздел «Сделано с 26.11» добавить пункт:

```
- **Трансформы актёров (часть «Презентации»)** — x/y/scale/z у реплики, `show`/`move`, слоты как пресеты;
  формат сейвов v4. Спека: [superpowers/specs/2026-11-29-actor-transforms-design.md](superpowers/specs/2026-11-29-actor-transforms-design.md).
```

и в строке «Презентация» таблицы колонку «Сейчас» оставить ◐, в «План» убрать «произвольный transform (x/y/scale/z)» из перечня оставшегося.

- [ ] **Step 4: Commit**

```bash
git add USAGE.md CHANGELOG.md docs/improvement-plan-2026-11-26.md
git commit -m "docs: actor transforms in USAGE, CHANGELOG and the improvement plan"
```

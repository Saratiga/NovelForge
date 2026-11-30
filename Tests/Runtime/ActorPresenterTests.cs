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

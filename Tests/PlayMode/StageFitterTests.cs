using System.Collections;
using System.Collections.Generic;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.PlayMode.Tests
{
    public class StageFitterTests
    {
        private readonly List<Object> _assets = new();
        private GameObject _root;
        private Camera _camera;
        private StageFitter _fitter;
        private ActorPresenter _actors;
        private Transform _actorsRoot;
        private SpriteRenderer _cg;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("StageFitterTest");
            _camera = new GameObject("Camera").AddComponent<Camera>();
            _camera.transform.SetParent(_root.transform);
            _camera.orthographic = true;
            _actorsRoot = new GameObject("Actors").transform;
            _actorsRoot.SetParent(_root.transform);
            _actors = _root.AddComponent<ActorPresenter>();
            _actors.library = Library();
            _actors.actorsRoot = _actorsRoot;
            _cg = new GameObject("Cg").AddComponent<SpriteRenderer>();
            _cg.transform.SetParent(_root.transform);
            var texture = new Texture2D(1920, 1080);
            _cg.sprite = Sprite.Create(texture, new Rect(0, 0, 1920, 1080), new Vector2(0.5f, 0.5f), 100f);

            _fitter = _root.AddComponent<StageFitter>();
            _fitter.Configure(_camera, new[] { _cg }, _actors, 10.8f, 25.6f);
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(_root);
            foreach (Object asset in _assets)
                Object.Destroy(asset);
            _assets.Clear();
        }

        private CharacterLibrary Library()
        {
            var texture = new Texture2D(4, 4);
            var happy = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero);
            _assets.Add(texture);
            _assets.Add(happy);
            var alice = ScriptableObject.CreateInstance<CharacterDefinition>();
            alice.id = "alice";
            alice.poses = new[] { new CharacterDefinition.Pose { emotion = "happy", sprite = happy } };
            var library = ScriptableObject.CreateInstance<CharacterLibrary>();
            library.characters = new[] { alice };
            _assets.Add(alice);
            _assets.Add(library);
            return library;
        }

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

        [UnityTest]
        public IEnumerator Fitter_UsesTheBackgroundWidthItIsGiven()
        {
            _camera.aspect = 32f / 9;
            _fitter.Refit();
            Assert.That(_camera.orthographicSize, Is.EqualTo(3.6f).Within(1e-3f));

            _fitter.Configure(_camera, new[] { _cg }, _actors, 10.8f, 19.2f);
            _fitter.Refit();
            Assert.That(_camera.orthographicSize, Is.EqualTo(2.7f).Within(1e-3f));
            _camera.ResetAspect();
            yield return null;
        }

        [UnityTest]
        public IEnumerator CgCoversWideScreen()
        {
            _camera.aspect = 21f / 9;
            _fitter.Refit();
            Assert.That(_cg.transform.localScale.x, Is.EqualTo(1.3125f).Within(1e-3f));
            Assert.That(_cg.transform.localScale.y, Is.EqualTo(1.3125f).Within(1e-3f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator SpriteSwappedAfterRefitIsRescaledNextFrame()
        {
            // At 21:9 a 1920 sprite needs 1.3125 and a 2560 sprite needs 1, so the scale only changes on refit.
            _camera.aspect = 21f / 9;
            _fitter.Refit();
            Assert.That(_cg.transform.localScale.x, Is.EqualTo(1.3125f).Within(1e-3f));
            var texture = new Texture2D(2560, 1080);
            _cg.sprite = Sprite.Create(texture, new Rect(0, 0, 2560, 1080), new Vector2(0.5f, 0.5f), 100f);
            yield return null;
            Assert.That(_cg.transform.localScale.x, Is.EqualTo(1f).Within(1e-3f));
        }
    }
}

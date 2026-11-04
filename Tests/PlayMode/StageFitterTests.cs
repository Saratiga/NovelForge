using System.Collections;
using NovelForge.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.PlayMode.Tests
{
    public class StageFitterTests
    {
        private GameObject _root;
        private Camera _camera;
        private StageFitter _fitter;
        private Transform _left;
        private SpriteRenderer _cg;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("StageFitterTest");
            _camera = new GameObject("Camera").AddComponent<Camera>();
            _camera.transform.SetParent(_root.transform);
            _camera.orthographic = true;
            _left = new GameObject("left").transform;
            _left.SetParent(_root.transform);
            _cg = new GameObject("Cg").AddComponent<SpriteRenderer>();
            _cg.transform.SetParent(_root.transform);
            var texture = new Texture2D(1920, 1080);
            _cg.sprite = Sprite.Create(texture, new Rect(0, 0, 1920, 1080), new Vector2(0.5f, 0.5f), 100f);

            _fitter = _root.AddComponent<StageFitter>();
            _fitter.Configure(_camera, new[] { _cg }, new[] { _left }, new[] { 0.22f }, 10.8f, 25.6f);
        }

        [TearDown]
        public void TearDown() => Object.Destroy(_root);

        [UnityTest]
        public IEnumerator Fitter_UsesTheBackgroundWidthItIsGiven()
        {
            _camera.aspect = 32f / 9;
            _fitter.Refit();
            Assert.That(_camera.orthographicSize, Is.EqualTo(3.6f).Within(1e-3f));

            _fitter.Configure(_camera, new[] { _cg }, new[] { _left }, new[] { 0.22f }, 10.8f, 19.2f);
            _fitter.Refit();
            Assert.That(_camera.orthographicSize, Is.EqualTo(2.7f).Within(1e-3f));
            _camera.ResetAspect();
            yield return null;
        }

        [UnityTest]
        public IEnumerator RefitFollowsAspectChange()
        {
            _camera.aspect = 16f / 9;
            _fitter.Refit();
            Assert.That(_left.position.x, Is.EqualTo(StageLayout.SlotX(0.22f, 5.4f, 16f / 9)).Within(1e-3f));

            _camera.aspect = 4f / 3;
            _fitter.Refit();
            Assert.That(_left.position.x, Is.EqualTo(-4.032f).Within(1e-3f));
            Assert.That(_left.position.y, Is.EqualTo(-5.4f).Within(1e-3f));
            Assert.That(_camera.orthographicSize, Is.EqualTo(5.4f).Within(1e-3f));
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

        [UnityTest]
        public IEnumerator UnusableAspectLeavesLayoutUntouched()
        {
            _camera.aspect = 16f / 9;
            _fitter.Refit();
            Vector3 before = _left.position;
            _camera.aspect = 0f;
            _fitter.Refit();
            Assert.That(_left.position, Is.EqualTo(before));
            Assert.That(_camera.orthographicSize, Is.EqualTo(5.4f).Within(1e-3f));
            _camera.ResetAspect(); // a zero-aspect camera makes Unity log errors when the frame renders
            yield return null;
        }

        [UnityTest]
        public IEnumerator ConfigureWithNullArraysDoesNotThrow()
        {
            _fitter.Configure(_camera, null, null, null, 10.8f, 25.6f);
            _fitter.Refit();
            yield return null;
            Assert.Pass();
        }

        [UnityTest]
        public IEnumerator ReconfigureRefitsNewSlotsNextFrame()
        {
            _camera.aspect = 16f / 9;
            _fitter.Refit();
            var right = new GameObject("right").transform;
            right.SetParent(_root.transform);
            _fitter.Configure(_camera, new[] { _cg }, new[] { _left, right }, new[] { 0.22f, 0.78f }, 10.8f, 25.6f);
            yield return null;
            Assert.That(right.position.x, Is.EqualTo(StageLayout.SlotX(0.78f, 5.4f, 16f / 9)).Within(1e-3f));
        }
    }
}

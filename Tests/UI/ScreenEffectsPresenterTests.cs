using System.Collections;
using System.Text.RegularExpressions;
using NovelForge.Runtime.Tests;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.UI.Tests
{
    public class ScreenEffectsPresenterTests
    {
        private GameObject _root;
        private ScreenEffectsPresenter _effects;
        private FakeDeltaTimeSource _time;
        private Camera _camera;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Effects");
            _effects = _root.AddComponent<ScreenEffectsPresenter>();
            _time = new FakeDeltaTimeSource { DeltaTime = 0.1f };
            _effects.TimeSource = _time;
            _effects.fadeRenderer = Renderer("Fade");
            _effects.flashRenderer = Renderer("Flash");
            _camera = new GameObject("Camera").AddComponent<Camera>();
            _camera.transform.SetParent(_root.transform);
            _camera.orthographic = true;
            _camera.orthographicSize = 5f;
            _camera.aspect = 16f / 9;
            _effects.stageCamera = _camera;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        private SpriteRenderer Renderer(string name)
        {
            var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(_root.transform);
            renderer.color = new Color(1f, 1f, 1f, 0f);
            return renderer;
        }

        private static void Finish(IEnumerator routine)
        {
            for (int i = 0; i < 1000 && routine.MoveNext(); i++) { }
        }

        [Test]
        public void FadeOut_EndsOpaque_InTheColour()
        {
            Finish(_effects.FadeOut(new Color(0.2f, 0.4f, 0.6f), 0.5f));

            Color color = _effects.fadeRenderer.color;
            Assert.That(color.a, Is.EqualTo(1f));
            Assert.That(color.r, Is.EqualTo(0.2f).Within(1e-3f));
            Assert.That(color.b, Is.EqualTo(0.6f).Within(1e-3f));
            Assert.That(_effects.fadeRenderer.sprite, Is.Not.Null);
        }

        [Test]
        public void FadeOut_GrowsOverTime()
        {
            IEnumerator routine = _effects.FadeOut(Color.black, 1f);

            routine.MoveNext();
            float early = _effects.fadeRenderer.color.a;
            routine.MoveNext();
            float later = _effects.fadeRenderer.color.a;

            Assert.That(early, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(later, Is.GreaterThan(early));
        }

        [Test]
        public void FadeOut_OverAnotherColour_ChangesItGradually()
        {
            _effects.SetFade(Color.white);
            _time.DeltaTime = 0.5f;

            IEnumerator routine = _effects.FadeOut(Color.black, 1f);
            routine.MoveNext();

            Assert.That(_effects.fadeRenderer.color.r, Is.EqualTo(0.5f).Within(1e-3f));
            Finish(routine);
            Assert.That(_effects.fadeRenderer.color, Is.EqualTo(Color.black));
        }

        [Test]
        public void FadeOut_FromClear_IsInTheNewColourFromTheStart()
        {
            _time.DeltaTime = 0.5f;

            _effects.FadeOut(Color.red, 1f).MoveNext();

            Assert.That(_effects.fadeRenderer.color.r, Is.EqualTo(1f));
            Assert.That(_effects.fadeRenderer.color.g, Is.EqualTo(0f));
        }

        [Test]
        public void Shake_SkippedInOneStep_NeverZooms()
        {
            _time.DeltaTime = 100f;

            bool waited = _effects.Shake(0.1f, 1f).MoveNext();

            Assert.That(waited, Is.False, "nothing to show for a frame");
            Assert.That(_camera.orthographicSize, Is.EqualTo(5f));
            Assert.That(_camera.transform.position, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void Shake_WindowResized_ZoomsFromTheNewSize()
        {
            var fitter = _root.AddComponent<StageFitter>();
            fitter.Configure(_camera, null, null, null);
            _effects.fitter = fitter;
            _camera.aspect = 21f / 9;
            fitter.Refit();
            IEnumerator routine = _effects.Shake(0.02f, 10f);
            routine.MoveNext();

            _camera.aspect = 4f / 3;
            routine.MoveNext();

            float amplitude = 0.02f * 2f * 5.4f;
            Assert.That(_camera.orthographicSize, Is.EqualTo(StageLayout.ShakeOrthoSize(5.4f, amplitude, 4f / 3)).Within(1e-3f));
        }

        [Test]
        public void HoldCleanStage_TakesAwayFlashAndShake_ThenPutsThemBack()
        {
            IEnumerator flash = _effects.Flash(Color.white, 10f);
            flash.MoveNext();
            IEnumerator shake = _effects.Shake(0.1f, 10f);
            shake.MoveNext();
            float flashAlpha = _effects.flashRenderer.color.a;
            Vector3 shaken = _camera.transform.position;
            float zoomed = _camera.orthographicSize;
            Assert.That(flashAlpha, Is.GreaterThan(0.5f));
            Assert.That(zoomed, Is.LessThan(5f));

            using (_effects.HoldCleanStage())
            {
                Assert.That(_effects.flashRenderer.color.a, Is.EqualTo(0f));
                Assert.That(_camera.transform.position, Is.EqualTo(Vector3.zero));
                Assert.That(_camera.orthographicSize, Is.EqualTo(5f));
            }

            Assert.That(_effects.flashRenderer.color.a, Is.EqualTo(flashAlpha));
            Assert.That(_camera.transform.position, Is.EqualTo(shaken));
            Assert.That(_camera.orthographicSize, Is.EqualTo(zoomed));
        }

        [Test]
        public void HoldCleanStage_WithNoEffect_ChangesNothing()
        {
            _camera.transform.position = new Vector3(1f, 2f, -10f);

            using (_effects.HoldCleanStage())
            {
                Assert.That(_camera.transform.position, Is.EqualTo(new Vector3(1f, 2f, -10f)));
                Assert.That(_camera.orthographicSize, Is.EqualTo(5f));
            }

            Assert.That(_camera.transform.position, Is.EqualTo(new Vector3(1f, 2f, -10f)));
        }

        [Test]
        public void FadeOut_ZeroSeconds_IsOpaqueAtOnce()
        {
            Assert.That(_effects.FadeOut(Color.black, 0f).MoveNext(), Is.False);

            Assert.That(_effects.fadeRenderer.color.a, Is.EqualTo(1f));
        }

        [Test]
        public void FadeIn_EndsClear()
        {
            _effects.SetFade(Color.black);

            Finish(_effects.FadeIn(0.5f));

            Assert.That(_effects.fadeRenderer.color.a, Is.EqualTo(0f));
        }

        [Test]
        public void FadeIn_WithoutFade_EndsAtOnce()
        {
            Assert.That(_effects.FadeIn(5f).MoveNext(), Is.False);
        }

        [Test]
        public void SetFade_IsOpaqueAtOnce()
        {
            _effects.SetFade(Color.white);

            Assert.That(_effects.fadeRenderer.color, Is.EqualTo(Color.white));
            Assert.That(_effects.fadeRenderer.sprite, Is.Not.Null);
        }

        [Test]
        public void Flash_EndsClear_AndLeavesTheFadeAlone()
        {
            _effects.SetFade(Color.black);
            IEnumerator routine = _effects.Flash(Color.white, 0.5f);

            routine.MoveNext();
            Assert.That(_effects.flashRenderer.color.a, Is.GreaterThan(0f));
            Finish(routine);

            Assert.That(_effects.flashRenderer.color.a, Is.EqualTo(0f));
            Assert.That(_effects.fadeRenderer.color, Is.EqualTo(Color.black));
        }

        [Test]
        public void Shake_StaysInsideTheBackground()
        {
            Vector3 home = _camera.transform.position;
            const float amplitude = 0.1f * 10f;
            IEnumerator routine = _effects.Shake(0.1f, 100f);
            _time.DeltaTime = 0.01f;

            for (int i = 0; i < 200; i++)
            {
                routine.MoveNext();
                Vector3 offset = _camera.transform.position - home;
                float size = _camera.orthographicSize;
                Assert.That(offset.magnitude, Is.LessThanOrEqualTo(amplitude + 1e-3f));
                Assert.That(Mathf.Abs(offset.y) + size, Is.LessThanOrEqualTo(5f + 1e-3f));
                Assert.That(Mathf.Abs(offset.x) + size * _camera.aspect, Is.LessThanOrEqualTo(5f * _camera.aspect + 1e-3f));
                Assert.That(offset.z, Is.EqualTo(0f));
            }
        }

        [Test]
        public void Shake_Moves()
        {
            Vector3 home = _camera.transform.position;
            IEnumerator routine = _effects.Shake(0.1f, 100f);

            routine.MoveNext();

            Assert.That((_camera.transform.position - home).magnitude, Is.GreaterThan(0f));
            Assert.That(_camera.orthographicSize, Is.LessThan(5f));
        }

        // A panel over the story sets the time scale to 0: the stage shows through it and must stand still.
        [Test]
        public void Shake_ZeroTime_HoldsTheCamera()
        {
            IEnumerator routine = _effects.Shake(0.1f, 100f);
            routine.MoveNext();
            Vector3 held = _camera.transform.position;
            float size = _camera.orthographicSize;
            _time.DeltaTime = 0f;

            for (int i = 0; i < 5; i++)
                Assert.That(routine.MoveNext(), Is.True);

            Assert.That(_camera.transform.position, Is.EqualTo(held));
            Assert.That(_camera.orthographicSize, Is.EqualTo(size));
        }

        [Test]
        public void Shake_End_RestoresTheCamera()
        {
            Vector3 home = _camera.transform.position;

            Finish(_effects.Shake(0.1f, 0.5f));

            Assert.That(_camera.transform.position, Is.EqualTo(home));
            Assert.That(_camera.orthographicSize, Is.EqualTo(5f));
        }

        [Test]
        public void Shake_End_RefitsWhenThereIsAFitter()
        {
            var fitter = _root.AddComponent<StageFitter>();
            fitter.Configure(_camera, null, null, null, 10.8f, 19.2f);
            _effects.fitter = fitter;

            Finish(_effects.Shake(0.1f, 0.5f));

            Assert.That(_camera.orthographicSize, Is.EqualTo(5.4f).Within(1e-3f));
        }

        [Test]
        public void Shake_NarrowWindow_KeepsAPositiveSize()
        {
            _camera.aspect = 0.2f;
            IEnumerator routine = _effects.Shake(0.2f, 100f);

            routine.MoveNext();

            Assert.That(_camera.orthographicSize, Is.GreaterThan(0f));
        }

        // A minimized window reports a zero aspect; StageFitter skips it for the same reason.
        [Test]
        public void Shake_UnusableAspect_LeavesTheCameraAlone()
        {
            _camera.aspect = 0f;
            Vector3 home = _camera.transform.position;

            Assert.That(_effects.Shake(0.1f, 1f).MoveNext(), Is.False);

            Assert.That(_camera.orthographicSize, Is.EqualTo(5f));
            Assert.That(_camera.transform.position, Is.EqualTo(home));
            _camera.ResetAspect();
        }

        [Test]
        public void StopTransient_RestoresTheCamera_AndEndsTheShake()
        {
            Vector3 home = _camera.transform.position;
            IEnumerator routine = _effects.Shake(0.1f, 100f);
            routine.MoveNext();

            _effects.StopTransient();

            Assert.That(_camera.transform.position, Is.EqualTo(home));
            Assert.That(_camera.orthographicSize, Is.EqualTo(5f));
            Assert.That(routine.MoveNext(), Is.False);
            Assert.That(_camera.transform.position, Is.EqualTo(home));
        }

        [Test]
        public void StopTransient_HidesTheFlash_AndKeepsTheFade()
        {
            _effects.SetFade(Color.black);
            _effects.Flash(Color.white, 5f).MoveNext();

            _effects.StopTransient();

            Assert.That(_effects.flashRenderer.color.a, Is.EqualTo(0f));
            Assert.That(_effects.fadeRenderer.color.a, Is.EqualTo(1f));
        }

        [Test]
        public void StopTransient_WithNothingGoingOn_LeavesTheCamera()
        {
            _camera.orthographicSize = 3f;

            _effects.StopTransient();

            Assert.That(_camera.orthographicSize, Is.EqualTo(3f));
        }

        [Test]
        public void ResetView_ClearsEverything()
        {
            _effects.SetFade(Color.black);
            IEnumerator routine = _effects.Shake(0.1f, 100f);
            routine.MoveNext();

            _effects.ResetView();

            Assert.That(_effects.fadeRenderer.color.a, Is.EqualTo(0f));
            Assert.That(_camera.orthographicSize, Is.EqualTo(5f));
        }

        [Test]
        public void MissingRenderers_LogOneLineAndEnd()
        {
            _effects.fadeRenderer = null;
            _effects.flashRenderer = null;
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: ScreenEffectsPresenter is missing"));
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: ScreenEffectsPresenter is missing"));

            Assert.That(_effects.FadeOut(Color.black, 1f).MoveNext(), Is.False);
            Assert.That(_effects.Flash(Color.white, 1f).MoveNext(), Is.False);
            _effects.SetFade(Color.black);
            _effects.ResetView();
        }

        [Test]
        public void MissingCamera_LogsOneLineAndEnds()
        {
            _effects.stageCamera = null;
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: ScreenEffectsPresenter is missing"));

            Assert.That(_effects.Shake(0.1f, 1f).MoveNext(), Is.False);
            _effects.StopTransient();
        }
    }
}

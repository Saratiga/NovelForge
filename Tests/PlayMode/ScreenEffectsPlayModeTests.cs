using System.Collections;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.PlayMode.Tests
{
    // Screen effects through a real runner and the fitter, on real frames.
    public class ScreenEffectsPlayModeTests
    {
        private FlowFixture _game;
        private ScreenEffectsPresenter _effects;
        private Camera _camera;
        private StageFitter _fitter;

        [TearDown]
        public void TearDown()
        {
            if (_camera != null)
                _camera.ResetAspect();
            _game?.Dispose();
            _game = null;
        }

        private IEnumerator Started(string story)
        {
            _game = new FlowFixture(story, game =>
            {
                _camera = Camera.main;
                _camera.transform.position = new Vector3(0f, 0f, -10f);
                _camera.aspect = 16f / 9;
                GameObject stage = game.Object();
                SpriteRenderer fade = game.Object().AddComponent<SpriteRenderer>();
                SpriteRenderer flash = game.Object().AddComponent<SpriteRenderer>();
                fade.color = new Color(1f, 1f, 1f, 0f);
                flash.color = new Color(1f, 1f, 1f, 0f);
                _fitter = stage.AddComponent<StageFitter>();
                _fitter.Configure(_camera, new[] { fade, flash }, null, null, 10.8f, 19.2f);
                _effects = stage.AddComponent<ScreenEffectsPresenter>();
                _effects.fadeRenderer = fade;
                _effects.flashRenderer = flash;
                _effects.stageCamera = _camera;
                _effects.fitter = _fitter;
                game.Runner.effects = _effects;
            });
            yield return null;
            _fitter.Refit();
        }

        private IEnumerator Playing(string story)
        {
            yield return Started(story);
            _game.Flow.NewGame();
            yield return null;
        }

        private void AssertCameraHome(float size = 5.4f)
        {
            Assert.That(_camera.transform.position, Is.EqualTo(new Vector3(0f, 0f, -10f)));
            Assert.That(_camera.orthographicSize, Is.EqualTo(size).Within(1e-3f));
        }

        private IEnumerator WaitForTheShake()
        {
            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.That(_camera.orthographicSize, Is.LessThan(5.4f));
        }

        [UnityTest]
        public IEnumerator FadeOut_CoversTheScreen()
        {
            yield return Playing("fade out 0\n> Line\n");

            yield return null;

            Assert.That(_effects.fadeRenderer.color.a, Is.EqualTo(1f));
            Assert.That(_effects.fadeRenderer.transform.localScale.x, Is.GreaterThan(1f), "the fitter scales it over the screen");
        }

        [UnityTest]
        public IEnumerator Save_AfterFadeOut_LoadsBlack()
        {
            yield return Playing("fade out #102030 0\n> Line\n> Two\n");
            yield return null;
            _game.Flow.Saves.Save("slot-0");
            _game.Flow.ReturnToTitle();
            Assert.That(_effects.fadeRenderer.color.a, Is.EqualTo(0f));

            _game.Flow.Continue();
            yield return null;

            Color color = _effects.fadeRenderer.color;
            Assert.That(color.a, Is.EqualTo(1f));
            Assert.That("#" + ColorUtility.ToHtmlStringRGB(color), Is.EqualTo("#102030"));
        }

        [UnityTest]
        public IEnumerator NewGame_ClearsAFadeFromTheLastRun()
        {
            yield return Playing("fade out 0\n> Line\n");
            yield return null;

            _game.Story.Source = "> Line\n";
            _game.Flow.NewGame();
            yield return null;

            Assert.That(_effects.fadeRenderer.color.a, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator Skip_MakesEffectsInstant()
        {
            yield return Playing("shake 0.1 100\nfade out 100\n> Line\n");
            _game.Runner.Reading.Mode = ReadingMode.Skip;

            for (int i = 0; i < 5; i++)
                yield return null;

            Assert.That(_effects.fadeRenderer.color.a, Is.EqualTo(1f));
            AssertCameraHome();
        }

        [UnityTest]
        public IEnumerator MenuTimeScale_HoldsTheEffect()
        {
            yield return Playing("fade out 1\n> Line\n");
            yield return null;
            _game.Flow.OpenMenu();
            float held = _effects.fadeRenderer.color.a;

            for (int i = 0; i < 3; i++)
                yield return null;

            Assert.That(_effects.fadeRenderer.color.a, Is.EqualTo(held));
            Assert.That(held, Is.LessThan(1f));
        }

        [UnityTest]
        public IEnumerator Stop_MidShake_RestoresTheCamera()
        {
            yield return Playing("shake 0.1 100\n> Line\n");
            yield return WaitForTheShake();

            _game.Runner.Stop();
            yield return null;

            AssertCameraHome();
        }

        [UnityTest]
        public IEnumerator Prepare_MidShake_RestoresTheCamera()
        {
            yield return Playing("shake 0.1 100\n> Line\n");
            yield return WaitForTheShake();

            _game.Runner.Prepare(_game.Story);
            yield return null;

            AssertCameraHome();
        }

        [UnityTest]
        public IEnumerator Reload_MidShake_StartsFromTheFittedCamera()
        {
            yield return Playing("shake 0.1 100\n> Line\n");
            yield return WaitForTheShake();

            _game.Runner.Reload("shake 0.1 100\n> Changed\n");
            yield return WaitForTheShake();
            _game.Runner.Stop();
            yield return null;

            AssertCameraHome();
        }

        [UnityTest]
        public IEnumerator DisabledPresenter_MidShake_RestoresTheCamera()
        {
            yield return Playing("shake 0.1 100\n> Line\n");
            yield return WaitForTheShake();

            _effects.enabled = false;
            yield return null;
            yield return null;

            AssertCameraHome();
        }

        [UnityTest]
        public IEnumerator WindowResized_MidShake_EndsFittedToTheNewWindow()
        {
            yield return Started("shake 0.1 0.2\n> Line\n");
            _camera.aspect = 21f / 9;
            _fitter.Refit();
            float wide = _camera.orthographicSize;
            Assert.That(wide, Is.LessThan(5.4f));
            _game.Flow.NewGame();
            yield return null;

            _camera.aspect = 4f / 3;
            yield return new WaitForSeconds(0.4f);

            AssertCameraHome(5.4f);
        }

        [UnityTest]
        public IEnumerator Save_DuringAFlash_ThePictureHasNoFlash()
        {
            yield return Playing("flash white 100\n> Line\n");
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.black;
            yield return null;
            _fitter.Refit();
            Assert.That(_effects.flashRenderer.color.a, Is.GreaterThan(0.5f));

            _game.Flow.OpenMenu();
            _game.Flow.Saves.Save("slot-0");

            byte[] picture = _game.Saves.Load("slot-0").Data.Thumbnail;
            var texture = new Texture2D(2, 2);
            Assert.That(texture.LoadImage(picture), Is.True);
            Color middle = texture.GetPixel(texture.width / 2, texture.height / 2);
            Object.Destroy(texture);
            Assert.That(middle.r, Is.LessThan(0.1f), "the white flash is not in the picture");
            Assert.That(_effects.flashRenderer.color.a, Is.GreaterThan(0.5f), "the flash goes on behind the panel");
        }

        [UnityTest]
        public IEnumerator RunnerWithoutEffects_PlaysOn()
        {
            _game = new FlowFixture("fade out\nflash\nshake\n> Line\n");
            yield return null;

            _game.Flow.NewGame();
            yield return null;

            Assert.That(_game.Runner.IsRunning, Is.True);
        }
    }
}

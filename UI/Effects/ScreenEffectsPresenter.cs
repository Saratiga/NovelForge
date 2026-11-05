using System;
using System.Collections;
using NovelForge.Runtime;
using UnityEngine;

namespace NovelForge.UI
{
    // 'fade', 'flash' and 'shake' on the stage. The fade and flash renderers belong to the stage and stay under the
    // overlay canvas, so the dialogue box shows over a faded stage; list them as StageFitter covers so they fill it.
    public class ScreenEffectsPresenter : MonoBehaviour, IScreenEffectsPresenter
    {
        [SerializeField] internal SpriteRenderer fadeRenderer;
        [SerializeField] internal SpriteRenderer flashRenderer;
        [SerializeField] internal Camera stageCamera;
        // Optional: without it the camera goes back to the size it had when the shake began.
        [SerializeField] internal StageFitter fitter;

        internal IDeltaTimeSource TimeSource = new UnityDeltaTimeSource();

        private readonly System.Random _random = new();
        private Sprite _white;
        private int _flashGeneration;
        private int _shakeGeneration;
        private bool _shaking;
        private Vector3 _cameraHome;
        private float _sizeHome;

        public IEnumerator FadeOut(Color color, float seconds)
        {
            if (!HasRenderer(fadeRenderer))
                return Nothing();
            Prepare(fadeRenderer);
            // Over a fade already showing the colour turns; a clear renderer has nothing to turn from.
            Color from = fadeRenderer.color.a > 0f ? fadeRenderer.color : color;
            return FadeAlpha(fadeRenderer, from, color, fadeRenderer.color.a, 1f, seconds, () => true);
        }

        public IEnumerator FadeIn(float seconds)
        {
            if (!HasRenderer(fadeRenderer) || fadeRenderer.color.a <= 0f)
                return Nothing();
            return FadeAlpha(fadeRenderer, fadeRenderer.color, fadeRenderer.color, fadeRenderer.color.a, 0f, seconds, () => true);
        }

        public void SetFade(Color color)
        {
            if (fadeRenderer == null)
                return;
            Prepare(fadeRenderer);
            SetColor(fadeRenderer, color, 1f);
        }

        public IEnumerator Flash(Color color, float seconds)
        {
            if (!HasRenderer(flashRenderer))
                return Nothing();
            Prepare(flashRenderer);
            int generation = ++_flashGeneration;
            SetColor(flashRenderer, color, 1f);
            return FadeAlpha(flashRenderer, color, color, 1f, 0f, seconds, () => generation == _flashGeneration);
        }

        public IEnumerator Shake(float strength, float seconds)
        {
            if (stageCamera == null)
            {
                Debug.LogError("NovelForge: ScreenEffectsPresenter is missing its stage camera — skipping the shake.");
                yield break;
            }
            // A minimized window reports a degenerate aspect, and nobody sees this shake anyway.
            if (!StageLayout.IsUsableAspect(stageCamera.aspect))
                yield break;

            EndShake();
            int generation = ++_shakeGeneration;
            _shaking = true;
            _cameraHome = stageCamera.transform.position;
            _sizeHome = stageCamera.orthographicSize;
            float aspect = stageCamera.aspect;
            float amplitude = Amplitude(strength, aspect);

            float t = 0f;
            while (t < seconds && generation == _shakeGeneration)
            {
                float delta = TimeSource.DeltaTime;
                // Paused: the stage shows through a dimmed panel, so the camera holds where it is.
                if (delta <= 0f)
                {
                    yield return null;
                    continue;
                }
                t += delta;
                // Skipped or over: no last frame of zoom.
                if (t >= seconds)
                    break;
                if (!Mathf.Approximately(stageCamera.aspect, aspect) && StageLayout.IsUsableAspect(stageCamera.aspect))
                {
                    aspect = stageCamera.aspect;
                    FitHomeToTheWindow();
                    amplitude = Amplitude(strength, aspect);
                }
                float strengthLeft = Mathf.Clamp01(1f - t / seconds);
                // Set every frame: a fitter refitting mid-shake (a resized window) restores the full size.
                stageCamera.orthographicSize = StageLayout.ShakeOrthoSize(_sizeHome, amplitude, aspect);
                Vector2 direction = RandomInsideCircle();
                stageCamera.transform.position = _cameraHome + (Vector3)(direction * (amplitude * strengthLeft));
                yield return null;
            }

            if (generation == _shakeGeneration)
                EndShake();
        }

        // For a picture of the stage: no flash and no shake until the result is disposed, in the same frame. The fade
        // stays, as it is part of the scene.
        public IDisposable HoldCleanStage() => new CleanStage(this);

        private sealed class CleanStage : IDisposable
        {
            private readonly ScreenEffectsPresenter _effects;
            private readonly bool _shaking;
            private readonly Vector3 _position;
            private readonly float _size;
            private readonly float _flashAlpha;

            public CleanStage(ScreenEffectsPresenter effects)
            {
                _effects = effects;
                if (effects.flashRenderer != null)
                {
                    _flashAlpha = effects.flashRenderer.color.a;
                    SetColor(effects.flashRenderer, effects.flashRenderer.color, 0f);
                }
                _shaking = effects._shaking && effects.stageCamera != null;
                if (_shaking)
                {
                    Transform camera = effects.stageCamera.transform;
                    _position = camera.position;
                    _size = effects.stageCamera.orthographicSize;
                    camera.position = effects._cameraHome;
                    effects.stageCamera.orthographicSize = effects._sizeHome;
                }
            }

            public void Dispose()
            {
                if (_effects.flashRenderer != null)
                    SetColor(_effects.flashRenderer, _effects.flashRenderer.color, _flashAlpha);
                if (_shaking && _effects.stageCamera != null)
                {
                    _effects.stageCamera.transform.position = _position;
                    _effects.stageCamera.orthographicSize = _size;
                }
            }
        }

        public void ResetView()
        {
            StopTransient();
            if (fadeRenderer != null)
                SetColor(fadeRenderer, fadeRenderer.color, 0f);
        }

        // Ends a running flash and shake; what the scene saves (the fade) stays.
        internal void StopTransient()
        {
            _flashGeneration++;
            _shakeGeneration++;
            if (flashRenderer != null)
                SetColor(flashRenderer, flashRenderer.color, 0f);
            EndShake();
        }

        private void OnDisable() => StopTransient();

        // At most half the view, so even a very narrow window keeps a positive camera size.
        private float Amplitude(float strength, float aspect) =>
            Mathf.Min(strength * 2f * _sizeHome, 0.5f * _sizeHome * Mathf.Min(1f, aspect));

        // From the camera's resting place, or the fitter would centre the stage on a shaken camera.
        private void FitHomeToTheWindow()
        {
            stageCamera.transform.position = _cameraHome;
            stageCamera.orthographicSize = _sizeHome;
            if (fitter == null)
                return;
            fitter.Refit();
            _sizeHome = stageCamera.orthographicSize;
        }

        private void EndShake()
        {
            if (!_shaking)
                return;
            _shaking = false;
            if (stageCamera == null)
                return;
            stageCamera.transform.position = _cameraHome;
            stageCamera.orthographicSize = _sizeHome;
            if (fitter != null)
                fitter.Refit();
        }

        private Vector2 RandomInsideCircle()
        {
            double angle = _random.NextDouble() * 2.0 * System.Math.PI;
            double radius = System.Math.Sqrt(_random.NextDouble());
            return new Vector2((float)(System.Math.Cos(angle) * radius), (float)(System.Math.Sin(angle) * radius));
        }

        private IEnumerator FadeAlpha(SpriteRenderer renderer, Color fromColor, Color toColor, float from, float to, float seconds, Func<bool> stillOurs)
        {
            float t = 0f;
            while (t < seconds && stillOurs())
            {
                t += TimeSource.DeltaTime;
                float progress = Mathf.Clamp01(t / seconds);
                SetColor(renderer, Color.Lerp(fromColor, toColor, progress), Mathf.Lerp(from, to, progress));
                if (t < seconds)
                    yield return null;
            }
            if (stillOurs())
                SetColor(renderer, toColor, to);
        }

        private static IEnumerator Nothing()
        {
            yield break;
        }

        private static bool HasRenderer(SpriteRenderer renderer)
        {
            if (renderer != null)
                return true;
            Debug.LogError("NovelForge: ScreenEffectsPresenter is missing a renderer — skipping the effect.");
            return false;
        }

        // Made on first use: the scene file cannot hold a sprite made in code.
        private void Prepare(SpriteRenderer renderer)
        {
            if (_white == null)
            {
                Texture2D texture = Texture2D.whiteTexture;
                _white = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), texture.width);
            }
            if (renderer.sprite == null)
                renderer.sprite = _white;
        }

        private static void SetColor(SpriteRenderer renderer, Color color, float alpha) =>
            renderer.color = new Color(color.r, color.g, color.b, alpha);

        private void OnDestroy()
        {
            if (_white != null)
                Destroy(_white);
        }
    }
}

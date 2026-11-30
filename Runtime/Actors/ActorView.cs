using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class ActorView : MonoBehaviour
    {
        [SerializeField] internal SpriteRenderer spriteRenderer;
        [SerializeField] internal float fadeSeconds = 0.3f;

        internal IDeltaTimeSource TimeSource = new UnityDeltaTimeSource();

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

        public IEnumerator ShowSprite(Sprite sprite)
        {
            if (spriteRenderer == null)
            {
                Debug.LogError("NovelForge: ActorView is missing spriteRenderer — skipping.");
                yield break;
            }

            // Already on screen (e.g. replayed after a load, or two lines in a row with the
            // same pose): re-fading from zero would flicker.
            if (spriteRenderer.sprite == sprite && spriteRenderer.color.a >= 1f)
                yield break;

            spriteRenderer.sprite = sprite;
            SetAlpha(0f);

            float t = 0f;
            while (t < fadeSeconds)
            {
                t += TimeSource.DeltaTime;
                SetAlpha(Mathf.Clamp01(t / fadeSeconds));
                yield return null;
            }

            SetAlpha(1f);
        }

        public IEnumerator HideSprite()
        {
            if (spriteRenderer == null)
            {
                Debug.LogError("NovelForge: ActorView is missing spriteRenderer — skipping.");
                yield break;
            }

            if (spriteRenderer.sprite == null)
                yield break;

            float startAlpha = spriteRenderer.color.a;
            float t = 0f;
            while (t < fadeSeconds)
            {
                t += TimeSource.DeltaTime;
                SetAlpha(startAlpha * (1f - Mathf.Clamp01(t / fadeSeconds)));
                yield return null;
            }

            ResetView();
        }

        public void ResetView()
        {
            if (spriteRenderer == null)
                return;
            spriteRenderer.sprite = null;
            SetAlpha(0f);
        }

        private void SetAlpha(float alpha)
        {
            var color = spriteRenderer.color;
            color.a = alpha;
            spriteRenderer.color = color;
        }
    }
}

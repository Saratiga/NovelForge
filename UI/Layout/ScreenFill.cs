using UnityEngine;

namespace NovelForge.UI
{
    // For a dim layer that lives under the safe area with the things it dims: it still covers the whole canvas, so a notch's
    // strip does not stay undimmed beside it. Follows the safe area and the window.
    [RequireComponent(typeof(RectTransform))]
    public class ScreenFill : MonoBehaviour
    {
        private readonly Vector3[] _corners = new Vector3[4];
        private RectTransform _rect;
        private RectTransform _canvas;

        private void OnEnable() => FitNow();

        internal void FitNow()
        {
            _rect = (RectTransform)transform;
            Canvas canvas = GetComponentInParent<Canvas>(true);
            _canvas = canvas != null ? (RectTransform)canvas.rootCanvas.transform : null;
            _rect.anchorMin = _rect.anchorMax = _rect.pivot = Vector2.zero;
            Fit();
        }

        private void LateUpdate() => Fit();

        private void Fit()
        {
            if (_canvas == null || !(_rect.parent is RectTransform parent))
                return;
            _canvas.GetWorldCorners(_corners);
            Vector2 min = parent.InverseTransformPoint(_corners[0]);
            Vector2 max = parent.InverseTransformPoint(_corners[2]);
            Vector2 position = min - parent.rect.min;
            Vector2 size = max - min;
            if (_rect.anchoredPosition != position)
                _rect.anchoredPosition = position;
            if (_rect.sizeDelta != size)
                _rect.sizeDelta = size;
        }
    }
}

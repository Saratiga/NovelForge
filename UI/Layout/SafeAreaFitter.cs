using UnityEngine;

namespace NovelForge.UI
{
    // Keeps its RectTransform inside Screen.safeArea, so notches and rounded corners never cover the UI.
    [RequireComponent(typeof(RectTransform))]
    public class SafeAreaFitter : MonoBehaviour
    {
        private Rect _applied;
        private Vector2Int _appliedScreen;

        // Test hook: a fake safe area in screen pixels; null means use Screen.safeArea.
        public Rect? SafeAreaOverride { get; set; }

        // Anchors relative to the parent, which must be a full-screen canvas. Degenerate input (zero screen,
        // empty safe area, as some Android builds report during transitions) means the whole screen.
        public static (Vector2 Min, Vector2 Max) ToAnchors(Rect safeArea, int screenWidth, int screenHeight)
        {
            if (screenWidth <= 0 || screenHeight <= 0 || safeArea.width <= 0f || safeArea.height <= 0f)
                return (Vector2.zero, Vector2.one);
            var min = new Vector2(Mathf.Clamp01(safeArea.xMin / screenWidth), Mathf.Clamp01(safeArea.yMin / screenHeight));
            var max = new Vector2(Mathf.Clamp01(safeArea.xMax / screenWidth), Mathf.Clamp01(safeArea.yMax / screenHeight));
            return (min, max);
        }

        // Not Start: a panel opened in the middle of a frame draws in that frame, and Start would come a frame later.
        private void OnEnable() => Apply();

        private void Update()
        {
            Rect area = SafeAreaOverride ?? Screen.safeArea;
            var screen = new Vector2Int(Screen.width, Screen.height);
            if (area != _applied || screen != _appliedScreen)
                Apply();
        }

        public void Apply()
        {
            Rect area = SafeAreaOverride ?? Screen.safeArea;
            if (Screen.width <= 0 || Screen.height <= 0)
                return;
            var (min, max) = ToAnchors(area, Screen.width, Screen.height);
            var rect = (RectTransform)transform;
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            _applied = area;
            _appliedScreen = new Vector2Int(Screen.width, Screen.height);
        }
    }
}

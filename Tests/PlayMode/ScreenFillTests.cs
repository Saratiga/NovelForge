using System.Collections;
using NovelForge.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace NovelForge.PlayMode.Tests
{
    // A dim layer under the safe area: on a phone with a notch it must still reach the screen's edge.
    public class ScreenFillTests
    {
        private GameObject _canvas;
        private RectTransform _fill;
        private SafeAreaFitter _safeArea;

        [TearDown]
        public void TearDown() => Object.Destroy(_canvas);

        private IEnumerator Built()
        {
            _canvas = new GameObject("Canvas", typeof(RectTransform));
            _canvas.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.AddComponent<CanvasScaler>();
            var safe = new GameObject("Safe", typeof(RectTransform));
            safe.transform.SetParent(_canvas.transform, false);
            _safeArea = safe.AddComponent<SafeAreaFitter>();
            _safeArea.SafeAreaOverride = new Rect(Screen.width * 0.1f, 0f, Screen.width * 0.8f, Screen.height);
            var fill = new GameObject("Fill", typeof(RectTransform));
            fill.transform.SetParent(safe.transform, false);
            fill.AddComponent<ScreenFill>();
            _fill = (RectTransform)fill.transform;
            yield return null;
            yield return null;
        }

        private void AssertCoversTheCanvas()
        {
            var fillCorners = new Vector3[4];
            var canvasCorners = new Vector3[4];
            _fill.GetWorldCorners(fillCorners);
            ((RectTransform)_canvas.transform).GetWorldCorners(canvasCorners);
            Assert.That(Vector3.Distance(fillCorners[0], canvasCorners[0]), Is.LessThan(0.5f), "lower left");
            Assert.That(Vector3.Distance(fillCorners[2], canvasCorners[2]), Is.LessThan(0.5f), "upper right");
        }

        [UnityTest]
        public IEnumerator Fill_InsideASafeArea_CoversTheWholeCanvas()
        {
            yield return Built();

            AssertCoversTheCanvas();
        }

        [UnityTest]
        public IEnumerator Fill_FollowsAChangedSafeArea()
        {
            yield return Built();

            _safeArea.SafeAreaOverride = new Rect(0f, Screen.height * 0.2f, Screen.width * 0.5f, Screen.height * 0.5f);
            yield return null;
            yield return null;

            AssertCoversTheCanvas();
        }

        [UnityTest]
        public IEnumerator Fill_EnabledInTheMiddleOfAFrame_CoversAtOnce()
        {
            yield return Built();
            _fill.gameObject.SetActive(false);
            _fill.anchoredPosition = new Vector2(50f, 50f);

            _fill.gameObject.SetActive(true);

            AssertCoversTheCanvas();
        }
    }
}

using UnityEngine;
using UnityEngine.EventSystems;

namespace NovelForge.UI
{
    // On the full-screen CG viewer: a swipe and the arrow keys turn the picture. A tap anywhere else closes the viewer,
    // through its close button, so a swipe must not count as a tap.
    public class GalleryViewerControls : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private const float SwipeShareOfScreen = 0.1f;

        [SerializeField] internal GalleryView gallery;

        // 1 for the next picture (a drag to the left), -1 for the previous, 0 for a drag too short or mostly vertical.
        internal static int SwipeStep(Vector2 drag, float screenWidth)
        {
            float across = Mathf.Abs(drag.x);
            if (across < screenWidth * SwipeShareOfScreen || across <= Mathf.Abs(drag.y))
                return 0;
            return drag.x < 0f ? 1 : -1;
        }

        private void Update()
        {
            if (gallery == null)
                return;
            if (DesktopKeys.LeftDown())
                gallery.ViewPrevious();
            else if (DesktopKeys.RightDown())
                gallery.ViewNext();
        }

        public void OnBeginDrag(PointerEventData eventData) => eventData.eligibleForClick = false;

        // The event system sends a drag only to an object that handles it.
        public void OnDrag(PointerEventData eventData) { }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (gallery == null)
                return;
            int step = SwipeStep(eventData.position - eventData.pressPosition, Screen.width);
            if (step > 0)
                gallery.ViewNext();
            else if (step < 0)
                gallery.ViewPrevious();
        }
    }
}

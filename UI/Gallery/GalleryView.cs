using System;
using System.Collections.Generic;
using NovelForge.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    // The CG gallery: a grid of every CG in the library, in library order. A CG seen in any playthrough shows its picture
    // and opens full screen, where the player turns through the seen ones; any other shows a placeholder and takes no clicks.
    public class GalleryView : MonoBehaviour
    {
        [SerializeField] internal BackgroundLibrary library;
        [SerializeField] internal RectTransform content;
        [SerializeField] internal GalleryCellView cellTemplate;
        [SerializeField] internal NovelPanel viewerPanel;
        [SerializeField] internal Image viewerImage;
        [SerializeField] internal Button previousButton;
        [SerializeField] internal Button nextButton;

        private readonly List<GalleryCellView> _cells = new();
        private readonly List<Sprite> _seen = new();
        private int _viewing;
        private bool _arrowsWired;

        // NovelFlow opens the panel it carries.
        public event Action<NovelPanel> ViewRequested;

        // Round the seen CGs in the viewer, wrapping at the ends.
        public void ViewNext() => Turn(1);

        public void ViewPrevious() => Turn(-1);

        public bool HasCgs
        {
            get
            {
                if (library == null)
                    return false;
                foreach (BackgroundLibrary.Entry entry in library.Cgs)
                {
                    if (entry.sprite != null)
                        return true;
                }
                return false;
            }
        }

        public void Show(PlayerProgress progress)
        {
            if (library == null || cellTemplate == null || content == null)
            {
                Debug.LogError("NovelForge: GalleryView is missing its library, content or cell template — not showing the gallery.");
                return;
            }
            cellTemplate.gameObject.SetActive(false);
            _seen.Clear();
            int used = 0;
            foreach (BackgroundLibrary.Entry entry in library.Cgs)
            {
                if (entry.sprite == null)
                    continue;
                if (used == _cells.Count)
                    _cells.Add(Instantiate(cellTemplate, content));
                bool seen = progress != null && progress.HasSeenCg(entry.id);
                Fill(_cells[used], entry.sprite, seen, _seen.Count);
                if (seen)
                    _seen.Add(entry.sprite);
                used++;
            }
            for (int i = used; i < _cells.Count; i++)
                _cells[i].gameObject.SetActive(false);
        }

        private void Fill(GalleryCellView cell, Sprite sprite, bool seen, int seenIndex)
        {
            cell.gameObject.SetActive(true);
            if (cell.image != null)
            {
                cell.image.sprite = seen ? sprite : null;
                cell.image.enabled = seen;
            }
            if (cell.placeholder != null)
                cell.placeholder.SetActive(!seen);
            if (cell.button == null)
                return;
            cell.button.interactable = seen;
            cell.button.onClick.RemoveAllListeners();
            if (seen)
                cell.button.onClick.AddListener(() => View(seenIndex));
        }

        private void View(int seenIndex)
        {
            _viewing = seenIndex;
            ShowViewed();
            WireArrows();
            ViewRequested?.Invoke(viewerPanel);
        }

        private void Turn(int step)
        {
            if (_seen.Count < 2)
                return;
            _viewing = (_viewing + step + _seen.Count) % _seen.Count;
            ShowViewed();
        }

        private void ShowViewed()
        {
            if (viewerImage != null)
                viewerImage.sprite = _seen[_viewing];
        }

        private void WireArrows()
        {
            bool several = _seen.Count > 1;
            if (previousButton != null)
                previousButton.gameObject.SetActive(several);
            if (nextButton != null)
                nextButton.gameObject.SetActive(several);
            if (_arrowsWired)
                return;
            _arrowsWired = true;
            if (previousButton != null)
                previousButton.onClick.AddListener(ViewPrevious);
            if (nextButton != null)
                nextButton.onClick.AddListener(ViewNext);
        }
    }
}

using System;
using System.Collections.Generic;
using NovelForge.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    // The CG gallery: a grid of every CG in the library, in library order. A CG seen in any playthrough shows its picture
    // and opens full screen; any other shows a placeholder and takes no clicks.
    public class GalleryView : MonoBehaviour
    {
        [SerializeField] internal BackgroundLibrary library;
        [SerializeField] internal RectTransform content;
        [SerializeField] internal GalleryCellView cellTemplate;
        [SerializeField] internal NovelPanel viewerPanel;
        [SerializeField] internal Image viewerImage;

        private readonly List<GalleryCellView> _cells = new();

        // NovelFlow opens the panel it carries.
        public event Action<NovelPanel> ViewRequested;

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
            int used = 0;
            foreach (BackgroundLibrary.Entry entry in library.Cgs)
            {
                if (entry.sprite == null)
                    continue;
                if (used == _cells.Count)
                    _cells.Add(Instantiate(cellTemplate, content));
                Fill(_cells[used], entry.sprite, progress != null && progress.HasSeenCg(entry.id));
                used++;
            }
            for (int i = used; i < _cells.Count; i++)
                _cells[i].gameObject.SetActive(false);
        }

        private void Fill(GalleryCellView cell, Sprite sprite, bool seen)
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
                cell.button.onClick.AddListener(() => View(sprite));
        }

        private void View(Sprite sprite)
        {
            if (viewerImage != null)
                viewerImage.sprite = sprite;
            ViewRequested?.Invoke(viewerPanel);
        }
    }
}

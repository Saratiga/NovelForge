using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    // One CG in the gallery grid: its picture once seen, a placeholder before.
    public class GalleryCellView : MonoBehaviour
    {
        [SerializeField] internal Button button;
        [SerializeField] internal Image image;
        [SerializeField] internal GameObject placeholder;
    }
}

using System;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    // A screen NovelFlow stacks over the title or the story. The flow shows and hides it; this says when.
    public class NovelPanel : MonoBehaviour
    {
        [SerializeField] internal Button closeButton;

        // When the panel enters the stack and when it leaves; not when a panel above it comes and goes.
        public event Action Opened;
        public event Action Closed;

        internal void NotifyOpened() => Opened?.Invoke();

        internal void NotifyClosed() => Closed?.Invoke();
    }
}

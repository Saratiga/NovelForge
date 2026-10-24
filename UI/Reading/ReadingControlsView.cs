using NovelForge.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    // Auto and skip toggles and a history button; any of them may be left unassigned. The toggles follow the
    // reading mode, so skip goes dark when it stops by itself at an unread line or a choice.
    public class ReadingControlsView : MonoBehaviour
    {
        [SerializeField] internal Toggle autoToggle;
        [SerializeField] internal Toggle skipToggle;
        [SerializeField] internal Button historyButton;
        [SerializeField] internal HistoryView history;

        private ReadingState _state;
        private bool _wired;

        public void Bind(ReadingState state)
        {
            if (_state != null)
                _state.ModeChanged -= OnModeChanged;
            _state = state;
            if (_state != null)
                _state.ModeChanged += OnModeChanged;
            Wire();
            OnModeChanged(_state?.Mode ?? ReadingMode.Normal);
        }

        private void OnDestroy()
        {
            if (_state != null)
                _state.ModeChanged -= OnModeChanged;
        }

        private void Wire()
        {
            if (_wired)
                return;
            _wired = true;
            if (autoToggle != null)
                autoToggle.onValueChanged.AddListener(on => SetMode(on, ReadingMode.Auto));
            if (skipToggle != null)
                skipToggle.onValueChanged.AddListener(on => SetMode(on, ReadingMode.Skip));
            if (historyButton != null)
                historyButton.onClick.AddListener(() => { if (history != null) history.Open(); });
        }

        private void SetMode(bool on, ReadingMode mode)
        {
            if (_state == null)
                return;
            if (on)
                _state.Mode = mode;
            else if (_state.Mode == mode)
                _state.Mode = ReadingMode.Normal;
        }

        private void OnModeChanged(ReadingMode mode)
        {
            if (autoToggle != null)
                autoToggle.SetIsOnWithoutNotify(mode == ReadingMode.Auto);
            if (skipToggle != null)
                skipToggle.SetIsOnWithoutNotify(mode == ReadingMode.Skip);
        }
    }
}

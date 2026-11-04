using System;
using NovelForge.Runtime;
using UnityEngine;

namespace NovelForge.UI
{
    // Desktop reading keys: Ctrl held skips, the wheel up opens history, Esc or the wheel down at its end closes it.
    // Reads the Input Manager or the Input System package, whichever the project has on (see DesktopKeys); without them it does nothing.
    public class ReadingKeyboardInput : MonoBehaviour
    {
        [SerializeField] internal HistoryView history;
        // Off when the game's own Back handling (Esc) already closes history, so one press does not do both.
        [SerializeField] internal bool escapeClosesHistory = true;

        internal Func<bool> CtrlHeld = DesktopKeys.CtrlHeld;
        internal Func<bool> EscapeDown = DesktopKeys.EscapeDown;
        internal Func<float> Wheel = DesktopKeys.Wheel;

        private ReadingState _state;
        private bool _ctrlWasHeld;
        private bool _ctrlStartedSkip;
        private bool _wasAtBottom;

        public void Bind(ReadingState state)
        {
            _state = state;
            _ctrlStartedSkip = false;
        }

        private void OnEnable() => DesktopKeys.WarnIfUnavailable();

        private void Update() => Tick();

        internal void Tick()
        {
            bool historyOpen = history != null && history.IsOpen;
            TickCtrl(historyOpen);
            TickHistory(historyOpen);
            _wasAtBottom = history != null && history.IsOpen && history.AtBottom;
        }

        private void TickCtrl(bool historyOpen)
        {
            bool held = CtrlHeld();
            if (_state != null && !historyOpen)
            {
                if (held && !_ctrlWasHeld)
                {
                    _state.Mode = ReadingMode.Skip;
                    _ctrlStartedSkip = true;
                }
                else if (!held && _ctrlWasHeld && _ctrlStartedSkip)
                {
                    // Only undo our own skip: if it stopped by itself and the player chose another mode, keep that.
                    if (_state.Mode == ReadingMode.Skip)
                        _state.Mode = ReadingMode.Normal;
                }
            }
            if (!held)
                _ctrlStartedSkip = false;
            _ctrlWasHeld = held;
        }

        private void TickHistory(bool historyOpen)
        {
            if (history == null)
                return;
            float wheel = Wheel();
            if (!historyOpen)
            {
                if (wheel > 0f)
                    history.Open();
                return;
            }

            // Closing needs a wheel-down that starts at the end, so the tick that first reaches it only scrolls.
            if ((escapeClosesHistory && EscapeDown()) || (wheel < 0f && _wasAtBottom && history.AtBottom))
                history.Close();
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        private static bool DefaultCtrlHeld() => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        private static bool DefaultEscapeDown() => Input.GetKeyDown(KeyCode.Escape);
        private static float DefaultWheel() => Input.mouseScrollDelta.y;
#else
        private static bool DefaultCtrlHeld() => false;
        private static bool DefaultEscapeDown() => false;
        private static float DefaultWheel() => 0f;
#endif
    }
}

using UnityEngine;
#if !ENABLE_LEGACY_INPUT_MANAGER && ENABLE_INPUT_SYSTEM && NOVELFORGE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace NovelForge.UI
{
    // The desktop keys of the package, read from whichever input handling the project has switched on: the Input
    // Manager when it is on, otherwise the Input System package.
    internal static class DesktopKeys
    {
        private static bool _warned;

        internal static void WarnIfUnavailable()
        {
            if (Available || _warned)
                return;
            _warned = true;
            Debug.LogWarning("NovelForge: this project has neither the Input Manager nor the Input System package, so keyboard shortcuts do not work.");
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        internal const bool Available = true;
        internal static bool CtrlHeld() => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        internal static bool EscapeDown() => Input.GetKeyDown(KeyCode.Escape);
        internal static bool F5Down() => Input.GetKeyDown(KeyCode.F5);
        internal static bool F9Down() => Input.GetKeyDown(KeyCode.F9);
        internal static bool HDown() => Input.GetKeyDown(KeyCode.H);
        internal static bool LeftDown() => Input.GetKeyDown(KeyCode.LeftArrow);
        internal static bool PageUpDown() => Input.GetKeyDown(KeyCode.PageUp);
        internal static bool RightDown() => Input.GetKeyDown(KeyCode.RightArrow);
        internal static float Wheel() => Input.mouseScrollDelta.y;
#elif ENABLE_INPUT_SYSTEM && NOVELFORGE_INPUT_SYSTEM
        internal const bool Available = true;
        internal static bool CtrlHeld() => Keyboard.current != null && Keyboard.current.ctrlKey.isPressed;
        internal static bool EscapeDown() => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        internal static bool F5Down() => Keyboard.current != null && Keyboard.current.f5Key.wasPressedThisFrame;
        internal static bool F9Down() => Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame;
        internal static bool HDown() => Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame;
        internal static bool LeftDown() => Keyboard.current != null && Keyboard.current.leftArrowKey.wasPressedThisFrame;
        internal static bool PageUpDown() => Keyboard.current != null && Keyboard.current.pageUpKey.wasPressedThisFrame;
        internal static bool RightDown() => Keyboard.current != null && Keyboard.current.rightArrowKey.wasPressedThisFrame;
        // Only the sign matters to the callers; the size of a notch differs between input handling and versions.
        internal static float Wheel() => Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
#else
        internal const bool Available = false;
        internal static bool CtrlHeld() => false;
        internal static bool EscapeDown() => false;
        internal static bool F5Down() => false;
        internal static bool F9Down() => false;
        internal static bool HDown() => false;
        internal static bool LeftDown() => false;
        internal static bool PageUpDown() => false;
        internal static bool RightDown() => false;
        internal static float Wheel() => 0f;
#endif
    }
}

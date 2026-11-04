using NUnit.Framework;
#if !ENABLE_LEGACY_INPUT_MANAGER && ENABLE_INPUT_SYSTEM && NOVELFORGE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace NovelForge.UI.Tests
{
    public class DesktopKeysTests
    {
        [Test]
        public void WithInputHandlingInTheProject_TheKeysAreAvailable()
        {
            Assert.That(DesktopKeys.Available, Is.True);
        }

        // Needs a project on the Input System package alone; TestProject~ is on the Input Manager, so this runs in a copy.
#if !ENABLE_LEGACY_INPUT_MANAGER && ENABLE_INPUT_SYSTEM && NOVELFORGE_INPUT_SYSTEM
        private Keyboard _keyboard;
        private Mouse _mouse;

        [SetUp]
        public void SetUp()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _mouse.MakeCurrent();
        }

        [TearDown]
        public void TearDown()
        {
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_mouse);
        }

        private void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));
            InputSystem.Update();
        }

        [Test]
        public void InputSystem_CtrlHeld()
        {
            Assert.That(DesktopKeys.CtrlHeld(), Is.False);

            Press(Key.LeftCtrl);

            Assert.That(DesktopKeys.CtrlHeld(), Is.True);
        }

        [Test]
        public void InputSystem_TheWheel()
        {
            InputSystem.QueueStateEvent(_mouse, new MouseState { scroll = new UnityEngine.Vector2(0f, 120f) });
            InputSystem.Update();

            Assert.That(DesktopKeys.Wheel(), Is.GreaterThan(0f));
        }
#endif
    }
}

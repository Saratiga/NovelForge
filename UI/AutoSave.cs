using UnityEngine;

namespace NovelForge.UI
{
    // Writes one slot, overwritten each time: before every choice, and when the application is paused or quits while
    // a story is running. Android may kill a backgrounded game without another callback, so the pause save is what
    // "Continue" comes back to. The title and the load screen never autosave.
    public class AutoSave : MonoBehaviour
    {
        [SerializeField] internal NovelRunner runner;
        [SerializeField] internal string slotId = "auto";

        private NovelSaves _saves;
        private NovelRunner _subscribed;

        public void Bind(NovelSaves saves)
        {
            _saves = saves;
            if (_subscribed != null)
                _subscribed.BeforeChoice -= SaveNow;
            _subscribed = runner;
            if (_subscribed != null)
                _subscribed.BeforeChoice += SaveNow;
        }

        private void OnDestroy()
        {
            if (_subscribed != null)
                _subscribed.BeforeChoice -= SaveNow;
        }

        internal void OnApplicationPause(bool paused)
        {
            if (paused)
                SaveIfRunning();
        }

        internal void OnApplicationQuit() => SaveIfRunning();

        private void SaveIfRunning()
        {
            if (runner != null && runner.IsRunning)
                SaveNow();
        }

        private void SaveNow() => _saves?.Save(slotId);
    }
}

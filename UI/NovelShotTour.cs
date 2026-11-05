using System;
using System.Collections;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    // A check of the layout at any window size, with no clicks: "Game.exe -nf-shots <folder> -screen-width 1280
    // -screen-height 720" saves the title, the gallery (with CGs in the library), a scene and the history panel over it as
    // <shot>-<width>x<height>.png, then quits. Exit code 0 means every picture is there. It plays like a player: it writes
    // an autosave and read marks. Without the flag it does nothing.
    public class NovelShotTour : MonoBehaviour
    {
        private const string Flag = "-nf-shots";

        [SerializeField] internal NovelFlow flow;
        [SerializeField] internal Button advance;
        [SerializeField] internal TMP_Text nameText;

        [Tooltip("The name on the line to take the scene picture at. Empty means the first line with a name.")]
        public string speaker;

        internal float startSeconds = 2f, settleSeconds = 1f, lineSeconds = 3f, stepSeconds = 0.5f, timeoutSeconds = 120f;
        internal Action AdvanceAction;
        internal Action<string> Capturer = path => ScreenCapture.CaptureScreenshot(path);
        internal Action<int> QuitAction = Application.Quit;

        private string _folder;

        // The argument after the flag; null without the flag or when another flag follows it.
        public static string FolderFromArgs(string[] args)
        {
            int at = Array.IndexOf(args, Flag);
            return at >= 0 && at + 1 < args.Length && !args[at + 1].StartsWith("-", StringComparison.Ordinal) ? args[at + 1] : null;
        }

        // A tour run checks the size on its command line; the player's full-screen setting must not replace it.
        internal static bool KeepsTheWindow(string[] args) => FolderFromArgs(args) != null;

        private void Start()
        {
            string folder = FolderFromArgs(Environment.GetCommandLineArgs());
            if (folder != null)
                Begin(folder);
        }

        internal void Begin(string folder)
        {
            _folder = folder;
            AdvanceAction ??= () => advance.onClick.Invoke();
            // Coroutines stop while the window is behind another one unless the player keeps running.
            Application.runInBackground = true;
            StartCoroutine(Run());
        }

        // Always quits, so a script running the tour never hangs.
        private IEnumerator Run()
        {
            int exitCode = 1;
            try
            {
                Directory.CreateDirectory(_folder);
                yield return Wait(startSeconds);
                bool shot = false;
                yield return Shoot("title", done => shot = done);
                if (!shot)
                    yield break;

                if (flow.galleryPanel != null && flow.galleryView != null && flow.galleryView.HasCgs)
                {
                    flow.Open(flow.galleryPanel);
                    yield return Wait(settleSeconds);
                    yield return Shoot("gallery", done => shot = done);
                    flow.Close();
                    if (!shot)
                        yield break;
                }

                flow.NewGame();
                float end = Time.realtimeSinceStartup + timeoutSeconds;
                while (!Reached() && !flow.IsOnTitle && Time.realtimeSinceStartup < end)
                {
                    Step();
                    yield return Wait(stepSeconds);
                }
                if (!Reached())
                {
                    string wanted = string.IsNullOrEmpty(speaker) ? "any named speaker" : $"'{speaker}'";
                    Debug.LogError($"NovelForge: the screenshot tour never reached a line by {wanted}; no scene picture.");
                    yield break;
                }

                // The actor fades in and the line types out.
                yield return Wait(lineSeconds);
                yield return Shoot("scene", done => shot = done);
                if (!shot)
                    yield break;

                flow.history.Open();
                yield return Wait(settleSeconds);
                yield return Shoot("history", done => shot = done);
                flow.history.Close();
                if (shot)
                    exitCode = 0;
            }
            finally
            {
                QuitAction(exitCode);
            }
        }

        private bool Reached() =>
            nameText.gameObject.activeInHierarchy && !string.IsNullOrEmpty(nameText.text) &&
            (string.IsNullOrEmpty(speaker) || nameText.text == speaker);

        // The first option of a choice on screen, otherwise the next line.
        private void Step()
        {
            Button[] options = flow.runner.choices != null ? flow.runner.choices.optionButtons : null;
            if (options != null)
            {
                foreach (Button option in options)
                {
                    if (option != null && option.gameObject.activeInHierarchy)
                    {
                        option.onClick.Invoke();
                        return;
                    }
                }
            }
            AdvanceAction();
        }

        // The picture is written at the end of a frame, so it is looked for after a wait.
        private IEnumerator Shoot(string shot, Action<bool> done)
        {
            string path = Path.Combine(_folder, $"{shot}-{Screen.width}x{Screen.height}.png");
            // Caught here: an exception in a nested coroutine would leave the one that waits on it hanging, with no quit.
            try
            {
                // A picture from an earlier run must not pass for this one.
                File.Delete(path);
                Capturer(path);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                done(false);
                yield break;
            }
            yield return Wait(settleSeconds);
            bool written = File.Exists(path);
            if (!written)
                Debug.LogError($"NovelForge: the screenshot tour got no picture for '{shot}' at {path}. A batch run with -nographics has none to take.");
            done(written);
        }

        private static WaitForSecondsRealtime Wait(float seconds) => new(seconds);
    }
}

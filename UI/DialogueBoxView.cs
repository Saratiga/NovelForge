using System.Collections;
using NovelForge.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NovelForge.UI
{
    public class DialogueBoxView : MonoBehaviour
    {
        [SerializeField] internal TMP_Text nameText;
        [SerializeField] internal GameObject namePlate;
        [SerializeField] internal TMP_Text bodyText;
        [SerializeField] internal Button advanceButton;
        [SerializeField] internal float secondsPerCharacter = 0.02f;
        [SerializeField] internal float autoDelaySeconds = 1f;
        [SerializeField] internal float autoSecondsPerCharacter = 0.04f;
        [SerializeField] internal float skipLineSeconds = 0.05f;

        // Its own Unity clock, never the runner's skipping one, so a skipped line still shows for skipLineSeconds.
        internal IDeltaTimeSource TimeSource = new UnityDeltaTimeSource();
        internal IAdvanceInputSource AdvanceInput;
        internal ReadingState Reading;

        internal void Awake()
        {
            if (AdvanceInput == null && advanceButton != null)
                AdvanceInput = new ButtonAdvanceInputSource(advanceButton);
        }

        // Typing and auto timings from the player's settings; they replace the values set in the Inspector.
        public void ApplySpeeds(float secondsPerCharacter, float autoDelaySeconds, float autoSecondsPerCharacter)
        {
            this.secondsPerCharacter = secondsPerCharacter;
            this.autoDelaySeconds = autoDelaySeconds;
            this.autoSecondsPerCharacter = autoSecondsPerCharacter;
        }

        public void ResetView()
        {
            if (nameText != null)
                nameText.text = string.Empty;
            if (bodyText != null)
                bodyText.text = string.Empty;
        }

        public IEnumerator ShowText(string speakerName, Color nameColor, string text, bool alreadyRead = false, float voiceSeconds = 0f)
        {
            if (nameText == null || bodyText == null)
            {
                Debug.LogError("NovelForge: DialogueBoxView is missing nameText/bodyText — skipping.");
                yield break;
            }

            nameText.text = speakerName;
            if (namePlate != null)
                namePlate.SetActive(!string.IsNullOrEmpty(speakerName));
            nameText.color = nameColor;

            if (AdvanceInput == null)
            {
                Debug.LogError("NovelForge: DialogueBoxView has no advance input wired — showing full text without waiting.");
                bodyText.text = text;
                yield break;
            }

            // A click made before this line started (during a fade, or between commands) was meant for
            // nothing on screen; acting on it would skip the line unseen. In auto or skip it was meant to stop
            // the mode, so it does that instead of being dropped.
            if (Mode != ReadingMode.Normal && AdvanceInput.ConsumeAdvanceRequest())
                StopMode();
            (AdvanceInput as IDiscardableAdvanceInput)?.DiscardPending();

            // Skip stops at the first line it may not pass.
            if (Mode == ReadingMode.Skip && !MaySkip(alreadyRead))
                Reading.Mode = ReadingMode.Normal;

            // How long the line took to type; the voice started when the line did, so this much of it is over.
            float typingSeconds = 0f;
            if (secondsPerCharacter <= 0f || Mode == ReadingMode.Skip)
            {
                bodyText.text = text;
            }
            else
            {
                bodyText.text = string.Empty;
                float t = 0f;
                int shown = 0;
                while (shown < text.Length)
                {
                    t += TimeSource.DeltaTime;
                    int target = Mathf.Min(text.Length, Mathf.FloorToInt(t / secondsPerCharacter));
                    if (target > shown)
                    {
                        shown = target;
                        bodyText.text = text.Substring(0, shown);
                    }

                    if (shown >= text.Length)
                        break;

                    if (AdvanceInput.ConsumeAdvanceRequest())
                    {
                        // A click while auto or skip runs stops the mode; either way it completes the line.
                        StopMode();
                        bodyText.text = text;
                        break;
                    }

                    if (Mode == ReadingMode.Skip && MaySkip(alreadyRead))
                        break;

                    yield return null;
                }

                typingSeconds = t;
                bodyText.text = text;
            }

            // The complete line waits for a click in Normal, for its reading time in Auto, for skipLineSeconds in
            // Skip. The mode may change while it waits (a toggle, Ctrl), so it is read every frame.
            float voiceLeft = Mathf.Max(0f, voiceSeconds - typingSeconds);
            float waited = 0f;
            while (true)
            {
                ReadingMode mode = Mode;
                if (AdvanceInput.ConsumeAdvanceRequest())
                {
                    if (mode == ReadingMode.Normal)
                        yield break;
                    // Stopping a mode must not also jump a line.
                    StopMode();
                    waited = 0f;
                }
                else if (mode == ReadingMode.Skip && !MaySkip(alreadyRead))
                {
                    Reading.Mode = ReadingMode.Normal;
                }
                else if (mode != ReadingMode.Normal)
                {
                    waited += TimeSource.DeltaTime;
                    float due = mode == ReadingMode.Skip
                        ? skipLineSeconds
                        : autoDelaySeconds + Mathf.Max(autoSecondsPerCharacter * text.Length, voiceLeft);
                    if (waited >= due)
                        yield break;
                }
                else
                {
                    waited = 0f;
                }

                yield return null;
            }
        }

        public IEnumerator ShowText(string speakerName, Color nameColor, ResolvedText text, bool alreadyRead = false, float voiceSeconds = 0f)
        {
            yield return ShowText(speakerName, nameColor, text.Text, alreadyRead, voiceSeconds);
        }

        private ReadingMode Mode => Reading?.Mode ?? ReadingMode.Normal;

        private bool MaySkip(bool alreadyRead) => alreadyRead || (Reading != null && Reading.SkipUnread);

        private void StopMode()
        {
            if (Reading != null)
                Reading.Mode = ReadingMode.Normal;
        }
    }
}

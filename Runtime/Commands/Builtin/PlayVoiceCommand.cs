using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "voice <id>" — a one-shot voice outside any line: it plays until it ends, a voiced line
    // starts, or the run stops; lines without their own voice let it finish.
    public class PlayVoiceCommand : Command
    {
        private readonly string _clipId;

        public PlayVoiceCommand(string clipId) => _clipId = clipId;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (context.Audio == null)
            {
                Debug.LogError("NovelForge: no IAudioPresenter wired — skipping voice.");
                yield break;
            }
            // Skipping fires effects many times a second; silence beats a din.
            if (context.Reading?.Mode == ReadingMode.Skip)
                yield break;
            context.Audio.PlayVoice(_clipId);
            yield break;
        }
    }
}

using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class PlaySfxCommand : Command
    {
        private readonly string _clipId;

        public PlaySfxCommand(string clipId) => _clipId = clipId;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (context.Audio == null)
            {
                Debug.LogError("NovelForge: no IAudioPresenter wired — skipping sfx.");
                yield break;
            }
            // Skipping fires effects many times a second; silence beats a din.
            if (context.Reading?.Mode == ReadingMode.Skip)
                yield break;
            yield return context.Audio.PlaySfx(_clipId);
        }
    }
}

using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "music <id>" crossfades to a track; "music stop" fades the current track out.
    public class PlayMusicCommand : Command
    {
        public const string StopKeyword = "stop";

        private readonly string _trackId;

        public PlayMusicCommand(string trackId) => _trackId = trackId;

        private bool IsStop => _trackId == StopKeyword;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            context.Scene.Music = IsStop ? null : _trackId;
            if (context.Audio == null)
            {
                Debug.LogError("NovelForge: no IAudioPresenter wired — skipping music.");
                yield break;
            }
            yield return IsStop ? context.Audio.StopMusic() : context.Audio.PlayMusic(_trackId);
        }
    }
}

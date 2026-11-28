using System.Collections;

namespace NovelForge.Runtime
{
    public interface IAudioPresenter
    {
        IEnumerator PlayMusic(string trackId);
        IEnumerator StopMusic();
        IEnumerator PlaySfx(string clipId);
        // A line's own voice, started as the line shows; the clip's length in seconds, 0 when
        // there is no clip. Never blocks.
        float PlayLineVoice(string clipId);
        // The 'voice' command's one-shot: plays until it ends or a line voice starts.
        void PlayVoice(string clipId);
        // Ends the previous line's voice; a 'voice' command's clip plays on.
        void StopLineVoice();
    }
}

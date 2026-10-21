using System.Collections;

namespace NovelForge.Runtime
{
    public interface IAudioPresenter
    {
        IEnumerator PlayMusic(string trackId);
        IEnumerator StopMusic();
        IEnumerator PlaySfx(string clipId);
    }
}

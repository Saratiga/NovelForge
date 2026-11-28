using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime.Tests
{
    public class RecordingAudioPresenter : IAudioPresenter
    {
        public readonly List<string> MusicCalls = new();
        public readonly List<string> SfxCalls = new();

        public IEnumerator PlayMusic(string trackId)
        {
            MusicCalls.Add(trackId);
            yield break;
        }

        public int StopCount;

        public IEnumerator StopMusic()
        {
            StopCount++;
            yield break;
        }

        public IEnumerator PlaySfx(string clipId)
        {
            SfxCalls.Add(clipId);
            yield break;
        }

        public readonly List<string> LineVoiceCalls = new();
        // What PlayLineVoice answers, so a test can make a clip of any length.
        public float LineVoiceLength;
        public readonly List<string> VoiceCalls = new();
        public int StopLineVoiceCount;

        public float PlayLineVoice(string clipId)
        {
            LineVoiceCalls.Add(clipId);
            return LineVoiceLength;
        }

        public void PlayVoice(string clipId) => VoiceCalls.Add(clipId);

        public void StopLineVoice() => StopLineVoiceCount++;
    }
}

using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    public class AudioPresenter : MonoBehaviour, IAudioPresenter
    {
        [SerializeField] internal AudioLibrary library;
        [SerializeField] internal AudioSource musicSourceA;
        [SerializeField] internal AudioSource musicSourceB;
        [SerializeField] internal float musicCrossfadeSeconds = 1f;
        [SerializeField] internal Transform sfxVoiceParent;

        private readonly System.Collections.Generic.List<AudioSource> _sfxPool = new();
        private readonly System.Collections.Generic.HashSet<AudioSource> _busySfxSources = new();

        internal System.Collections.Generic.IReadOnlyList<AudioSource> SfxVoicesForTesting => _sfxPool;

        internal IDeltaTimeSource TimeSource = new UnityDeltaTimeSource();

        private AudioSource _activeMusicSource;
        private int _musicFadeGeneration;

        public IEnumerator PlayMusic(string trackId)
        {
            if (library == null)
            {
                Debug.LogError("NovelForge: AudioPresenter is missing library — skipping music.");
                yield break;
            }

            if (!library.TryGetMusicClip(trackId, out var clip))
            {
                Debug.LogError($"NovelForge: no music clip registered for id '{trackId}' — skipping.");
                yield break;
            }

            if (musicSourceA == null || musicSourceB == null)
            {
                Debug.LogError("NovelForge: AudioPresenter is missing musicSourceA/musicSourceB — skipping music.");
                yield break;
            }

            int generation = ++_musicFadeGeneration;

            _activeMusicSource ??= musicSourceA;
            var from = _activeMusicSource;
            var to = _activeMusicSource == musicSourceA ? musicSourceB : musicSourceA;
            to.clip = clip;
            to.volume = 0f;
            to.Play();

            // Starts from the current volume, not 1: a 'music stop' fade may have been interrupted midway.
            float fromStartVolume = from.volume;
            float t = 0f;
            while (t < musicCrossfadeSeconds)
            {
                t += TimeSource.DeltaTime;
                float ratio = Mathf.Clamp01(t / musicCrossfadeSeconds);
                to.volume = ratio;
                from.volume = fromStartVolume * (1f - ratio);
                yield return null;
                if (generation != _musicFadeGeneration)
                    yield break;
            }

            if (generation != _musicFadeGeneration)
                yield break;

            to.volume = 1f;
            from.Stop();
            from.volume = 1f;
            _activeMusicSource = to;
        }

        public IEnumerator StopMusic()
        {
            if (musicSourceA == null || musicSourceB == null)
            {
                Debug.LogError("NovelForge: AudioPresenter is missing musicSourceA/musicSourceB — skipping music stop.");
                yield break;
            }

            int generation = ++_musicFadeGeneration;
            if (!musicSourceA.isPlaying && !musicSourceB.isPlaying)
                yield break;

            float startA = musicSourceA.volume;
            float startB = musicSourceB.volume;
            float t = 0f;
            while (t < musicCrossfadeSeconds)
            {
                t += TimeSource.DeltaTime;
                float remaining = 1f - Mathf.Clamp01(t / musicCrossfadeSeconds);
                musicSourceA.volume = startA * remaining;
                musicSourceB.volume = startB * remaining;
                yield return null;
                if (generation != _musicFadeGeneration)
                    yield break;
            }

            foreach (var source in new[] { musicSourceA, musicSourceB })
            {
                source.Stop();
                source.volume = 1f;
            }
        }

        public IEnumerator PlaySfx(string clipId)
        {
            if (library == null)
            {
                Debug.LogError("NovelForge: AudioPresenter is missing library — skipping sfx.");
                yield break;
            }

            if (!library.TryGetSfxClip(clipId, out var clip))
            {
                Debug.LogError($"NovelForge: no sfx clip registered for id '{clipId}' — skipping.");
                yield break;
            }

            var source = AcquireSfxVoice();
            source.clip = clip;
            source.Play();

            float elapsed = 0f;
            while (elapsed < clip.length)
            {
                elapsed += TimeSource.DeltaTime;
                yield return null;
            }

            source.Stop();
            _busySfxSources.Remove(source);
        }

        public void ResetView()
        {
            _musicFadeGeneration++;
            _activeMusicSource = null;
            foreach (var source in new[] { musicSourceA, musicSourceB })
            {
                if (source == null)
                    continue;
                source.Stop();
                source.clip = null;
                source.volume = 1f;
            }
            foreach (var voice in _sfxPool)
                voice.Stop();
            _busySfxSources.Clear();
        }

        private AudioSource AcquireSfxVoice()
        {
            foreach (var source in _sfxPool)
            {
                if (!_busySfxSources.Contains(source))
                {
                    _busySfxSources.Add(source);
                    return source;
                }
            }

            var parent = sfxVoiceParent != null ? sfxVoiceParent : transform;
            var voiceObject = new GameObject($"SfxVoice_{_sfxPool.Count}");
            voiceObject.transform.SetParent(parent);
            var voice = voiceObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            _sfxPool.Add(voice);
            _busySfxSources.Add(voice);
            return voice;
        }

        private void OnDisable()
        {
            foreach (var source in _sfxPool)
                source.Stop();
            _busySfxSources.Clear();
        }
    }
}

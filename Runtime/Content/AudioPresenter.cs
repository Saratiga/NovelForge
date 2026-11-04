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
        // Bumped whenever the voices are stopped: a sound that was cut off leaves its voice to whoever has it now.
        private int _sfxGeneration;
        // The track whose crossfade ran to its end and that nothing has changed since; a fade cut short leaves it null.
        private string _steadyTrack;
        // Fade level of each music source, 0..1; the source plays at level × MusicVolume.
        private float _levelA = 1f;
        private float _levelB = 1f;
        private float _musicVolume = 1f;
        private float _sfxVolume = 1f;

        // The player's music volume, 0..1. A change is heard at once, also in the middle of a fade.
        public float MusicVolume
        {
            get => _musicVolume;
            set
            {
                _musicVolume = Mathf.Clamp01(value);
                ApplyLevel(musicSourceA, _levelA);
                ApplyLevel(musicSourceB, _levelB);
            }
        }

        // The player's sound effect volume, 0..1, applied to every voice, playing or not.
        public float SfxVolume
        {
            get => _sfxVolume;
            set
            {
                _sfxVolume = Mathf.Clamp01(value);
                foreach (var voice in _sfxPool)
                {
                    if (voice != null)
                        voice.volume = _sfxVolume;
                }
            }
        }

        // True when this track plays at full level with no fade under way, so it can be left alone.
        internal bool IsSteadyOn(string trackId) => trackId != null && trackId == _steadyTrack;

        public IEnumerator PlayMusic(string trackId)
        {
            _steadyTrack = null;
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
            SetLevel(to, 0f);
            to.Play();

            // Starts from the current level, not 1: a 'music stop' fade may have been interrupted midway.
            float fromStartLevel = LevelOf(from);
            float t = 0f;
            while (t < musicCrossfadeSeconds)
            {
                t += TimeSource.DeltaTime;
                float ratio = Mathf.Clamp01(t / musicCrossfadeSeconds);
                SetLevel(to, ratio);
                SetLevel(from, fromStartLevel * (1f - ratio));
                yield return null;
                if (generation != _musicFadeGeneration)
                    yield break;
            }

            if (generation != _musicFadeGeneration)
                yield break;

            SetLevel(to, 1f);
            from.Stop();
            SetLevel(from, 1f);
            _activeMusicSource = to;
            _steadyTrack = trackId;
        }

        public IEnumerator StopMusic()
        {
            _steadyTrack = null;
            if (musicSourceA == null || musicSourceB == null)
            {
                Debug.LogError("NovelForge: AudioPresenter is missing musicSourceA/musicSourceB — skipping music stop.");
                yield break;
            }

            int generation = ++_musicFadeGeneration;
            if (!musicSourceA.isPlaying && !musicSourceB.isPlaying)
                yield break;

            float startA = _levelA;
            float startB = _levelB;
            float t = 0f;
            while (t < musicCrossfadeSeconds)
            {
                t += TimeSource.DeltaTime;
                float remaining = 1f - Mathf.Clamp01(t / musicCrossfadeSeconds);
                SetLevel(musicSourceA, startA * remaining);
                SetLevel(musicSourceB, startB * remaining);
                yield return null;
                if (generation != _musicFadeGeneration)
                    yield break;
            }

            foreach (var source in new[] { musicSourceA, musicSourceB })
            {
                source.Stop();
                SetLevel(source, 1f);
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

            int generation = _sfxGeneration;
            var source = AcquireSfxVoice();
            source.clip = clip;
            source.volume = _sfxVolume;
            source.Play();

            float elapsed = 0f;
            while (elapsed < clip.length)
            {
                elapsed += TimeSource.DeltaTime;
                yield return null;
                if (generation != _sfxGeneration)
                    yield break;
            }

            if (source != null)
                source.Stop();
            _busySfxSources.Remove(source);
        }

        public void ResetView()
        {
            _steadyTrack = null;
            _musicFadeGeneration++;
            _activeMusicSource = null;
            foreach (var source in new[] { musicSourceA, musicSourceB })
            {
                if (source == null)
                    continue;
                source.Stop();
                source.clip = null;
                SetLevel(source, 1f);
            }
            StopSfx();
        }

        // Silences every sound effect and frees its voice; the music goes on.
        internal void StopSfx()
        {
            _sfxGeneration++;
            foreach (var voice in _sfxPool)
            {
                if (voice != null)
                    voice.Stop();
            }
            _busySfxSources.Clear();
        }

        private float LevelOf(AudioSource source) => source == musicSourceA ? _levelA : _levelB;

        private void SetLevel(AudioSource source, float level)
        {
            if (source == musicSourceA)
                _levelA = level;
            else
                _levelB = level;
            ApplyLevel(source, level);
        }

        private void ApplyLevel(AudioSource source, float level)
        {
            if (source != null)
                source.volume = level * _musicVolume;
        }

        private AudioSource AcquireSfxVoice()
        {
            _sfxPool.RemoveAll(voice => voice == null);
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

        internal void OnDisable() => StopSfx();
    }
}

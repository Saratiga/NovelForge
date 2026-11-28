using NovelForge.Runtime;
using NovelForge.UI;
using UnityEngine;

namespace NovelForge.Editor
{
    // The world-space stage behind the overlay UI: camera, backgrounds, CG, actors, effect renderers, audio.
    internal static class StageBuilder
    {
        public static readonly string[] Positions = { "left", "center", "right" };
        private static readonly float[] Fractions = { 0.22f, 0.5f, 0.78f };

        public class Result
        {
            public Camera Camera;
            public BackgroundPresenter Backgrounds;
            public ActorView[] Actors;
            public AudioPresenter Audio;
            public ScreenEffectsPresenter Effects;
        }

        public static Result Build(NovelSetup setup)
        {
            var camera = new GameObject("StageCamera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = setup.stageHeightUnits / 2f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = setup.theme.ink;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.gameObject.AddComponent<AudioListener>();
            camera.tag = "MainCamera";

            var stage = new GameObject("Stage");
            SpriteRenderer backgroundA = Renderer("BackgroundA", stage.transform, 0);
            SpriteRenderer backgroundB = Renderer("BackgroundB", stage.transform, 1);
            SpriteRenderer cg = Renderer("Cg", stage.transform, 20);
            SpriteRenderer fade = Renderer("Fade", stage.transform, 30);
            SpriteRenderer flash = Renderer("Flash", stage.transform, 31);
            var backgrounds = stage.AddComponent<BackgroundPresenter>();
            backgrounds.library = setup.backgrounds;
            backgrounds.backgroundSlotA = backgroundA;
            backgrounds.backgroundSlotB = backgroundB;
            backgrounds.cgSlot = cg;

            var actorsRoot = new GameObject("Actors").transform;
            actorsRoot.SetParent(stage.transform);
            var slots = new Transform[Positions.Length];
            var actors = new ActorView[Positions.Length];
            for (int i = 0; i < Positions.Length; i++)
            {
                SpriteRenderer renderer = Renderer(Positions[i], actorsRoot, 10);
                actors[i] = renderer.gameObject.AddComponent<ActorView>();
                actors[i].spriteRenderer = renderer;
                slots[i] = renderer.transform;
            }

            var fitter = stage.AddComponent<StageFitter>();
            fitter.stageCamera = camera;
            fitter.coverRenderers = new[] { backgroundA, backgroundB, cg, fade, flash };
            fitter.actorSlots = slots;
            fitter.actorFractions = Fractions;
            fitter.referenceHeightUnits = setup.stageHeightUnits;
            fitter.backgroundWidthUnits = setup.backgroundWidthUnits;

            var effects = stage.AddComponent<ScreenEffectsPresenter>();
            effects.fadeRenderer = fade;
            effects.flashRenderer = flash;
            effects.stageCamera = camera;
            effects.fitter = fitter;

            var audioRoot = new GameObject("Audio");
            var sfxVoices = new GameObject("SfxVoices").transform;
            sfxVoices.SetParent(audioRoot.transform);
            var audio = audioRoot.AddComponent<AudioPresenter>();
            audio.library = setup.audio;
            audio.musicSourceA = Music("MusicA", audioRoot.transform);
            audio.musicSourceB = Music("MusicB", audioRoot.transform);
            audio.sfxVoiceParent = sfxVoices;
            audio.voiceSource = Voice("Voice", audioRoot.transform);

            return new Result { Camera = camera, Backgrounds = backgrounds, Actors = actors, Audio = audio, Effects = effects };
        }

        private static SpriteRenderer Renderer(string name, Transform parent, int order)
        {
            var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(parent);
            renderer.sortingOrder = order;
            renderer.color = new Color(1f, 1f, 1f, 0f);
            return renderer;
        }

        private static AudioSource Music(string name, Transform parent)
        {
            var source = new GameObject(name).AddComponent<AudioSource>();
            source.transform.SetParent(parent);
            source.loop = true;
            source.playOnAwake = false;
            return source;
        }

        private static AudioSource Voice(string name, Transform parent)
        {
            var source = new GameObject(name).AddComponent<AudioSource>();
            source.transform.SetParent(parent);
            source.playOnAwake = false;
            return source;
        }
    }
}

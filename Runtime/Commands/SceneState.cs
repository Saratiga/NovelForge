using System;
using System.Collections;
using System.Collections.Generic;

namespace NovelForge.Runtime
{
    public class ActorState
    {
        public string CharacterId;
        public string Emotion;
        // Fraction of the visible stage width; the classic slots were 0.22/0.5/0.78.
        public float X = ActorPlacement.CenterX;
        // Floor offset as a fraction of the stage height.
        public float Y;
        // Multiplier over the auto-fit scale.
        public float Scale = 1f;
        // Sorting order offset between actors.
        public int Z;

        public ActorState Clone() => new()
        {
            CharacterId = CharacterId,
            Emotion = Emotion,
            X = X,
            Y = Y,
            Scale = Scale,
            Z = Z,
        };
    }

    // What the script has put on screen so far. Written by content commands, saved with
    // the game, and replayed through the presenters after a load.
    public class SceneState
    {
        public string Background;
        public string Cg;
        public string Music;
        // The colour 'fade out' covered the stage with, #RRGGBB; null when it is not faded. Saves made before 0.6.0 have none.
        public string Fade;
        // Keyed by character id.
        public Dictionary<string, ActorState> Actors = new();

        // Returns the character's state, creating it with the defaults when missing; the emotion and
        // the placement's set fields go over it. The state lives in Actors, so saves and rollback
        // records see the change at once.
        public ActorState UpsertActor(string characterId, string emotion, ActorPlacement placement)
        {
            Actors ??= new Dictionary<string, ActorState>();
            if (!Actors.TryGetValue(characterId, out ActorState state) || state == null)
            {
                state = new ActorState { CharacterId = characterId };
                Actors[characterId] = state;
            }
            if (!string.IsNullOrEmpty(emotion))
                state.Emotion = emotion;
            placement?.ApplyTo(state);
            return state;
        }

        // includeMusic false leaves the audio as it is: a live reload keeps a track that is already playing.
        public IEnumerator Replay(StoryContext context, Action<IEnumerator> runDetached = null, bool includeMusic = true)
        {
            // First: the background and CG fade in over time, and a faded scene must not show through meanwhile.
            ReplayFade(context);
            if (Background != null && context.Backgrounds != null)
                yield return context.Backgrounds.ShowBackground(Background);
            if (Cg != null && context.Backgrounds != null)
                yield return context.Backgrounds.ShowCg(Cg);
            if (includeMusic && Music != null && context.Audio != null)
            {
                // A music crossfade is long and nothing visual depends on it, so a host that
                // can run coroutines in parallel starts it instead of waiting for it.
                IEnumerator music = context.Audio.PlayMusic(Music);
                if (runDetached != null)
                    runDetached(music);
                else
                    yield return music;
            }
            if (context.Actors != null)
            {
                // Z first so a replay stacks the actors as saved; the id keeps the order stable.
                var actors = new List<ActorState>(Actors.Values);
                actors.Sort((a, b) => a.Z != b.Z ? a.Z.CompareTo(b.Z) : string.CompareOrdinal(a.CharacterId, b.CharacterId));
                foreach (ActorState actor in actors)
                    yield return context.Actors.ShowActor(actor);
            }
        }

        private void ReplayFade(StoryContext context)
        {
            if (Fade == null || context.Effects == null)
                return;
            if (UnityEngine.ColorUtility.TryParseHtmlString(Fade, out UnityEngine.Color color))
                context.Effects.SetFade(color);
            else
                UnityEngine.Debug.LogWarning($"NovelForge: a saved fade colour '{Fade}' is not a colour — showing the scene without it.");
        }

        public void CopyFrom(SceneState other)
        {
            Background = other?.Background;
            Cg = other?.Cg;
            Music = other?.Music;
            Fade = other?.Fade;
            Actors ??= new Dictionary<string, ActorState>();
            Actors.Clear();
            if (other?.Actors == null)
                return;
            foreach (var pair in other.Actors)
            {
                if (pair.Value != null)
                    Actors[pair.Key] = pair.Value.Clone();
            }
        }
    }
}

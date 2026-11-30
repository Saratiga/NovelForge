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
        // Keyed by position; a line without a position uses "".
        public Dictionary<string, ActorState> Actors = new();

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
            if (context.Dialogue == null)
                yield break;

            var positions = new List<string>(Actors.Keys);
            positions.Sort(string.CompareOrdinal);
            foreach (string position in positions)
            {
                ActorState actor = Actors[position];
                yield return context.Dialogue.ShowActor(actor.CharacterId, actor.Emotion, position.Length == 0 ? null : position);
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

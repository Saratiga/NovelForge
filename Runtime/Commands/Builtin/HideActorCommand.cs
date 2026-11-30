using System;
using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "hide <character>" fades that actor out; "hide left" still finds whoever stands at the
    // preset; "hide all" fades everyone. Hiding someone not on screen is a silent no-op, like
    // hiding an empty slot before.
    public class HideActorCommand : Command
    {
        public const string AllKeyword = "all";

        private readonly string _target;

        public HideActorCommand(string rawArgs)
        {
            string target = rawArgs?.Trim();
            if (string.IsNullOrEmpty(target))
                throw new ArgumentException("expected a character id, a position (e.g. 'left') or 'all'.");
            _target = target;
        }

        public string Target => _target;
        public bool HidesAll => _target == AllKeyword;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (HidesAll)
            {
                context.Scene.Actors.Clear();
                if (context.Actors == null)
                {
                    Debug.LogError("NovelForge: no IActorPresenter wired — skipping hide.");
                    yield break;
                }
                yield return context.Actors.HideAllActors();
                yield break;
            }

            string characterId = ResolveCharacterId(context);
            if (characterId == null)
                yield break;
            context.Scene.Actors.Remove(characterId);
            if (context.Actors == null)
            {
                Debug.LogError("NovelForge: no IActorPresenter wired — skipping hide.");
                yield break;
            }
            yield return context.Actors.HideActor(characterId);
        }

        // The exact character id wins; a preset name finds the actor standing at its x.
        private string ResolveCharacterId(StoryContext context)
        {
            if (context.Scene.Actors.ContainsKey(_target))
                return _target;
            float? presetX = ActorPlacement.PresetX(_target);
            if (presetX == null)
                return null;
            foreach (var pair in context.Scene.Actors)
            {
                // A null entry (SceneState.CopyFrom, a hand-edited save) must not turn a preset hide into an NRE.
                if (pair.Value == null)
                    continue;
                if (Math.Abs(pair.Value.X - presetX.Value) < 0.001f)
                    return pair.Key;
            }
            return null;
        }
    }
}

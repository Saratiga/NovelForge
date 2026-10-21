using System;
using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "hide <position>" fades out the actor in that slot; "hide all" fades out every actor.
    public class HideActorCommand : Command
    {
        public const string AllKeyword = "all";

        private readonly string _position;

        public HideActorCommand(string rawArgs)
        {
            string position = rawArgs?.Trim();
            if (string.IsNullOrEmpty(position))
                throw new ArgumentException("expected a position (e.g. 'left') or 'all'.");
            _position = position == AllKeyword ? null : position;
        }

        public string Position => _position;
        public bool HidesAll => _position == null;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (HidesAll)
                context.Scene.Actors.Clear();
            else
                context.Scene.Actors.Remove(_position);

            if (context.Dialogue == null)
            {
                Debug.LogError("NovelForge: no IDialoguePresenter wired — skipping hide.");
                yield break;
            }
            yield return HidesAll ? context.Dialogue.HideAllActors() : context.Dialogue.HideActor(_position);
        }
    }
}

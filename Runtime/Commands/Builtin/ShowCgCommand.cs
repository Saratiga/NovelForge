using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "cg <id>" fades a CG in over the background; "cg hide" fades the current CG out.
    public class ShowCgCommand : Command
    {
        public const string HideKeyword = "hide";

        private readonly string _cgId;

        public ShowCgCommand(string cgId) => _cgId = cgId;

        private bool IsHide => _cgId == HideKeyword;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            context.Scene.Cg = IsHide ? null : _cgId;
            // Seen as soon as it is shown, skipping included; a load replays the scene without this command.
            if (!IsHide)
                context.Progress?.MarkCg(_cgId);
            if (context.Backgrounds == null)
            {
                Debug.LogError("NovelForge: no IBackgroundPresenter wired — skipping CG.");
                yield break;
            }
            yield return IsHide ? context.Backgrounds.HideCg() : context.Backgrounds.ShowCg(_cgId);
        }
    }
}

using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "flash [colour] [seconds]": the stage lights up and fades back. Not saved.
    public class FlashCommand : Command
    {
        private readonly Color _color;
        private readonly float _seconds;

        public FlashCommand(string rawArgs)
        {
            (_color, _seconds) = ScreenEffectArgs.ColorAndSeconds(ScreenEffectArgs.Tokens(rawArgs), 0, Color.white);
        }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (context.Effects != null)
                yield return context.Effects.Flash(_color, _seconds);
        }
    }
}

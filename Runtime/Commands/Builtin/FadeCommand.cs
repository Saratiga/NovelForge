using System;
using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "fade out [colour] [seconds]" covers the stage; the dialogue box stays on top, so narration on black works.
    // "fade in [seconds]" brings the stage back. The fade is saved with the scene.
    public class FadeCommand : Command
    {
        private readonly bool _out;
        private readonly Color _color;
        private readonly float _seconds;

        public FadeCommand(string rawArgs)
        {
            string[] tokens = ScreenEffectArgs.Tokens(rawArgs);
            string direction = tokens.Length > 0 ? tokens[0] : null;
            if (direction == "out")
            {
                _out = true;
                (_color, _seconds) = ScreenEffectArgs.ColorAndSeconds(tokens, 1, Color.black);
            }
            else if (direction == "in")
            {
                _seconds = ScreenEffectArgs.Seconds(tokens, 1);
            }
            else
            {
                throw new ArgumentException("expected 'in' or 'out'.");
            }
        }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            context.Scene.Fade = _out ? "#" + ColorUtility.ToHtmlStringRGB(_color) : null;
            if (context.Effects == null)
                yield break;
            yield return _out ? context.Effects.FadeOut(_color, _seconds) : context.Effects.FadeIn(_seconds);
        }
    }
}

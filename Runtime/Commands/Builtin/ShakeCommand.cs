using System;
using System.Collections;

namespace NovelForge.Runtime
{
    // "shake [strength] [seconds]": strength is a fraction of the visible height, above 0 and at most 0.2. Not saved.
    public class ShakeCommand : Command
    {
        private readonly float _strength;
        private readonly float _seconds;

        public ShakeCommand(string rawArgs)
        {
            string[] tokens = ScreenEffectArgs.Tokens(rawArgs);
            _strength = tokens.Length > 0 ? ScreenEffectArgs.ParseNumber(tokens[0]) : ScreenEffectArgs.DefaultStrength;
            if (_strength <= 0f || _strength > ScreenEffectArgs.MaxStrength)
                throw new ArgumentException($"strength must be above 0 and at most {ScreenEffectArgs.MaxStrength}.");
            _seconds = ScreenEffectArgs.Seconds(tokens, 1);
        }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (context.Effects != null)
                yield return context.Effects.Shake(_strength, _seconds);
        }
    }
}

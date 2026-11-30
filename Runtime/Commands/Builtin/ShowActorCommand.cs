using System;
using System.Collections;
using System.Globalization;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "show mc #happy at 0.35 scale 1.2 z 5" puts or updates an actor without a line. Fields left
    // out keep the actor's current values (the defaults for an actor not yet on screen).
    public class ShowActorCommand : Command
    {
        private readonly string _characterId;
        private readonly string _emotion;
        private readonly ActorPlacement _placement = new();

        public ShowActorCommand(string rawArgs)
        {
            string[] tokens = (rawArgs ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
                throw new ArgumentException("expected a character id (e.g. 'show mc #happy left').");
            _characterId = tokens[0];
            for (int i = 1; i < tokens.Length; i++)
            {
                string token = tokens[i];
                if (token.Length > 1 && token[0] == '#')
                    _emotion = token.Substring(1);
                else if (ActorPlacement.IsPreset(token))
                    _placement.X = ActorPlacement.PresetX(token);
                else if (TryReadValue(tokens, ref i, "at", out float at))
                    _placement.X = at;
                else if (TryReadValue(tokens, ref i, "y", out float y))
                    _placement.Y = y;
                else if (TryReadValue(tokens, ref i, "scale", out float scale))
                    _placement.Scale = scale;
                else if (TryReadValue(tokens, ref i, "z", out float z))
                    _placement.Z = (int)Math.Round(z);
                else
                    throw new ArgumentException($"unexpected '{token}' — want #emotion, left/center/right, or at/y/scale/z with a number.");
            }
        }

        public string CharacterId => _characterId;
        public string Emotion => _emotion;
        internal ActorPlacement Placement => _placement;

        // Shared with 'move': reads "<keyword> <number>" at i, advancing i past the number.
        internal static bool TryReadValue(string[] tokens, ref int i, string keyword, out float value)
        {
            value = 0f;
            if (tokens[i] != keyword)
                return false;
            if (i + 1 >= tokens.Length ||
                !float.TryParse(tokens[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                throw new ArgumentException($"'{keyword}' expects a number after it.");
            i++;
            return true;
        }

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            ActorState state = context.Scene.UpsertActor(_characterId, _emotion, _placement);
            if (context.Actors == null)
            {
                Debug.LogError("NovelForge: no IActorPresenter wired — skipping show.");
                yield break;
            }
            yield return context.Actors.ShowActor(state);
        }
    }
}

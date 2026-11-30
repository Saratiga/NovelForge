using System;
using System.Collections;
using System.Globalization;
using UnityEngine;

namespace NovelForge.Runtime
{
    // "move mc to right in 0.8" animates the actor to the target and holds the script until it
    // arrives; "nowait" lets the script go on. The target is written to the scene state at once,
    // so a save or a rollback during the move lands at the destination.
    public class MoveActorCommand : Command
    {
        private readonly string _characterId;
        private readonly ActorPlacement _placement = new();
        private readonly float _seconds;
        private readonly bool _noWait;

        public MoveActorCommand(string rawArgs)
        {
            string[] tokens = (rawArgs ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 3 || tokens[1] != "to")
                throw new ArgumentException("expected 'move <character> to <preset|x> [y <n>] [scale <n>] [z <n>] in <seconds> [nowait]'.");
            _characterId = tokens[0];
            float? seconds = null;
            for (int i = 2; i < tokens.Length; i++)
            {
                string token = tokens[i];
                if (ActorPlacement.IsPreset(token) && _placement.X == null)
                    _placement.X = ActorPlacement.PresetX(token);
                else if (ShowActorCommand.TryReadValue(tokens, ref i, "y", out float y))
                    _placement.Y = y;
                else if (ShowActorCommand.TryReadValue(tokens, ref i, "scale", out float scale))
                    _placement.Scale = scale;
                else if (ShowActorCommand.TryReadValue(tokens, ref i, "z", out float z))
                    _placement.Z = (int)Math.Round(z);
                else if (token == "in" && i + 1 < tokens.Length &&
                         float.TryParse(tokens[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float s))
                {
                    seconds = s;
                    i++;
                }
                else if (token == "nowait")
                    _noWait = true;
                else if (_placement.X == null &&
                         float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float x))
                    _placement.X = x;
                else
                    throw new ArgumentException($"unexpected '{token}' in 'move'.");
            }
            if (_placement.X == null)
                throw new ArgumentException("'move' needs a target after 'to': a preset or a number.");
            if (seconds == null)
                throw new ArgumentException("'move' needs 'in <seconds>'.");
            _seconds = seconds.Value;
        }

        public string CharacterId => _characterId;
        public float Seconds => _seconds;
        public bool NoWait => _noWait;
        internal ActorPlacement Placement => _placement;

        public override IEnumerator Execute(StoryContext context, IStoryPointer pointer)
        {
            if (!context.Scene.Actors.TryGetValue(_characterId, out ActorState state) || state == null)
            {
                Debug.LogError($"NovelForge: actor '{_characterId}' is not on screen — 'show' it before 'move'.");
                yield break;
            }
            _placement.ApplyTo(state);
            if (context.Actors == null)
            {
                Debug.LogError("NovelForge: no IActorPresenter wired — skipping move.");
                yield break;
            }
            if (_noWait)
                context.Actors.BeginMove(_characterId, state, _seconds);
            else
                yield return context.Actors.MoveActor(_characterId, state, _seconds);
        }
    }
}

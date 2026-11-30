namespace NovelForge.Runtime
{
    // The transform a line or a 'show'/'move' command asks for. Every field is optional: null
    // keeps the actor's current value, or the default (centre, floor, auto-fit, order 0) for an
    // actor not yet on screen.
    public class ActorPlacement
    {
        // The x fractions of the three classic slots.
        public const float LeftX = 0.22f;
        public const float CenterX = 0.5f;
        public const float RightX = 0.78f;

        public float? X;
        public float? Y;
        public float? Scale;
        public int? Z;

        public bool IsEmpty => X == null && Y == null && Scale == null && Z == null;

        public static bool IsPreset(string name) => name == "left" || name == "center" || name == "right";

        // The preset's x, or null for anything else.
        public static float? PresetX(string name) => name switch
        {
            "left" => LeftX,
            "center" => CenterX,
            "right" => RightX,
            _ => null,
        };

        // A line's trailing position word as a placement; null when the line has none.
        public static ActorPlacement ForPosition(string position)
        {
            float? x = PresetX(position);
            return x == null ? null : new ActorPlacement { X = x };
        }

        // Applies the set fields over the state's current ones.
        public void ApplyTo(ActorState state)
        {
            if (X != null) state.X = X.Value;
            if (Y != null) state.Y = Y.Value;
            if (Scale != null) state.Scale = Scale.Value;
            if (Z != null) state.Z = Z.Value;
        }
    }
}

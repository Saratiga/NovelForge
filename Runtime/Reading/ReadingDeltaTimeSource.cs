namespace NovelForge.Runtime
{
    // Time for fades. While skipping it hands out a step longer than any fade, so every fade ends in one frame
    // and its code needs no skip branch; the step stays far from float overflow when added to elapsed time.
    public class ReadingDeltaTimeSource : IDeltaTimeSource
    {
        public const float SkipStep = float.MaxValue / 4;

        private readonly IDeltaTimeSource _inner;

        public ReadingDeltaTimeSource(IDeltaTimeSource inner)
        {
            _inner = inner;
        }

        public ReadingState State { get; set; }

        // Every fade ends in one frame whatever the mode; set while a live reload shows the scene again.
        public bool Instant { get; set; }

        public float DeltaTime => Instant || State?.Mode == ReadingMode.Skip ? SkipStep : _inner.DeltaTime;
    }
}

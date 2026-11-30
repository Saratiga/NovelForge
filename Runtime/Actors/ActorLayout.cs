namespace NovelForge.Runtime
{
    // The world-space frame actor fractions resolve against. StageFitter pushes one on every
    // refit; the presenter applies it to the actors already on screen.
    public struct ActorLayout
    {
        public float LeftEdge;      // world x of the visible area's left edge
        public float FloorY;        // world y the actors' feet rest on
        public float VisibleWidth;
        public float VisibleHeight;
        public float BaseScale;     // visible height over the stage's reference height
    }
}

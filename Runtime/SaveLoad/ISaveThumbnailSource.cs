namespace NovelForge.Runtime
{
    // A small picture of the stage for a save slot; null when there is none.
    public interface ISaveThumbnailSource
    {
        byte[] Capture();
    }
}

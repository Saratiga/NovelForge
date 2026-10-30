namespace NovelForge.Runtime
{
    public interface ISaveStorage
    {
        // False when the slot could not be written; implementations log the reason and do not throw.
        bool Save(string slotId, SaveData data);
        SaveLoadResult Load(string slotId);
        bool SlotExists(string slotId);
    }
}

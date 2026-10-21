namespace NovelForge.UI
{
    public interface IAdvanceInputSource
    {
        bool ConsumeAdvanceRequest();
    }

    // An input that can drop a request made while no line was waiting for it. DialogueBoxView discards such
    // requests when a line starts, so a click during a fade or between commands cannot skip the next line.
    public interface IDiscardableAdvanceInput
    {
        void DiscardPending();
    }
}

namespace NovelForge.Runtime
{
    public class StoryContext
    {
        public VariableStore Variables { get; } = new VariableStore();
        public SceneState Scene { get; } = new SceneState();
        public IDialoguePresenter Dialogue { get; set; }
        public IChoicePresenter Choices { get; set; }
        public IAudioPresenter Audio { get; set; }
        public IBackgroundPresenter Backgrounds { get; set; }
        public ITimingPresenter Timing { get; set; }
        public LocalizationTable Localization { get; set; }
        public ReadingState Reading { get; set; }
        // Endings and CGs kept across playthroughs; null when nothing should be recorded (the script checks).
        public PlayerProgress Progress { get; set; }
        // The name 'end' gave the ending, or null while the story has not ended through 'end'.
        public string Ending { get; set; }
    }
}

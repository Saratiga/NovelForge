using System.Collections.Generic;

namespace NovelForge.Runtime
{
    public class StoryContext
    {
        public VariableStore Variables { get; } = new VariableStore();
        // Local frames over the globals, shared by expression evaluation and gosub calls.
        public ScriptScopeStack Scopes { get; } = new ScriptScopeStack();

        // The running script's function registry, so a command's expression can call a script
        // function (Ruling 20). The runner sets it from the compiled script; null means none.
        public IReadOnlyDictionary<string, FunctionDefinition> Functions { get; set; }

        // The scope depth each active gosub call started at, innermost last. 'return' restores that
        // depth, so the caller's frames (a 'for' loop's, for example) survive; a gosub without
        // params records a depth but pushes no frame of its own.
        internal Stack<int> GosubFrameDepths { get; } = new Stack<int>();

        // The scope frame each active gosub call pushed, innermost last, pushed and popped with
        // GosubFrameDepths; null for a call that pushed none. A save uses it to pair every frame
        // with the call it belongs to, rather than guessing from the scope stack, which also holds
        // 'for' loop frames that are not saved.
        internal Stack<Dictionary<string, object>> GosubFrames { get; } = new Stack<Dictionary<string, object>>();

        public SceneState Scene { get; } = new SceneState();
        public IDialoguePresenter Dialogue { get; set; }
        // Optional: without it the actor commands and a line's actor tags do nothing, as in the script checks.
        public IActorPresenter Actors { get; set; }
        public IChoicePresenter Choices { get; set; }
        public IAudioPresenter Audio { get; set; }
        public IBackgroundPresenter Backgrounds { get; set; }
        public ITimingPresenter Timing { get; set; }
        // Optional: without it the screen effect commands do nothing, as in the script checks.
        public IScreenEffectsPresenter Effects { get; set; }
        public LocalizationTable Localization { get; set; }
        public ReadingState Reading { get; set; }
        // Endings and CGs kept across playthroughs; null when nothing should be recorded (the script checks).
        public PlayerProgress Progress { get; set; }
        // Called by 'choice' after skip stops and before the options show, while the pointer is still on the choice
        // (an autosave made here brings the player back to the same options).
        public System.Action OnBeforeChoice { get; set; }
        // Invoked by the two commands the story rests on (a shown line, presented choices) while the
        // pointer is still on the command. The runner captures a rollback record here; contexts built
        // by the script checks and the story walker leave it null and capture nothing.
        public System.Action OnRestPoint { get; set; }
        // The name 'end' gave the ending, or null while the story has not ended through 'end'.
        public string Ending { get; set; }
    }
}

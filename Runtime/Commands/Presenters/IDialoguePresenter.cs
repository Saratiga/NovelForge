using System.Collections;

namespace NovelForge.Runtime
{
    public interface IDialoguePresenter
    {
        IEnumerator ShowLine(string characterId, string text, bool alreadyRead, float voiceSeconds);
    }
}

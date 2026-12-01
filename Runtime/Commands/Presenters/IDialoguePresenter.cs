using System.Collections;

namespace NovelForge.Runtime
{
    public interface IDialoguePresenter
    {
        IEnumerator ShowLine(string characterId, ResolvedText text, bool alreadyRead, float voiceSeconds);
    }
}

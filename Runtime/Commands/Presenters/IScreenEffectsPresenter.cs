using System.Collections;
using UnityEngine;

namespace NovelForge.Runtime
{
    public interface IScreenEffectsPresenter
    {
        IEnumerator FadeOut(Color color, float seconds);
        IEnumerator FadeIn(float seconds);
        // At once, with no animation: a loaded scene is already faded.
        void SetFade(Color color);
        IEnumerator Flash(Color color, float seconds);
        // Strength is a fraction of the visible height.
        IEnumerator Shake(float strength, float seconds);
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NovelForge.Runtime.Tests
{
    public class RecordingEffectsPresenter : IScreenEffectsPresenter
    {
        public readonly List<string> Calls = new();

        private static string Hex(Color color) => "#" + ColorUtility.ToHtmlStringRGB(color);

        public IEnumerator FadeOut(Color color, float seconds)
        {
            Calls.Add(System.FormattableString.Invariant($"out {Hex(color)} {seconds:0.##}"));
            yield break;
        }

        public IEnumerator FadeIn(float seconds)
        {
            Calls.Add(System.FormattableString.Invariant($"in {seconds:0.##}"));
            yield break;
        }

        public void SetFade(Color color) => Calls.Add($"set {Hex(color)}");

        public IEnumerator Flash(Color color, float seconds)
        {
            Calls.Add(System.FormattableString.Invariant($"flash {Hex(color)} {seconds:0.##}"));
            yield break;
        }

        public IEnumerator Shake(float strength, float seconds)
        {
            Calls.Add(System.FormattableString.Invariant($"shake {strength:0.###} {seconds:0.##}"));
            yield break;
        }
    }
}

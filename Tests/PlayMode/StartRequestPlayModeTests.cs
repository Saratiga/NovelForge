using System.Collections;
using System.Collections.Generic;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.PlayMode.Tests
{
    // A start request through Prepare and Begin on live frames: the scene is replayed and the label's line shows.
    public class StartRequestPlayModeTests
    {
        private class Dialogue : IDialoguePresenter
        {
            public readonly List<string> Lines = new();

            public IEnumerator ShowLine(string characterId, ResolvedText text, bool alreadyRead, float voiceSeconds)
            {
                Lines.Add(text.Text);
                while (true)
                    yield return null;
            }
        }

        private class Backgrounds : IBackgroundPresenter
        {
            public readonly List<string> Shown = new();

            public IEnumerator ShowBackground(string backgroundId)
            {
                Shown.Add(backgroundId);
                yield break;
            }

            public IEnumerator ShowCg(string cgId) { yield break; }
            public IEnumerator HideCg() { yield break; }
        }

        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            NovelRunner.PendingStart = null;
            Object.Destroy(_go);
        }

        [UnityTest]
        public IEnumerator Begin_ReplaysTheSceneAndShowsTheLabelsLine()
        {
            _go = new GameObject("Runner");
            var runner = _go.AddComponent<NovelRunner>();
            PlayModeStorages.UseMemory(runner);
            var asset = ScriptableObject.CreateInstance<NovelScriptAsset>();
            asset.name = "story";
            asset.Source = "> first\nend a\nlabel late\n> late line\nend b\n";

            NovelRunner.PendingStart = new StoryStartRequest
            {
                Script = asset,
                Position = new ScriptPosition { Label = "late", Offset = 0 },
                Scene = new SceneState { Background = "room" },
            };
            runner.Prepare(asset);
            var dialogue = new Dialogue();
            var backgrounds = new Backgrounds();
            runner.Context.Dialogue = dialogue;
            runner.Context.Backgrounds = backgrounds;
            runner.Begin();
            yield return null;
            yield return null;

            CollectionAssert.AreEqual(new[] { "room" }, backgrounds.Shown);
            CollectionAssert.AreEqual(new[] { "late line" }, dialogue.Lines);
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NovelForge.Runtime;
using NovelForge.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.PlayMode.Tests
{
    // The screenshot tour over a real flow, on real frames, with short waits; nothing is really captured or quit.
    public class ShotTourPlayModeTests
    {
        private const string Story =
            "> One\n" +
            "choice\n" +
            "\"A\" -> a\n" +
            "\"B\" -> a\n" +
            "label a\n" +
            "> Two\n" +
            "vera: Hello.\n" +
            "lev: Bye.\n" +
            "end first\n";

        private FlowFixture _game;
        private NovelShotTour _tour;
        private CharacterLibrary _library;
        private readonly List<CharacterDefinition> _characters = new();
        private readonly List<string> _shots = new();
        private readonly List<bool> _titleAtShot = new();
        private string _folder;
        private int? _exitCode;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "nf-shots-" + System.Guid.NewGuid().ToString("N"));
            _shots.Clear();
            _titleAtShot.Clear();
            _exitCode = null;
        }

        [TearDown]
        public void TearDown()
        {
            _game?.Dispose();
            _game = null;
            foreach (CharacterDefinition character in _characters)
                Object.Destroy(character);
            _characters.Clear();
            if (_library != null)
                Object.Destroy(_library);
            if (Directory.Exists(_folder))
                Directory.Delete(_folder, true);
        }

        private CharacterDefinition Character(string id, string name)
        {
            var character = ScriptableObject.CreateInstance<CharacterDefinition>();
            character.id = id;
            character.displayName = name;
            _characters.Add(character);
            return character;
        }

        private IEnumerator Started(string story = Story)
        {
            _game = new FlowFixture(story, game =>
            {
                _library = ScriptableObject.CreateInstance<CharacterLibrary>();
                _library.characters = new[] { Character("vera", "Вера"), Character("lev", "Лев") };
                game.Runner.dialogue.library = _library;
            });
            yield return null;
            GameObject holder = _game.Object();
            holder.SetActive(false);
            _tour = holder.AddComponent<NovelShotTour>();
            _tour.flow = _game.Flow;
            _tour.nameText = _game.Runner.dialogue.dialogueBox.nameText;
            _tour.AdvanceAction = () => _game.Advance.Pending = true;
            _tour.startSeconds = _tour.settleSeconds = _tour.lineSeconds = _tour.stepSeconds = 0.01f;
            _tour.timeoutSeconds = 5f;
            _tour.Capturer = path =>
            {
                _shots.Add(Path.GetFileName(path));
                _titleAtShot.Add(_game.Title.activeSelf);
                File.WriteAllText(path, "picture");
            };
            _tour.QuitAction = code => _exitCode = code;
            holder.SetActive(true);
        }

        private IEnumerator UntilQuit()
        {
            for (int i = 0; i < 2000 && _exitCode == null; i++)
                yield return null;
            Assert.That(_exitCode, Is.Not.Null, "the tour always quits");
        }

        [TestCase("-nf-shots", "C:/shots", "C:/shots")]
        public void Folder_FollowsTheFlag(string flag, string value, string expected)
        {
            Assert.That(NovelShotTour.FolderFromArgs(new[] { "Game.exe", "-screen-width", "1024", flag, value }), Is.EqualTo(expected));
        }

        // The player's own full-screen setting would override -screen-width and -screen-height.
        [Test]
        public void TourRun_KeepsTheWindowItWasGiven()
        {
            Assert.That(NovelShotTour.KeepsTheWindow(new[] { "Game.exe", "-nf-shots", "shots" }), Is.True);
            Assert.That(NovelShotTour.KeepsTheWindow(new[] { "Game.exe" }), Is.False);
        }

        [Test]
        public void NoFolder_MeansNoTour()
        {
            Assert.That(NovelShotTour.FolderFromArgs(new[] { "Game.exe" }), Is.Null);
            Assert.That(NovelShotTour.FolderFromArgs(new[] { "Game.exe", "-nf-shots" }), Is.Null);
            Assert.That(NovelShotTour.FolderFromArgs(new[] { "Game.exe", "-nf-shots", "-batchmode" }), Is.Null);
        }

        [UnityTest]
        public IEnumerator WithoutTheFlag_NothingHappens()
        {
            yield return Started();

            for (int i = 0; i < 5; i++)
                yield return null;

            Assert.That(_exitCode, Is.Null);
            Assert.That(_shots, Is.Empty);
            Assert.That(_game.Flow.IsOnTitle, Is.True);
        }

        [UnityTest]
        public IEnumerator Tour_ShootsTheScreens_AndQuitsWithZero()
        {
            yield return Started();

            _tour.Begin(_folder);
            yield return UntilQuit();

            string size = $"{Screen.width}x{Screen.height}";
            Assert.That(_shots, Is.EqualTo(new[] { $"title-{size}.png", $"scene-{size}.png", $"history-{size}.png" }));
            Assert.That(_titleAtShot[0], Is.True);
            Assert.That(_exitCode, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator Tour_WithCgs_ShootsTheGalleryAfterTheTitle()
        {
            yield return Started();
            var library = ScriptableObject.CreateInstance<BackgroundLibrary>();
            Texture2D texture = _game.Track(new Texture2D(4, 4));
            library.cgs = new[] { new BackgroundLibrary.Entry { id = "cg", sprite = _game.Track(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero)) } };
            NovelPanel panel = _game.Panel();
            GalleryView view = panel.gameObject.AddComponent<GalleryView>();
            view.library = library;
            _game.Flow.galleryPanel = panel;
            _game.Flow.galleryView = view;

            _tour.Begin(_folder);
            yield return UntilQuit();
            Object.Destroy(library);

            Assert.That(_shots[1], Does.StartWith("gallery-"));
            Assert.That(_shots.Count, Is.EqualTo(4));
            Assert.That(_exitCode, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator Tour_PassesAChoiceByItsFirstOption()
        {
            yield return Started();

            _tour.Begin(_folder);
            yield return UntilQuit();

            Assert.That(_tour.nameText.text, Is.EqualTo("Вера"), "the first line with a name, past the choice");
        }

        [UnityTest]
        public IEnumerator Tour_WithASpeakerNamed_WaitsForTheirLine()
        {
            yield return Started();
            _tour.speaker = "Лев";

            _tour.Begin(_folder);
            yield return UntilQuit();

            Assert.That(_tour.nameText.text, Is.EqualTo("Лев"));
            Assert.That(_exitCode, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator Tour_StoryEndsWithoutTheSpeaker_QuitsWithOne()
        {
            yield return Started();
            _tour.speaker = "Никто";
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: the screenshot tour.*Никто"));

            _tour.Begin(_folder);
            yield return UntilQuit();

            Assert.That(_exitCode, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Tour_PictureNotWritten_QuitsWithOne()
        {
            yield return Started();
            _tour.Capturer = path => { };
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: the screenshot tour.*title"));

            _tour.Begin(_folder);
            yield return UntilQuit();

            Assert.That(_exitCode, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Tour_PictureFromAnEarlierRun_DoesNotCount()
        {
            yield return Started();
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, $"title-{Screen.width}x{Screen.height}.png"), "old");
            _tour.Capturer = path => { };
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: the screenshot tour.*title"));

            _tour.Begin(_folder);
            yield return UntilQuit();

            Assert.That(_exitCode, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Tour_CapturerThrows_StillQuitsWithOne()
        {
            yield return Started();
            _tour.Capturer = path => throw new IOException("no disk");
            LogAssert.Expect(LogType.Exception, new Regex("no disk"));

            _tour.Begin(_folder);
            yield return UntilQuit();

            Assert.That(_exitCode, Is.EqualTo(1));
        }
    }
}

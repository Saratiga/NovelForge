using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor.Tests
{
    // Moved from «Синяя Цапля» (StoryLint, StoryContentCheck). Libraries are filled through SerializedObject:
    // their fields are internal to NovelForge.Runtime.
    public class ScriptLineChecksTests
    {
        private readonly List<Object> _created = new();
        private CharacterLibrary _characters;
        private BackgroundLibrary _backgrounds;
        private AudioLibrary _audio;

        [SetUp]
        public void SetUp()
        {
            var texture = Track(new Texture2D(2, 2));
            Sprite sprite = Track(Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.zero));
            AudioClip clip = Track(AudioClip.Create("clip", 100, 1, 44100, false));

            var vera = Track(ScriptableObject.CreateInstance<CharacterDefinition>());
            var so = new SerializedObject(vera);
            so.FindProperty("id").stringValue = "vera";
            SerializedProperty poses = so.FindProperty("poses");
            poses.arraySize = 2;
            poses.GetArrayElementAtIndex(0).FindPropertyRelative("emotion").stringValue = "neutral";
            poses.GetArrayElementAtIndex(0).FindPropertyRelative("sprite").objectReferenceValue = sprite;
            poses.GetArrayElementAtIndex(1).FindPropertyRelative("emotion").stringValue = "sad";
            poses.GetArrayElementAtIndex(1).FindPropertyRelative("sprite").objectReferenceValue = sprite;
            so.ApplyModifiedPropertiesWithoutUndo();
            var lev = Track(ScriptableObject.CreateInstance<CharacterDefinition>());
            so = new SerializedObject(lev);
            so.FindProperty("id").stringValue = "lev";
            so.ApplyModifiedPropertiesWithoutUndo();

            _characters = Track(ScriptableObject.CreateInstance<CharacterLibrary>());
            so = new SerializedObject(_characters);
            SerializedProperty list = so.FindProperty("characters");
            list.arraySize = 2;
            list.GetArrayElementAtIndex(0).objectReferenceValue = vera;
            list.GetArrayElementAtIndex(1).objectReferenceValue = lev;
            so.ApplyModifiedPropertiesWithoutUndo();

            _backgrounds = Track(ScriptableObject.CreateInstance<BackgroundLibrary>());
            Fill(_backgrounds, "backgrounds", "sprite", sprite, "docks_night");
            Fill(_backgrounds, "cgs", "sprite", sprite, "cg_negative");
            _audio = Track(ScriptableObject.CreateInstance<AudioLibrary>());
            Fill(_audio, "musicTracks", "clip", clip, "tension");
            Fill(_audio, "sfxClips", "clip", clip, "door");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object obj in _created)
                Object.DestroyImmediate(obj);
            _created.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            _created.Add(obj);
            return obj;
        }

        private static void Fill(Object library, string field, string valueField, Object value, string id)
        {
            var so = new SerializedObject(library);
            SerializedProperty list = so.FindProperty(field);
            list.arraySize = 1;
            list.GetArrayElementAtIndex(0).FindPropertyRelative("id").stringValue = id;
            list.GetArrayElementAtIndex(0).FindPropertyRelative(valueField).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private IReadOnlyList<ScriptIssue> Find(string source) =>
            ScriptLineChecks.Find(source, _characters, _backgrounds, _audio);

        private static string[] Where(IEnumerable<ScriptIssue> issues, ScriptIssueKind kind) =>
            issues.Where(i => i.Kind == kind).Select(i => i.ToString()).ToArray();

        private const string VariableFixture =
@"label start
set clues = 0
set trust_vrea += 1
if trust_gordeev >= 2
> Короткая строка.
endif
if knows_gordeev == true
endif
if trust_vrea >= 2
  set trust_vrea += 1
endif";

        [Test]
        public void ReadNeverSet_AtFirstUse() =>
            Assert.That(Where(Find(VariableFixture), ScriptIssueKind.ReadNeverSet),
                Is.EqualTo(new[] { "line 4: trust_gordeev is read but never set", "line 7: knows_gordeev is read but never set" }));

        [Test]
        public void SetNeverRead_AtFirstUse() =>
            Assert.That(Where(Find(VariableFixture), ScriptIssueKind.SetNeverRead),
                Is.EqualTo(new[] { "line 2: clues is set but never read" }));

        [Test]
        public void LongLine_FlagsDialogueAndNarration()
        {
            string longText = new string('а', 181);
            var issues = Find($"> {longText}\nlev: {longText}\nvera: {longText} #sad left\n> Коротко.");

            Assert.That(issues.Where(i => i.Kind == ScriptIssueKind.LongLine).Select(i => i.Line), Is.EqualTo(new[] { 1, 2, 3 }));
            StringAssert.Contains("181", issues[0].Message);
        }

        [Test]
        public void LongLine_180Fits_TailsDoNotCount()
        {
            string fits = new string('а', 180);

            Assert.That(Find($"vera: {fits} #neutral @vera_01 left\n> {fits} @n_01"), Is.Empty);
        }

        // Narration shows #word and left/right/center as text, so only @id comes off.
        [Test]
        public void LongLine_NarrationTailsOtherThanIdCount()
        {
            string fits = new string('а', 180);

            Assert.That(Where(Find($"> {fits} left\n> {fits} #sad"), ScriptIssueKind.LongLine), Has.Length.EqualTo(2));
        }

        [Test]
        public void LongLine_EffectMarkersDoNotCount()
        {
            string fits = new string('а', 6);
            string tooLong = new string('а', 7);

            // [wave]...[/wave] pushes the raw text over the limit, but the visible text fits.
            var fitsIssues = ScriptLineChecks.Find($"vera: [wave]{fits}[/wave]", _characters, _backgrounds, _audio, maxLineLength: 6);
            var tooLongIssues = ScriptLineChecks.Find($"vera: [wave]{tooLong}[/wave]", _characters, _backgrounds, _audio, maxLineLength: 6);

            Assert.That(Where(fitsIssues, ScriptIssueKind.LongLine), Is.Empty);
            Assert.That(Where(tooLongIssues, ScriptIssueKind.LongLine), Has.Length.EqualTo(1));
        }

        [Test]
        public void LongChoice_61FlaggedAnd60Fits()
        {
            string tooLong = new string('б', 61), fits = new string('б', 60);
            var issues = Find($"label start\nchoice\n\"{tooLong}\" -> start\n\"{fits}\" @opt -> start\n\"{tooLong}\" @opt2 -> start\n");

            Assert.That(issues.Where(i => i.Kind == ScriptIssueKind.LongChoice).Select(i => i.Line), Is.EqualTo(new[] { 3, 5 }));
        }

        [Test]
        public void MissingContent_EveryKind()
        {
            var issues = Find("bg nowhere\ncg cg_nothing\nmusic silence\nsfx boom\nghost: Бу.\nvera: Привет. #furious left");

            Assert.That(Where(issues, ScriptIssueKind.MissingContent), Is.EqualTo(new[]
            {
                "line 1: bg 'nowhere'",
                "line 2: cg 'cg_nothing'",
                "line 3: music 'silence'",
                "line 4: sfx 'boom'",
                "line 5: character 'ghost'",
                "line 6: emotion 'vera #furious'",
            }));
        }

        [Test]
        public void MissingContent_MultiWordAndEmptyIds()
        {
            var issues = Find("bg office night\nmusic\nsfx door extra");

            Assert.That(Where(issues, ScriptIssueKind.MissingContent), Is.EqualTo(new[]
            {
                "line 1: bg 'office night'",
                "line 2: music ''",
                "line 3: sfx 'door extra'",
            }));
        }

        [Test]
        public void Show_UnknownCharacter_IsMissingContent() =>
            Assert.That(Where(Find("show bob #happy"), ScriptIssueKind.MissingContent),
                Is.EqualTo(new[] { "line 1: show 'bob'" }));

        [Test]
        public void Move_UnknownCharacter_IsMissingContent() =>
            Assert.That(Where(Find("move bob to left in 1"), ScriptIssueKind.MissingContent),
                Is.EqualTo(new[] { "line 1: move 'bob'" }));

        [Test]
        public void Dialogue_AtOutsideTheStage_IsOffStage() =>
            Assert.That(Where(Find("vera: Hi #neutral at 1.4"), ScriptIssueKind.OffStage),
                Has.Length.EqualTo(1));

        [Test]
        public void Move_ToNegativeX_IsOffStage() =>
            Assert.That(Where(Find("vera: Hi #neutral\nmove vera to -0.2 in 1"), ScriptIssueKind.OffStage),
                Has.Length.EqualTo(1));

        [Test]
        public void Move_ToNegativeLeadingDotX_IsOffStage() =>
            Assert.That(Where(Find("vera: Hi #neutral\nmove vera to -.5 in 1"), ScriptIssueKind.OffStage),
                Has.Length.EqualTo(1));

        // The visible text is the 180 letters: the leading-dot tag is a tag, not three shown words.
        [Test]
        public void LongLine_TransformTagWithLeadingDotDoesNotCount()
        {
            string fits = new string('а', 180);

            Assert.That(Where(Find($"vera: {fits} at .5"), ScriptIssueKind.LongLine), Is.Empty);
        }

        [Test]
        public void Dialogue_AtInsideRange_NoIssue() =>
            Assert.That(Where(Find("vera: Hi #neutral at 0.3"), ScriptIssueKind.OffStage), Is.Empty);

        [Test]
        public void VoiceCommand_WithAnUnknownId_IsReported()
        {
            Fill(_audio, "voiceClips", "clip", Track(AudioClip.Create("scream", 100, 1, 44100, false)), "scream");

            var issues = Find("voice thunder");

            Assert.That(Where(issues, ScriptIssueKind.MissingContent), Is.EqualTo(new[] { "line 1: voice 'thunder'" }));
        }

        [Test]
        public void LineWithAnId_ButNoVoiceClip_Warns()
        {
            Fill(_audio, "voiceClips", "clip", Track(AudioClip.Create("v", 100, 1, 44100, false)), "line1");

            var issues = Find("> Привет @line1\nvera: Эй @line2");

            Assert.That(Where(issues, ScriptIssueKind.UnvoicedLine), Is.EqualTo(new[] { "line 2: line @line2 has no voice clip" }));
            Assert.That(issues.First(i => i.Kind == ScriptIssueKind.UnvoicedLine).IsError, Is.False);
        }

        [Test]
        public void UnvoicedLine_WithoutAnyVoiceClips_NotReported()
        {
            var issues = Find("> Привет @line1");

            Assert.That(Where(issues, ScriptIssueKind.UnvoicedLine), Is.Empty);
        }

        [Test]
        public void UnvoicedLine_WithoutAnAudioLibrary_NotReported()
        {
            var issues = ScriptLineChecks.Find("> Привет @line1\n", null, null, null);

            Assert.That(issues.Any(i => i.Kind == ScriptIssueKind.UnvoicedLine), Is.False);
        }

        [Test]
        public void NoFalsePositives()
        {
            var issues = Find(
@"// bg nowhere in a comment
bg docks_night
    cg cg_negative
cg hide
music tension
music stop
sfx door
> Рассказчик упоминает #nothing.
choice
""Вариант #хештег"" -> somewhere
lev: Без эмоции.
vera: С эмоцией. #sad right
end good");

            Assert.That(issues, Is.Empty, string.Join("\n", issues));
        }

        [Test]
        public void NullLibraries_SkipIdChecks()
        {
            var issues = ScriptLineChecks.Find("bg nowhere\nghost: Бу.\nset clues = 0\n", null, null, null);

            Assert.That(issues.Select(i => i.Kind), Is.EqualTo(new[] { ScriptIssueKind.SetNeverRead }));
        }

        [Test]
        public void CrlfSource_SameIssues()
        {
            string source = VariableFixture + "\nbg nowhere\n> " + new string('а', 181);

            Assert.That(Find(source.Replace("\n", "\r\n")).Select(i => i.ToString()), Is.EqualTo(Find(source).Select(i => i.ToString())));
            Assert.That(Find(source.Replace("\n", "\r\n")), Is.Not.Empty);
        }

        [Test]
        public void IssuesAreOrderedByLine()
        {
            var issues = Find("bg nowhere\nset a = 1\n> " + new string('а', 181) + "\nsfx boom");

            Assert.That(issues.Select(i => i.Line), Is.Ordered);
        }

        [Test]
        public void TextEffect_UnclosedOpen_Warns()
        {
            var issues = ScriptLineChecks.Structural("alice: [wave]hi\n");
            Assert.That(issues, Has.Some.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.UnbalancedTextEffect));
        }

        [Test]
        public void TextEffect_StrayClose_Warns()
        {
            var issues = ScriptLineChecks.Structural("alice: hi[/wave]\n");
            Assert.That(issues, Has.Some.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.UnbalancedTextEffect));
        }

        [Test]
        public void TextEffect_MismatchedPair_Warns()
        {
            var issues = ScriptLineChecks.Structural("alice: [wave]hi[/shake]\n");
            Assert.That(issues, Has.Some.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.UnbalancedTextEffect));
        }

        [Test]
        public void TextEffect_Nested_Warns()
        {
            var issues = ScriptLineChecks.Structural("alice: [wave][shake]hi[/shake][/wave]\n");
            Assert.That(issues, Has.Some.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.NestedTextEffect));
        }

        [Test]
        public void TextEffect_UnknownName_Warns()
        {
            var issues = ScriptLineChecks.Structural("alice: [foo]hi[/foo]\n");
            Assert.That(issues, Has.Some.Matches<ScriptIssue>(i => i.Kind == ScriptIssueKind.UnknownTextEffect));
        }

        [Test]
        public void TextEffect_Balanced_DoesNotWarn()
        {
            var issues = ScriptLineChecks.Structural("alice: [wave]hi[/wave]\n");
            Assert.That(issues, Is.Empty);
        }
    }
}

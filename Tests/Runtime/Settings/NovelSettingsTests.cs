using NUnit.Framework;

namespace NovelForge.Runtime.Tests
{
    public class NovelSettingsTests
    {
        [Test]
        public void Defaults_MatchTodaysNumbers()
        {
            var settings = NovelSettings.Load(new MemorySettingsStorage());

            Assert.That(settings.SecondsPerCharacter, Is.EqualTo(0.02f).Within(1e-6f));
            Assert.That(settings.AutoDelaySeconds, Is.EqualTo(1f).Within(1e-6f));
            Assert.That(settings.AutoSecondsPerCharacter, Is.EqualTo(0.04f).Within(1e-6f));
            Assert.That(settings.MusicVolume, Is.EqualTo(1f));
            Assert.That(settings.SfxVolume, Is.EqualTo(1f));
            Assert.That(settings.FullScreen, Is.True);
            Assert.That(settings.SkipUnread, Is.False);
        }

        [Test]
        public void Language_IsNullWithNoStoredValue()
        {
            Assert.That(NovelSettings.Load(new MemorySettingsStorage()).Language, Is.Null);
        }

        [Test]
        public void Language_OldFileWithoutIt_IsNull()
        {
            var storage = new MemorySettingsStorage { Initial = new SettingsData() };

            Assert.That(NovelSettings.Load(storage).Language, Is.Null);
        }

        [Test]
        public void Language_SavesAndLoads()
        {
            var storage = new MemorySettingsStorage();
            NovelSettings settings = NovelSettings.Load(storage);

            settings.Language = "ru";
            settings.Save();

            Assert.That(storage.Saves[0].Language, Is.EqualTo("ru"));
            storage.Initial = storage.Saves[0];
            Assert.That(NovelSettings.Load(storage).Language, Is.EqualTo("ru"));
        }

        [Test]
        public void Language_Set_RaisesChanged()
        {
            NovelSettings settings = NovelSettings.Load(new MemorySettingsStorage());
            int raised = 0;
            settings.Changed += () => raised++;

            settings.Language = "ru";

            Assert.That(raised, Is.EqualTo(1));
        }

        [Test]
        public void Language_SameValue_RaisesNothing()
        {
            NovelSettings settings = NovelSettings.Load(new MemorySettingsStorage());
            settings.Language = "ru";
            int raised = 0;
            settings.Changed += () => raised++;

            settings.Language = "ru";

            Assert.That(raised, Is.EqualTo(0));
        }

        [Test]
        public void TextSpeedOne_ShowsWholeLine()
        {
            var settings = NovelSettings.Load(new MemorySettingsStorage());

            settings.TextSpeed = 1f;

            Assert.That(settings.SecondsPerCharacter, Is.EqualTo(0f));
        }

        [Test]
        public void AutoSpeedZero_IsSlowest()
        {
            var settings = NovelSettings.Load(new MemorySettingsStorage());

            settings.AutoSpeed = 0f;

            Assert.That(settings.AutoDelaySeconds, Is.EqualTo(2f).Within(1e-6f));
            Assert.That(settings.AutoSecondsPerCharacter, Is.EqualTo(0.08f).Within(1e-6f));
        }

        [Test]
        public void OutOfRange_Clamped()
        {
            var storage = new MemorySettingsStorage { Initial = new SettingsData { TextSpeed = 3f, MusicVolume = -1f } };

            var settings = NovelSettings.Load(storage);
            settings.SfxVolume = 2f;

            Assert.That(settings.TextSpeed, Is.EqualTo(1f));
            Assert.That(settings.MusicVolume, Is.EqualTo(0f));
            Assert.That(settings.SfxVolume, Is.EqualTo(1f));
        }

        [Test]
        public void NaN_FallsBackToDefault()
        {
            var storage = new MemorySettingsStorage { Initial = new SettingsData { AutoSpeed = float.NaN } };

            Assert.That(NovelSettings.Load(storage).AutoSpeed, Is.EqualTo(0.5f));
        }

        [Test]
        public void Changed_OnlyOnRealChange()
        {
            var settings = NovelSettings.Load(new MemorySettingsStorage());
            int changes = 0;
            settings.Changed += () => changes++;

            settings.MusicVolume = 0.3f;
            settings.MusicVolume = 0.3f;
            settings.SkipUnread = true;
            settings.SkipUnread = true;

            Assert.That(changes, Is.EqualTo(2));
        }

        [Test]
        public void VoiceVolume_DefaultsToOne()
        {
            var settings = NovelSettings.Load(new MemorySettingsStorage());

            Assert.That(settings.VoiceVolume, Is.EqualTo(1f));
        }

        [Test]
        public void VoiceVolume_ClampsToUnitRange()
        {
            var settings = NovelSettings.Load(new MemorySettingsStorage());

            settings.VoiceVolume = 2f;

            Assert.That(settings.VoiceVolume, Is.EqualTo(1f));
        }

        [Test]
        public void Save_WritesThroughTheStorageItCameFrom()
        {
            var storage = new MemorySettingsStorage();
            var settings = NovelSettings.Load(storage);
            settings.TextSpeed = 0.75f;
            settings.FullScreen = false;

            settings.Save();

            Assert.That(storage.Saves, Has.Count.EqualTo(1));
            Assert.That(storage.Saves[0].TextSpeed, Is.EqualTo(0.75f));
            Assert.That(storage.Saves[0].FullScreen, Is.False);
        }
    }
}

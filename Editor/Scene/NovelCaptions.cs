using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NovelForge.UI;

namespace NovelForge.Editor
{
    // Every string the generated screens show. The builder bakes them into the scene.
    [Serializable]
    public class NovelCaptions
    {
        public string newGame, continueGame, loadGame, exit, endings, gallery, settings;
        public string menu, pauseHeading, save, load, toTitle, resume, back;
        public string saveLoadHeading, settingsHeading, endingsHeading, galleryHeading, historyHeading;
        public string textSpeed, autoSpeed, music, sfx, voice, fullScreen, skipUnread, language;
        public string endingHidden, galleryLocked;
        public string auto, skip, history, quickSave, quickLoad, saved, option, rollback;
        public SaveLoadView.Texts saveLoad = SaveLoadView.Texts.English;

        // The names of the captions nobody filled in. The language row's caption shows only with translations.
        internal IReadOnlyList<string> EmptyFields(bool withLanguageRow = true) => typeof(NovelCaptions)
            .GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Where(field => field.FieldType == typeof(string) && string.IsNullOrEmpty((string)field.GetValue(this)))
            .Where(field => withLanguageRow || field.Name != nameof(language))
            .Select(field => field.Name)
            .ToList();

        public static NovelCaptions Russian() => new()
        {
            newGame = "Новая игра",
            continueGame = "Продолжить",
            loadGame = "Загрузить",
            exit = "Выход",
            endings = "Финалы",
            gallery = "Галерея",
            settings = "Настройки",
            menu = "Меню",
            pauseHeading = "Пауза",
            save = "Сохранить",
            load = "Загрузить",
            toTitle = "В главное меню",
            resume = "Вернуться",
            back = "Назад",
            saveLoadHeading = "Сохранения",
            settingsHeading = "Настройки",
            endingsHeading = "Финалы",
            galleryHeading = "Галерея",
            historyHeading = "История",
            textSpeed = "Скорость текста",
            autoSpeed = "Скорость авточтения",
            music = "Музыка",
            sfx = "Звуки",
            voice = "Голос",
            fullScreen = "Полный экран",
            skipUnread = "Пропускать непрочитанное",
            language = "Язык",
            endingHidden = "???",
            galleryLocked = "???",
            auto = "Авто",
            skip = "Пропуск",
            history = "История",
            quickSave = "Быстр. сохр.",
            quickLoad = "Быстр. загр.",
            saved = "Сохранено",
            option = "Вариант",
            rollback = "Откат",
            saveLoad = new SaveLoadView.Texts
            {
                empty = "Пусто",
                occupied = "Занято",
                notFound = "В этом слоте нет сохранения.",
                incompatible = "Это сохранение от старой версии игры.",
                scriptMismatch = "Это сохранение другой истории.",
                scriptChanged = "Сценарий изменился после этого сохранения — место может не совпасть. Нажмите ещё раз, чтобы загрузить.",
                saveFailed = "Не удалось сохранить игру.",
                autoSlot = "Автосохранение",
                quickSlot = "Быстрое сохранение",
                dateFormat = "dd.MM.yyyy HH:mm",
            },
        };

        public static NovelCaptions English() => new()
        {
            newGame = "New game",
            continueGame = "Continue",
            loadGame = "Load",
            exit = "Exit",
            endings = "Endings",
            gallery = "Gallery",
            settings = "Settings",
            menu = "Menu",
            pauseHeading = "Paused",
            save = "Save",
            load = "Load",
            toTitle = "Main menu",
            resume = "Resume",
            back = "Back",
            saveLoadHeading = "Saves",
            settingsHeading = "Settings",
            endingsHeading = "Endings",
            galleryHeading = "Gallery",
            historyHeading = "History",
            textSpeed = "Text speed",
            autoSpeed = "Auto speed",
            music = "Music",
            sfx = "Sounds",
            voice = "Voice",
            fullScreen = "Full screen",
            skipUnread = "Skip unread text",
            language = "Language",
            endingHidden = "???",
            galleryLocked = "???",
            auto = "Auto",
            skip = "Skip",
            history = "History",
            quickSave = "Quick save",
            quickLoad = "Quick load",
            saved = "Saved",
            option = "Option",
            rollback = "Rollback",
            saveLoad = SaveLoadView.Texts.English,
        };
    }
}

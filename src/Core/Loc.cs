// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Markup;

namespace VILauncher.Core
{
    /// <summary>Interface texts. XAML binds them with {c:L Key}; changing <see cref="Lang"/> updates
    /// every bound text at once.</summary>
    public sealed class Loc : INotifyPropertyChanged
    {
        public static Loc I { get; } = new Loc();
        string lang = "ru";
        public event PropertyChangedEventHandler PropertyChanged;

        public string Lang
        {
            get => lang;
            set
            {
                var v = value == "en" ? "en" : "ru";
                if (v == lang) return;
                lang = v;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Lang)));
            }
        }

        public string this[string key] => Get(key);

        public string Get(string key)
        {
            if (Texts.TryGetValue(key, out var t)) return lang == "en" ? t.En : t.Ru;
            return key;
        }

        public static string T(string key) => I.Get(key);
        public static string F(string key, params object[] args) => string.Format(I.Get(key), args);

        static readonly Dictionary<string, (string Ru, string En)> Texts = new Dictionary<string, (string, string)>
        {
            ["TabHome"] = ("Главная", "Home"),
            ["TabGame"] = ("Игра", "Game"),
            ["TabSettings"] = ("Настройки", "Settings"),
            ["TabLog"] = ("Журнал", "Log"),
            ["Play"] = ("Играть", "Play"),
            ["Playing"] = ("Игра запущена", "Playing"),
            ["GameGone"] = ("Игра закрыта — можно запускать снова.", "The game closed: you can start it again."),
            ["WarmShaders"] = ("Подготовить шейдеры игры", "Prepare the game's shaders"),
            ["WarmPlay"] = ("Подготовить шейдеры", "Prepare shaders"),
            ["WarmShadersShort"] = ("Шейдеры", "Shaders"),
            ["WarmPipelinesShort"] = ("Конвейеры", "Pipelines"),
            ["WarmOnce"] = ("Один раз на сборку · сначала шейдеры, затем конвейеры; первый запуск после обновления будет быстрее", "Once per build · shaders first, then pipelines; the first launch after an update is faster"),
            ["WarmRunning"] = ("Подготовка шейдеров…", "Preparing shaders…"),
            ["WarmShadersStage"] = ("Подготовка шейдеров…", "Preparing shaders…"),
            ["WarmPipelines"] = ("Подготовка конвейеров (только новых)…", "Preparing pipelines (new ones)…"),
            ["WarmLong"] = ("Шейдеры и конвейеры готовятся один раз на сборку. Первый раз может занять долго; прогресс — рядом с кнопкой «Играть», подготовку можно остановить.", "Shaders and pipelines are prepared once per build. The first run can take a long time; progress is beside the Play button and can be stopped."),
            ["WarmStopHint"] = ("Нажмите, чтобы остановить подготовку.", "Click to stop preparing."),
            ["WarmStop"] = ("Остановить", "Stop"),
            ["WarmResume"] = ("Продолжить", "Resume"),
            ["WarmRetry"] = ("Повторить", "Retry"),
            ["WarmFailedPlay"] = ("Подготовка не удалась — нажмите «Повторить», чтобы попробовать снова. Подробности в журнале.", "Preparation failed: click Retry to try again. See the log."),
            ["WarmStoppedPlay"] = ("Подготовка остановлена — нажмите «Продолжить», чтобы продолжить с того же места.", "Preparation stopped: click Resume to continue from where it was."),
            ["PrepShaders"] = ("Перевод шейдеров", "Translating shaders"),
            ["PrepPipelines"] = ("Сборка конвейеров", "Building pipelines"),
            ["PrepStarting"] = ("Готовимся…", "Getting ready…"),
            ["PrepPaused"] = ("Подготовка остановлена", "Preparation stopped"),
            ["PrepFailed"] = ("Подготовка не удалась", "Preparation failed"),
            ["PrepFile"] = ("Файл {0} из {1}", "File {0} of {1}"),
            ["PrepShadersN"] = ("{0} шейдеров", "{0} shaders"),
            ["PrepPipesN"] = ("{0} из {1} конвейеров", "{0} of {1} pipelines"),
            ["PrepRate"] = ("{0}/с", "{0}/s"),
            ["PrepEtaSoon"] = ("Осталось: оценка…", "Time left: estimating…"),
            ["PrepEta"] = ("Осталось ~{0}", "~{0} left"),
            ["PrepElapsed"] = ("прошло {0}", "{0} elapsed"),
            ["PrepLibrary"] = ("Запись в библиотеку конвейеров", "Pipeline library"),
            ["PrepSaving"] = ("Сохранение библиотеки", "Saving the library"),
            ["PrepStepOf"] = ("{0} · шаг {1} из 3", "{0} · step {1} of 3"),
            ["PrepLibN"] = ("{0} из {1} в библиотеке", "{0} of {1} in the library"),
            ["PrepRound"] = ("повтор, круг {0} из {1}", "again, round {0} of {1}"),
            ["PrepNoneNew"] = ("новых нет: всё уже готово", "none new: all made before"),
            ["PrepNotTranslated"] = ("{0} не переводятся", "{0} do not translate"),
            ["PrepOpening"] = ("открываю библиотеку…", "opening the library…"),
            ["PrepSavingNote"] = ("запись на диск, это последний шаг", "writing it to disk, the last step"),
            ["PrepAlmost"] = ("почти готово", "almost done"),
            ["PrepNextPipelines"] = ("дальше: конвейеры", "next: pipelines"),
            ["PrepNextLibrary"] = ("дальше: библиотека", "next: the library"),
            ["WarmDone"] = ("Шейдеры подготовлены", "Shaders prepared"),
            ["WarmDoneHint"] = ("Сборка {0} · можно повторить после обновления драйвера", "Build {0} · run it again after a driver update"),
            ["WarmFailed"] = ("Не удалось подготовить шейдеры", "Shader preparation failed"),
            ["WarmStopped"] = ("Подготовка шейдеров остановлена", "Shader preparation stopped"),
            ["WarmGame"] = ("Сначала закройте игру", "Close the game first"),
            ["WarmReady"] = ("Шейдеры готовы — можно играть", "Shaders are ready: play"),
            ["StopGame"] = ("Закрыть игру", "Close the game"),
            ["StopShort"] = ("Остановить", "Stop"),
            ["StopGameHint"] = ("Нажмите, чтобы остановить игру.", "Click to stop the game."),
            ["Restarting"] = ("Перезапуск игры…", "Restarting the game…"),
            ["Starting"] = ("Запуск игры…", "Starting the game…"),
            ["FsrFetch"] = ("Скачивание FSR 4…", "Getting FSR 4…"),
            ["FsrFetchNote"] = ("Файл AMD с GitHub AMD (55 МБ), один раз.", "AMD's file from AMD's GitHub (55 MB), once."),
            ["FsrFailed"] = ("FSR 4 не скачался: игра запустится без него.", "FSR 4 could not be fetched: the game starts without it."),
            ["PreloadNote"] = ("Сначала готовятся все шейдеры: это может занять время.", "Every shader is made first: this can take a while."),
            ["BuildLine"] = ("Darner {0}", "Darner {0}"),
            ["BuildLineCnf"] = ("CNF (larp) {0}", "CNF (larp) {0}"),
            ["CnfPipesStage"] = ("Игра готовит конвейеры", "The game is making its pipelines"),
            ["CnfPipesQueued"] = ("CNF: в очереди {0} конвейеров из прошлых запусков — игра ждёт их в меню (полоса вверху экрана).", "CNF: {0} pipelines from earlier runs queued; the game waits for them at its menu (the bar across the top)."),
            ["CnfPipesDone"] = ("CNF: все {0} конвейеров готовы за {1}, игра принимает ввод.", "CNF: all {0} pipelines made in {1}; the game takes input."),
            ["CnfPipesLast"] = ("в прошлый раз {0}", "last time {0}"),
            ["CnfPipesReady"] = ("{0} конвейеров готово", "{0} pipelines ready"),
            ["MissingCnf"] = ("CNF ещё не установлен — нажмите «Установить».", "CNF is not installed yet: press Install."),
            ["CnfGameRunning"] = ("Сначала закройте игру: larp.exe ещё работает.", "Close the game first: larp.exe is still running."),
            ["GameInfoCnf"] = ("Настройки CNF (larp): то же, что меню F10 в игре, плюс запуск и управление. Пишутся в его файлы settings.ini, options.ini и controls.ini.", "CNF (larp) settings: the same as the game's F10 menu, plus starting and controls. Written to its settings.ini, options.ini and controls.ini."),
            ["RowEngine"] = ("Движок игры", "Game engine"),
            ["DescEngine"] = ("CNF (larp) — быстрее, ставится готовым из его выпусков. Darner — собирается здесь с нашим интерфейсом. У каждого свои настройки и сохранения.", "CNF (larp): faster, installed ready-made from its releases. Darner: built here with our interface. Each has its own settings and saves."),
            ["EngineNow"] = ("Движок: {0}", "Engine: {0}"),
            ["UpdStep_cnfdownload"] = ("Скачивание CNF {0}…", "Downloading CNF {0}…"),
            ["UpdStep_cnfunpack"] = ("Установка CNF {0}…", "Installing CNF {0}…"),
            ["UpdDownloadingCnf"] = ("Скачивание CNF {0}: {1} из {2} МБ", "Downloading CNF {0}: {1} of {2} MB"),
            ["UpdDoneCnf"] = ("CNF {0} установлен", "CNF {0} is installed"),
            ["CnfBlobsAdopted"] = ("Готовые пайплайны Americas Launcher подключены: {0}", "Americas Launcher's compiled pipelines put to use: {0}"),
            ["UpdDoneCnfMenu"] = ("CNF {0} с меню VI установлен (F1)", "CNF {0} with the VI menu is installed (F1)"),
            ["UpdStep_cnfclone"] = ("Скачиваю исходники CNF…", "Getting CNF's source…"),
            ["UpdStep_cnffetch"] = ("Получаю релизы CNF…", "Getting CNF's releases…"),
            ["UpdStep_cnfpatch"] = ("Переношу меню VI на CNF {0}…", "Putting the VI menu on CNF {0}…"),
            ["UpdErr_cnfclone"] = ("Не удалось скачать исходники CNF: пока будет его собственное меню.", "Could not download CNF's source: its own menu stays for now."),
            ["UpdErr_cnfmenu"] = ("Меню VI ещё не перенесено на CNF {0}: пока работает собственное меню larp, играть можно.", "The VI menu is not on CNF {0} yet: larp's own menu works meanwhile, and the game plays."),
            ["UpdCnfOwnMenu"] = ("меню larp", "larp's menu"),
            ["UpdErr_cnfdownload"] = ("Не удалось скачать CNF {0}. Проверьте интернет и попробуйте ещё раз.", "Could not download CNF {0}. Check the connection and try again."),
            ["UpdErr_cnfcheck"] = ("Скачанный CNF {0} повреждён (контрольная сумма не совпала). Попробуйте ещё раз.", "The CNF {0} download is damaged (its checksum does not match). Try again."),
            ["UpdErr_cnfunpack"] = ("Не удалось установить CNF {0}: файлы не распаковались.", "Could not install CNF {0}: its files did not unpack."),
            ["MissingVictory"] = ("Не найден darner.exe — укажите его в настройках.", "darner.exe not found: set it in Settings."),
            ["MissingGame"] = ("Не найдена игра (game_scarlett_master.exe) — укажите её в настройках.", "The game (game_scarlett_master.exe) not found: set it in Settings."),
            ["Fix"] = ("Указать", "Set"),
            ["GameInfo"] = ("То же, что меню F1 в игре: один файл настроек на двоих.", "The same as the game's F1 menu: one settings file for both."),
            ["ResetAll"] = ("Сбросить", "Reset"),
            ["Recommended"] = ("Рекомендуемые", "Recommended"),
            ["RecApplied"] = ("Настройки подобраны под {0}", "Settings chosen for {0}"),
            ["ResetAllTitle"] = ("Сбросить настройки игры?", "Reset the game settings?"),
            ["ResetAllText"] = ("Всё из меню F1 вернётся к значениям по умолчанию.", "Everything in the F1 menu goes back to its default."),
            ["StopTitle"] = ("Закрыть игру?", "Close the game?"),
            ["StopText"] = ("Несохранённый прогресс пропадёт.", "Unsaved progress is lost."),
            ["RunningTitle"] = ("Игра ещё запущена", "The game is still running"),
            ["RunningText"] = ("Лаунчер читает вывод игры и перезапускает её, поэтому закрывается только вместе с ней.", "The launcher reads the game's output and restarts it, so it closes only together with the game."),
            ["CloseBoth"] = ("Закрыть игру и лаунчер", "Close the game too"),
            ["OpenSettingsFile"] = ("Файл настроек", "Settings file"),
            ["ChangedNote"] = ("Применится при следующем запуске игры", "Applies at the next start of the game"),
            ["GrpPaths"] = ("Игра", "Game"),
            ["RowVictory"] = ("Darner (darner.exe)", "Darner (darner.exe)"),
            ["DescVictory"] = ("Программа, которая запускает игру.", "The program that runs the game."),
            ["RowGame"] = ("Игра", "Game"),
            ["DescGame"] = ("Файл game_scarlett_master.exe в папке игры.", "game_scarlett_master.exe in the game's folder."),
            ["Browse"] = ("Обзор", "Browse"),
            ["AutoFind"] = ("Найти", "Find"),
            ["Searching"] = ("Ищу игру на дисках…", "Looking for the game…"),
            ["GameFound"] = ("Игра найдена: {0}", "Game found: {0}"),
            ["GameNotFound"] = ("Игра не найдена — выберите файл вручную.", "Game not found: pick the file by hand."),
            ["OptHide"] = ("Скрывать лаунчер во время игры", "Hide the launcher while playing"),
            ["DescHide"] = ("Лаунчер вернётся, когда игра закроется, и сам перезапустит её по кнопке «Сохранить и перезапустить».", "It comes back when the game closes, and restarts it for SAVE AND RESTART."),
            ["GrpUpdates"] = ("Обновления Darner", "Darner updates"),
            ["GrpUpdatesCnf"] = ("Обновления CNF (larp)", "CNF (larp) updates"),
            ["RowLangCnf"] = ("Язык лаунчера", "Launcher language"),
            ["UpdInstalled"] = ("Установлена {0}", "Installed: {0}"),
            ["UpdOurs"] = ("с интерфейсом VI", "with the VI interface"),
            ["UpdOfficialBuild"] = ("официальная", "official"),
            ["UpdDevBuild"] = ("сборка не из релиза", "not a release build"),
            ["UpdUnknown"] = ("Версия darner.exe не определена", "darner.exe's version is not known"),
            ["UpdLatest"] = ("Последний релиз: {0} от {1}", "Latest release: {0} of {1}"),
            ["UpdOffline"] = ("Не удалось проверить релизы Darner", "Could not check Darner's releases"),
            ["UpdOfflineCnf"] = ("Не удалось проверить релизы CNF", "Could not check CNF's releases"),
            ["UpdChecking"] = ("Проверяю релизы…", "Checking the releases…"),
            ["UpdCheckingTitle"] = ("Проверка обновлений", "Checking for updates"),
            ["UpdTitle"] = ("Обновление Darner", "Updating Darner"),
            ["UpdTitleCnf"] = ("Обновление CNF", "Updating CNF"),
            ["UpdButton"] = ("Обновление…", "Updating…"),
            ["UpdButtonHint"] = ("Идёт обновление Darner", "Darner is being updated"),
            ["UpdButtonHintCnf"] = ("Идёт обновление CNF", "CNF is being updated"),
            ["UpdWait"] = ("Дождитесь окончания обновления", "Wait for the update to finish"),
            ["UpdPleaseWait"] = ("Подготовка…", "Preparing…"),
            ["SelfUpdFound"] = ("Вышел лаунчер {0} (сейчас {1})", "Launcher {0} is out (this is {1})"),
            ["SelfUpdTitle"] = ("Вышло обновление лаунчера", "A launcher update is out"),
            ["SelfUpdText"] = ("Версия {0} → {1}. Обновление обязательно: лаунчер скачает новую версию с GitHub и перезапустится, это несколько секунд.",
                               "Version {0} → {1}. The update is needed: the launcher downloads the new version from GitHub and starts again, in a few seconds."),
            ["SelfUpdButton"] = ("Обновить", "Update"),
            ["SelfUpdating"] = ("Обновление лаунчера…", "Updating the launcher…"),
            ["SelfUpdatingNote"] = ("Версия {0} с GitHub", "Version {0} from GitHub"),
            ["SelfUpdDone"] = ("Лаунчер {0} скачан, перезапуск", "Launcher {0} downloaded, starting again"),
            ["SelfUpdFailed"] = ("Не удалось обновить лаунчер.", "The launcher could not be updated."),
            ["SelfUpdRetry"] = ("Повторить", "Retry"),
            ["SelfUpdLater"] = ("Позже", "Later"),
            ["UpdEta"] = ("≈ {0} мин", "≈ {0} min"),
            ["UpdEtaSeconds"] = ("≈ {0} с", "≈ {0} s"),
            ["UpdParts"] = ("Компиляция: {0} из {1}", "Compiling: {0} of {1}"),
            ["UpdLinking"] = ("Оптимизация программы (одно ядро)…", "Optimising the program (one core)…"),
            ["UpdLinkingCnf"] = ("Оптимизация программы…", "Optimising the program…"),
            ["UpdFewMinutes"] = ("Несколько минут", "A few minutes"),
            ["UpdBackground"] = ("можно свернуть лаунчер", "you can minimize the launcher"),
            ["UpdUpToDate"] = ("Стоит последняя версия", "This is the latest"),
            ["UpdCheck"] = ("Проверить", "Check"),
            ["UpdNow"] = ("Обновить", "Update"),
            ["UpdOfficial"] = ("Официальная", "Official"),
            ["UpdSkip"] = ("Пропустить", "Skip"),
            ["ToolsTitle"] = ("Нужны инструменты для сборки", "Build tools needed"),
            ["ToolsText"] = ("Чтобы собрать Darner с интерфейсом VI, на компьютере нужно:\n\n{0}\n\nЛаунчер установит это сам с официальных сайтов через winget: примерно 3–6 ГБ и 10–20 минут. Windows может спросить разрешение. Устанавливая, вы принимаете лицензии этих программ.",
                             "To build Darner with the VI interface, this PC needs:\n\n{0}\n\nThe launcher installs them itself from their publishers with winget: about 3–6 GB and 10–20 minutes. Windows may ask for permission. Installing them, you accept their licences."),
            ["ToolsInstall"] = ("Установить всё", "Install all"),
            ["ToolsInstalling"] = ("Устанавливаю {0} ({1} из {2})…", "Installing {0} ({1} of {2})…"),
            ["ToolsPanelTitle"] = ("Установка инструментов", "Installing the build tools"),
            ["ToolsDone"] = ("Инструменты установлены, начинаю сборку", "Build tools installed, building"),
            ["ToolsFailed"] = ("Не удалось установить {0}: подробности в журнале.", "Could not install {0}: see the log."),
            ["ToolsNoWinget"] = ("Установите недостающие инструменты и снова нажмите «Установить».", "Install the missing tools, then press Install again."),
            ["ToolsManualText"] = ("Чтобы собрать Darner с интерфейсом VI, на компьютере нужно:\n\n{0}\n\nНа этом компьютере нет winget, поэтому лаунчер не может поставить их сам. Откройте страницы загрузки, установите программы (для Build Tools отметьте «Разработка классических приложений на C++») и снова нажмите «Установить».",
                                   "To build Darner with the VI interface, this PC needs:\n\n{0}\n\nThis PC has no winget, so the launcher cannot install them itself. Open the download pages, install them (for the Build Tools, tick \"Desktop development with C++\") and press Install again."),
            ["ToolsOpenPages"] = ("Открыть страницы загрузки", "Open the download pages"),
            ["UpdInstallShort"] = ("Установить", "Install"),
            ["UpdTo"] = ("до {0}", "to {0}"),
            ["UpdSkipped"] = ("Обновление {0} отложено — оно появится снова при следующем запуске", "Update {0} put off: it comes back the next time the launcher starts"),
            ["RowOfficial"] = ("Официальная версия релиза", "The release's own darner.exe"),
            ["DescOfficial"] = ("Без нашего меню F1, перезапуска через лаунчер и оформления окна — на случай, если наша сборка не получается.", "Without our F1 menu, restarts through the launcher and window: for when our build fails."),
            ["UpdStep_clone"] = ("Скачиваю исходники Darner…", "Getting Darner's source…"),
            ["UpdStep_fetch"] = ("Получаю релизы…", "Getting the releases…"),
            ["UpdStep_checkout"] = ("Беру исходники {0}…", "Taking {0}'s source…"),
            ["UpdStep_patch"] = ("Переношу интерфейс VI на {0}…", "Putting the VI interface on {0}…"),
            ["UpdStep_build"] = ("Собираю {0}…", "Building {0}…"),
            ["UpdStep_download"] = ("Скачиваю {0}…", "Downloading {0}…"),
            ["UpdBuilding"] = ("Собираю {0}: готово модулей — {1}", "Building {0}: {1} parts done"),
            ["UpdErr_patch"] = ("Наш интерфейс не переносится на {0} сам: можно поставить официальную версию или подождать нашу.", "Our interface does not go onto {0} by itself: install the official one, or wait for ours."),
            ["UpdErr_build"] = ("Сборка {0} не удалась: подробности в журнале.", "Building {0} failed: see the log."),
            ["UpdErr_fetch"] = ("Не удалось получить исходники Darner.", "Could not get Darner's source."),
            ["UpdErr_clone"] = ("Не удалось скачать исходники Darner.", "Could not download Darner's source."),
            ["UpdErr_checkout"] = ("Не удалось взять исходники {0}.", "Could not take {0}'s source."),
            ["UpdErr_download"] = ("Не удалось скачать {0}.", "Could not download {0}."),
            ["UpdErr_tools"] = ("Для сборки нужны git и Rust: без них — только официальная версия.", "Building needs git and Rust: without them, only the official one."),
            ["UpdDone"] = ("Darner обновлён до {0}", "Darner updated to {0}"),
            ["UpdWaiting"] = ("{0} готова — встанет, когда закроете игру", "{0} is ready: it goes in when the game closes"),
            ["UpdAvailable"] = ("Вышла {0} — собираю с нашим интерфейсом", "{0} is out: building it with our interface"),
            ["OfficialTitle"] = ("Поставить официальную версию?", "Install the official version?"),
            ["OfficialText"] = ("В ней не будет нашего меню F1, перезапуска через лаунчер и оформления окна игры. Текущая версия останется рядом.", "It has none of our F1 menu, restarts through the launcher or game window. The current one stays beside it."),
            ["Install"] = ("Поставить", "Install"),
            ["ClearNote"] = ("Сначала удаляются собранные шейдеры.", "The shaders made so far are deleted first."),
            ["GrpUi"] = ("Интерфейс", "Interface"),
            ["RowLang"] = ("Язык (и меню F1 в игре)", "Language (also the game's F1 menu)"),
            ["OptSounds"] = ("Звуки интерфейса", "Interface sounds"),
            ["OptAnim"] = ("Анимации", "Animations"),
            ["OptSlideshow"] = ("Смена фона", "Background slideshow"),
            ["RowBg"] = ("Фоновые картинки", "Background pictures"),
            ["OpenFolder"] = ("Открыть папку", "Open folder"),
            ["GrpAbout"] = ("О программе", "About"),
            ["VersionLine"] = ("Версия {0}", "Version {0}"),
            ["License"] = ("GPL-3.0-or-later. Лаунчер не содержит файлов игры: он запускает Darner с вашей копией.", "GPL-3.0-or-later. No game files inside: it starts Darner with your own copy."),
            ["ConfigFile"] = ("Файл настроек лаунчера", "Launcher settings file"),
            ["Copy"] = ("Копировать", "Copy"),
            ["Clear"] = ("Очистить", "Clear"),
            ["OpenGameLogs"] = ("Логи игры", "Game logs"),
            ["LogEmpty"] = ("Здесь появится вывод игры.", "The game's output shows here."),
            ["LogStart"] = ("VI-Launcher {0}", "VI-Launcher {0}"),
            ["LogLaunch"] = ("Запуск: {0}", "Starting: {0}"),
            ["LogExited"] = ("Игра закрыта (код {0})", "The game closed (code {0})"),
            ["LaunchFailed"] = ("Не удалось запустить: {0}", "Could not start: {0}"),
            ["Close"] = ("Закрыть", "Close"),
            ["Cancel"] = ("Отмена", "Cancel"),
            ["Minimize"] = ("Свернуть", "Minimize"),
            ["Maximize"] = ("Развернуть", "Maximize"),
            ["CloseApp"] = ("Закрыть", "Close"),
            ["Copied"] = ("Скопировано", "Copied"),
        };
    }

    /// <summary>{c:L Key}: a live-updating binding to an interface text.</summary>
    public sealed class L : MarkupExtension
    {
        public L() { }
        public L(string key) { Key = key; }
        [ConstructorArgument("key")] public string Key { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider) =>
            new Binding("[" + Key + "]") { Source = Loc.I, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
    }
}

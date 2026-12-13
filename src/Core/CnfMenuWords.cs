// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VILauncher.Core
{
    /// <summary>
    /// What CNF's F1 menu (larp with our interface) shows of the launcher, as Darner's did: the
    /// launcher's mark (<c>LARP_VI_ICON</c>) and its own words for the rows (<c>LARP_VI_WORDS</c>):
    /// the names of the settings page, values in words, and what each does in plain words.
    /// Both written at each start; larp reads them once.
    /// </summary>
    public static class CnfMenuWords
    {
        /// <summary>The launcher's mark as raw pixels for larp's painter: "VIBGRA01", width and
        /// height (little-endian), then premultiplied BGRA rows. Made when the launcher is newer;
        /// empty if it cannot be made.</summary>
        public static string IconFile()
        {
            var path = Path.Combine(Cnf.MenuFiles, "vi-menu-icon.bgra");
            try
            {
                var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < File.GetLastWriteTimeUtc(exe))
                {
                    const int size = 256;
                    var bmp = Icon.Render(Icon.Mark(), size);
                    var px = new byte[size * size * 4];
                    bmp.CopyPixels(px, size * 4, 0);
                    Directory.CreateDirectory(Cnf.MenuFiles);
                    using (var w = new BinaryWriter(File.Create(path)))
                    {
                        w.Write(Encoding.ASCII.GetBytes("VIBGRA01"));
                        w.Write((uint)size);
                        w.Write((uint)size);
                        w.Write(px);
                    }
                }
            }
            catch { }
            return File.Exists(path) ? path : "";
        }

        /// <summary>The words file in the launcher's language (<paramref name="ru"/>); empty if it
        /// cannot be written.</summary>
        public static string Write(bool ru)
        {
            var path = Path.Combine(Cnf.MenuFiles, "vi-menu-words.txt");
            try
            {
                var lines = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["lang"] = ru ? "ru" : "en" };
                void Put(string key, string text)
                {
                    if (!string.IsNullOrWhiteSpace(text)) lines[key] = text.Replace("\r", " ").Replace("\n", " ").Trim();
                }

                // The page's names of values, for any row. A "default" stays unwritten:
                // larp then shows the value the game itself has, as the Advanced tab needs
                // ("title (medium)" rather than "As in the game").
                foreach (var kv in Cnf.ValueNames)
                    if (kv.Key != "default") Put("value.*." + kv.Key, ru ? kv.Value.Ru : kv.Value.En);
                // The settings page's own names: larp's keys after the file's prefix (larp:, vil:, ctl:, opt:).
                foreach (var m in Cnf.Catalog().Items)
                {
                    var key = m.Var.Substring(m.Var.IndexOf(':') + 1);
                    Put("label." + key, ru ? m.Ru : m.En);
                    foreach (var v in m.Values)
                        if (v.Value != "default") Put("value." + key + "." + v.Value, ru ? v.Ru : v.En);
                }
                // Rows the page has not, and names better in the game's menu than on the page.
                foreach (var kv in Labels) Put("label." + kv.Key, ru ? kv.Value.Ru : kv.Value.En);
                foreach (var kv in Values) Put("value." + kv.Key, ru ? kv.Value.Ru : kv.Value.En);
                foreach (var kv in Abouts) Put("about." + kv.Key, ru ? kv.Value.Ru : kv.Value.En);

                Directory.CreateDirectory(Cnf.MenuFiles);
                File.WriteAllText(path, string.Join("\r\n", lines.Select(kv => kv.Key + " = " + kv.Value)) + "\r\n", new UTF8Encoding(false));
            }
            catch { }
            return File.Exists(path) ? path : "";
        }

        static readonly Dictionary<string, (string En, string Ru)> Labels = new Dictionary<string, (string, string)>
        {
            ["graphics_preset"] = ("Performance preset", "Пресет «Производительность»"),
            ["fg_backend"] = ("Frame pacing", "Темп сгенерированных кадров"),
            ["mfg_unlocker"] = ("MFG Unlocker (mod, RTX 20/30)", "MFG Unlocker (мод, RTX 20/30)"),
            ["display_mode"] = ("Window mode", "Режим окна"),
            ["stretch"] = ("Stretch to the window", "Растянуть на всё окно"),
            ["controls"] = ("Input mode", "Режим ввода"),
            ["prompts"] = ("Button prompts", "Подсказки кнопок"),
            ["ds_triggers"] = ("DualSense adaptive triggers", "Адаптивные курки DualSense"),
            ["perf_overlay"] = ("Stats panel at start (F2)", "Панель статистики при запуске (F2)"),
            ["advisor"] = ("Start-up advice in the log", "Советы при запуске (в журнале)"),
            ["stream_budget"] = ("Video memory for textures", "Видеопамять под текстуры"),
            ["card_budget"] = ("Video memory limit", "Предел видеопамяти"),
            ["frame_rate"] = ("Frame rate cap", "Ограничение кадров"),
            ["resolution"] = ("Resolution", "Разрешение"),
            ["sync_interval"] = ("V-Sync", "Вертикальная синхронизация"),
            ["language"] = ("Language", "Язык"),
            ["heap"] = ("NVIDIA shader memory", "Память шейдеров NVIDIA"),
            ["see"] = ("Menu see-through", "Прозрачность меню"),
            ["restart"] = ("Restart the game", "Перезапуск игры"),
            ["console"] = ("Console", "Консоль"),
            ["keyboard_driving"] = ("Keyboard driving (W gas, S brake)", "Езда с клавиатуры (W газ, S тормоз)"),
            ["vehicle_auto_center"] = ("Vehicle camera centres itself", "Камера в машине возвращается за спину"),
            ["sensitivity"] = ("Mouse sensitivity", "Чувствительность мыши"),
            ["nvapi_cvv"] = ("CPU-visible video memory (NVIDIA)", "Видеопамять, видимая процессору (NVIDIA)"),
            ["scaling_mode"] = ("Game's render scale", "Масштаб рендера игры"),
        };

        /// <summary>Values by key and value as larp keeps them ("*" for any row).</summary>
        static readonly Dictionary<string, (string En, string Ru)> Values = new Dictionary<string, (string, string)>
        {
            ["*.off"] = ("Off", "Выкл"),
            ["*.on"] = ("On", "Вкл"),
            ["*.auto"] = ("Auto", "Авто"),
            ["upscaler.default"] = ("Auto", "Авто"),
            ["frame_generator.default"] = ("Auto", "Авто"),
            ["taa.default"] = ("Auto", "Авто"),
            ["graphics_preset.performance"] = ("Off", "Выкл"),
            ["graphics_preset.restore"] = ("On", "Вкл"),
            ["fg_backend.ngx"] = ("Standard", "Обычный"),
            ["fg_backend.streamline"] = ("NVIDIA Streamline (steadier)", "NVIDIA Streamline (ровнее)"),
            ["display_mode.windowed"] = ("Window", "В окне"),
            ["display_mode.borderless"] = ("Full screen (no border)", "Во весь экран (без рамки)"),
            ["controls.auto"] = ("Auto (gamepad and keyboard)", "Авто (геймпад и клавиатура)"),
            ["controls.mnk"] = ("Keyboard and mouse", "Клавиатура и мышь"),
            ["controls.pad"] = ("Gamepad only", "Только геймпад"),
            ["prompts.keys"] = ("Keyboard keys", "Клавиши клавиатуры"),
            ["vehicle_auto_center.1"] = ("On", "Вкл"),
            ["vehicle_auto_center.auto"] = ("After 1.5 s", "Через 1,5 с"),
            ["vehicle_auto_center.0"] = ("Off", "Выкл"),
            ["stream_budget.default"] = ("The game's own", "Как в игре"),
            ["card_budget.default"] = ("Auto", "Авто"),
            ["frame_rate.0"] = ("None", "Без ограничения"),
            ["sync_interval.0"] = ("Off", "Выкл"),
            ["sync_interval.1"] = ("Every refresh", "Каждое обновление экрана"),
            ["sync_interval.2"] = ("Every second refresh", "Каждое второе обновление"),
        };

        /// <summary>What each row does, in a sentence or two (the box under the list).</summary>
        static readonly Dictionary<string, (string En, string Ru)> Abouts = new Dictionary<string, (string, string)>
        {
            ["graphics_preset"] = ("Turns on the fastest picture: DLSS or FSR at ultra performance and lighter textures. Turn it off to get your own settings back.",
                "Включает самую быструю картинку: DLSS или FSR в режиме максимальной производительности и облегчённые текстуры. Выключите — вернутся ваши настройки."),
            ["upscaler"] = ("What makes the picture bigger: NVIDIA DLSS, AMD FSR or DittoSR. The game draws a smaller picture and it is upscaled — more FPS at nearly the same look.",
                "Чем увеличивать картинку: NVIDIA DLSS, AMD FSR или DittoSR. Игра рисует картинку меньше, а апскейлер её увеличивает — больше FPS почти без потери качества."),
            ["upscaler_mode"] = ("How small the game draws before upscaling: Quality looks best, Performance is faster. The size the game draws at is shown beside it.",
                "Насколько меньше рисует игра перед увеличением: «Качество» выглядит лучше всего, «Производительность» быстрее. Рядом показан размер, в котором рисует игра."),
            ["scaling_mode"] = ("The game's own render size, used only when DLSS and FSR are off.",
                "Собственный размер рендера игры. Работает, только когда DLSS и FSR выключены."),
            ["upscaler_sharpening"] = ("Sharpens the upscaled picture. Off keeps it as the upscaler makes it.",
                "Добавляет резкость увеличенной картинке. «Выкл» — как её делает апскейлер."),
            ["frame_generation"] = ("Extra frames drawn between the game's own: 2x doubles the FPS you see. Needs DLSS, FSR or DittoSR on.",
                "Дополнительные кадры между кадрами игры: 2x удваивает FPS на экране. Нужен включённый DLSS, FSR или DittoSR."),
            ["frame_generator"] = ("What makes the extra frames: NVIDIA DLSS on RTX 40 and newer, AMD FSR on other cards.",
                "Чем делать дополнительные кадры: NVIDIA DLSS на RTX 40 и новее, AMD FSR на остальных картах."),
            ["fg_backend"] = ("Who paces the generated frames: larp itself, or NVIDIA Streamline for steadier frame times (needs its files). After a restart.",
                "Кто выдаёт сгенерированные кадры: сам larp или NVIDIA Streamline — время кадра ровнее (нужны его файлы). После перезапуска."),
            ["mfg_unlocker"] = ("Someone else's mod: 3x and more frame generation on RTX 40/50, and frame generation on RTX 20/30. After a restart.",
                "Сторонний мод: генерация 3x и больше на RTX 40/50 и генерация кадров на RTX 20/30. После перезапуска."),
            ["reflex"] = ("Less delay between your input and the screen. Boost also keeps the card at its top clock. NVIDIA cards.",
                "Меньше задержка между нажатием и картинкой. Boost ещё держит видеокарту на максимальной частоте. Для карт NVIDIA."),
            ["taa"] = ("The game's own anti-aliasing. It is off by itself while DLSS or FSR is on: they smooth edges themselves.",
                "Собственное сглаживание игры. С DLSS или FSR оно выключается само: они сглаживают края сами."),
            ["texture_detail"] = ("Lighter textures for a card whose video memory fills: each level down takes about three quarters off.",
                "Облегчённые текстуры для видеокарты, у которой заканчивается память: каждый уровень ниже экономит около трёх четвертей."),
            ["gamma"] = ("How light the dark and middle tones are. 15 is the game's own.",
                "Насколько светлые тёмные и средние тона. 15 — как в игре."),
            ["exposure"] = ("Makes the whole picture lighter or darker, at once.",
                "Делает всю картинку светлее или темнее, сразу."),
            ["motion_blur"] = ("The game's blur when the camera moves fast.",
                "Размытие игры при быстром движении камеры."),
            ["console"] = ("Which Xbox the game thinks it runs on: Series X has more detail, Series S is faster. After a restart.",
                "На какой Xbox игра думает, что запущена: Series X — больше деталей, Series S — быстрее. После перезапуска."),
            ["display_mode"] = ("In a window or full screen without a border. Alt+Enter switches it while playing.",
                "В окне или во весь экран без рамки. Во время игры переключается Alt+Enter."),
            ["resolution"] = ("The size of the picture the game makes.",
                "Размер картинки, которую делает игра."),
            ["frame_rate"] = ("The most frames a second the game makes. The game was made for 30 and 60.",
                "Сколько кадров в секунду игра делает самое большее. Игра рассчитана на 30 и 60."),
            ["sync_interval"] = ("Waits for the screen's refresh: no tearing, a little more delay.",
                "Ждёт обновления экрана: без разрывов картинки, но чуть больше задержка."),
            ["stretch"] = ("Fills the whole window with the picture instead of keeping its shape with bars.",
                "Растягивает картинку на всё окно вместо полос по краям."),
            ["hud_placement"] = ("Where the radar is on an ultrawide screen.",
                "Где радар на ультрашироком экране."),
            ["hud_scale"] = ("The radar's size.", "Размер радара."),
            ["first_person"] = ("The view from the character's eyes, on foot and driving. F7 switches it too.",
                "Вид из глаз персонажа, пешком и за рулём. Переключается и клавишей F7."),
            ["controls"] = ("What you play with: gamepad and keyboard together, keyboard and mouse only, or gamepad only. After a restart.",
                "Чем играть: геймпад и клавиатура вместе, только клавиатура и мышь или только геймпад. После перезапуска."),
            ["sensitivity"] = ("How fast the camera turns with the mouse. 1 is the default.",
                "Как быстро камера поворачивается мышью. 1 — по умолчанию."),
            ["invert_y"] = ("Mouse forward looks down.", "Мышь вперёд — взгляд вниз."),
            ["wheel_invert"] = ("The mouse wheel scrolls the other way.", "Колёсико мыши крутится в обратную сторону."),
            ["vehicle_auto_center"] = ("The camera turns back behind the vehicle after you move it with the mouse.",
                "Камера сама возвращается за машину после поворота мышью."),
            ["keyboard_driving"] = ("W and S are gas and brake in cars, boats and on bikes. After a restart.",
                "W и S — газ и тормоз в машинах, лодках и на мотоциклах. После перезапуска."),
            ["prompts"] = ("Which buttons the game shows: by the controller connected, Xbox, PlayStation or keyboard keys.",
                "Какие кнопки показывает игра: по подключённому контроллеру, Xbox, PlayStation или клавиши клавиатуры."),
            ["ds_triggers"] = ("The game's trigger effects and rumble on a DualSense.",
                "Эффекты и отдача курков игры на DualSense."),
            ["language"] = ("The language of this menu and the stats panel.", "Язык этого меню и панели статистики."),
            ["perf_overlay"] = ("Shows the stats panel from the start; F2 shows or hides it.",
                "Показывать панель статистики сразу при запуске; F2 показывает и скрывает её."),
            ["advisor"] = ("Checks at the start (shader memory, RAM speed), written to the log.",
                "Проверки при запуске (память шейдеров, частота ОЗУ) — пишутся в журнал."),
            ["stream_budget"] = ("Video memory the game streams textures into. Lower it for a card with less memory.",
                "Сколько видеопамяти игра отдаёт под текстуры. Уменьшите для карты с небольшой памятью."),
            ["card_budget"] = ("The most video memory larp uses.", "Сколько видеопамяти larp использует самое большее."),
            ["heap"] = ("The driver's memory for shaders. At the default 512 MB the game can crash; 1024 or 2048 MB avoids it. Asks for administrator rights; after a restart.",
                "Память драйвера под шейдеры. На стандартных 512 МБ игра может вылетать; 1024 или 2048 МБ этого не допускают. Просит права администратора; после перезапуска."),
            ["nvapi_cvv"] = ("For NVIDIA cards with Resizable BAR on older Windows or RTX 20. Off by default; after a restart.",
                "Для карт NVIDIA с Resizable BAR на старой Windows или RTX 20. По умолчанию выключено; после перезапуска."),
            ["see"] = ("How much of the game shows through the menu.", "Насколько игра видна сквозь меню."),
            ["restart"] = ("Closes the game and starts it again to use the changes that wait for a restart. Unsaved progress is lost.",
                "Закрывает игру и сразу запускает снова, чтобы применить изменения, ждущие перезапуска. Несохранённый прогресс пропадёт."),
        };
    }
}

VI-Launcher — установка
=======================

1. Запустите установщик и выберите «Установить».
2. Откройте VI-Launcher (ярлык на рабочем столе или в меню «Пуск»).
3. В «Настройках» укажите файл игры game_scarlett_master.exe (или нажмите «Найти»).
4. На главной нажмите «Установить»: лаунчер скачает исходники последнего релиза
   VIctory-NVIDIA и соберёт victory.exe с интерфейсом VI. Это займёт несколько минут.
   Для сборки нужны git, Rust и Visual Studio Build Tools с C++. Если чего-то нет,
   лаунчер покажет окно со списком и по «Установить всё» поставит это сам
   с официальных сайтов (примерно 3–6 ГБ и 10–20 минут).
5. Нажмите «Играть».
   После новой сборки «Играть» сначала готовит шейдеры (один раз на сборку);
   прогресс виден в карточке рядом с кнопкой.

Когда выходит новый релиз VIctory-NVIDIA, на главной появляются «Обновить | Пропустить».

Где что лежит:
- лаунчер: %LOCALAPPDATA%\Programs\VI-Launcher
- victory.exe: %LOCALAPPDATA%\VI-Launcher\victory\victory.exe
- настройки лаунчера: %APPDATA%\VI-Launcher\config.json
- фоны: %APPDATA%\VI-Launcher\backgrounds (при первом запуске распаковываются из exe)

Важно:
- Игра в установщик не входит — нужна папка с игрой, где лежит game_scarlett_master.exe.
- Нужен Windows 10/11 с .NET Framework 4.8 (в Windows 10/11 он уже есть).
- Если Windows SmartScreen предупредит, нажмите «Подробнее» → «Выполнить всё равно».

VI-Launcher — setup
===================

1. Run the installer and choose Install.
2. Open VI-Launcher from the desktop or Start menu.
3. In Settings, point it at game_scarlett_master.exe (or press Find).
4. On Home, press Install: the launcher gets the newest VIctory-NVIDIA release's source and
   builds victory.exe with the VI interface. It takes a few minutes. The build needs git,
   Rust and the Visual Studio Build Tools with C++; when one is missing, the launcher lists it
   and installs it from its publisher with "Install all" (about 3–6 GB, 10–20 minutes).
5. Press Play.

The game itself is not included; you need the game folder with game_scarlett_master.exe.
Windows 10/11 with .NET Framework 4.8 is required.

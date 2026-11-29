VI-Launcher — установка
=======================

1. Запустите установщик и выберите «Установить».
2. После установки откройте VI-Launcher (ярлык на рабочем столе или в меню «Пуск»).
3. В «Настройках» укажите файл игры game_scarlett_master.exe (или нажмите «Найти»).
   victory.exe уже установлен вместе с лаунчером — собирать его отдельно не нужно.
4. Нажмите «Играть».
   После установки новой сборки кнопка «Играть» сначала готовит шейдеры и конвейеры
   (один раз на сборку). Это может занять время; прогресс — в карточке рядом с кнопкой:
   этап, сколько сделано, сколько осталось и сколько прошло. Во время подготовки
   наведение на кнопку с процентами превращает её в красную «Остановить».
   Если остановить подготовку или она не удалась, в карточке появляется
   «Продолжить»/«Повторить», а «Играть» уже запускает игру.

Где что лежит:
- лаунчер: %LOCALAPPDATA%\Programs\VI-Launcher
- victory.exe: %LOCALAPPDATA%\VI-Launcher\victory\victory.exe
- настройки лаунчера: %APPDATA%\VI-Launcher\config.json
- фоны: %APPDATA%\VI-Launcher\backgrounds (при первом запуске распаковываются из exe)

Важно:
- Игра в установщик не входит — нужна папка с игрой, где лежит game_scarlett_master.exe.
- Нужен Windows 10/11 с .NET Framework 4.8 (в Windows 10/11 он уже есть).
- Если Windows SmartScreen предупредит, нажмите «Подробнее» → «Выполнить всё равно».
- Установленный victory.exe уже собран с интерфейсом VI. Когда выходит новый релиз VIctory-NVIDIA,
  на главной появляются «Обновить | Пропустить».

VI-Launcher — setup
===================

1. Run the installer and choose Install.
2. Open VI-Launcher from the desktop or Start menu.
3. In Settings, point it at game_scarlett_master.exe (or press Find).
   victory.exe is installed with the launcher; you do not need to build it.
4. Press Play.

The game itself is not included; you need the game folder with
game_scarlett_master.exe. Windows 10/11 with .NET Framework 4.8 is required.

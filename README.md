<h1 align="center">VI-Launcher</h1>

<p align="center">
  A PS5-style launcher for <a href="https://github.com/trustno1-coder/VIctory-NVIDIA">VIctory-NVIDIA</a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0070CC" alt="Windows 10 | 11">
  <img src="https://img.shields.io/badge/.NET%20Framework-4.8-1EAEDB" alt=".NET Framework 4.8">
  <img src="https://img.shields.io/badge/license-GPL--3.0-white" alt="GPL-3.0">
</p>

One-click play, game settings synced with the in-game F1 menu, a redesigned F1 menu for
keyboard, mouse and gamepad, and automatic updates built from each new release. Press
**Play** and it runs `victory.exe play` with your copy of the game, without a console window.

## Screenshots

<p align="center">
  <img src="docs/images/1-home.png" alt="Home" width="100%">
  <br><sub><b>Home</b> — Play, the installed build and four quick settings</sub>
</p>

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/images/2-game.png" alt="Game settings">
      <br><sub><b>Game</b> — every setting of the in-game F1 menu, by its tabs</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/images/3-settings.png" alt="Settings">
      <br><sub><b>Settings</b> — the game's folder, updates, language, backgrounds</sub>
    </td>
  </tr>
</table>

<p align="center">
  <img src="docs/images/4-in-game-f1-menu.jpg" alt="The F1 menu in the game" width="100%">
  <br><sub><b>In the game</b> — the redesigned F1 menu and the F3 stats panel</sub>
</p>

## Getting started

You need [git](https://git-scm.com), [Rust](https://rustup.rs) and the
[Visual Studio Build Tools](https://visualstudio.microsoft.com/visual-cpp-build-tools/) with
"Desktop development with C++": the launcher builds `victory.exe` with its interface itself.

```powershell
winget install Git.Git
winget install Rustlang.Rustup
winget install Microsoft.VisualStudio.2022.BuildTools --override "--passive --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
```

1. Download `VI-Launcher-Setup.exe` from [Releases](../../releases) and install it.
2. In **Settings**, point it at `game_scarlett_master.exe` in the game's folder (or press **Find**).
3. On **Home**, press **Install**: the launcher gets the newest VIctory-NVIDIA release's source
   and builds `victory.exe` with the VI interface (a few minutes, once).
4. Press **Play**. When VIctory-NVIDIA has a new release, Home shows **Update | Skip**.

The game and `victory.exe` are not included.

## Screens

- **Home**: Play (Close the game while it runs), the build date of `victory.exe`, and four
  quick settings: the console's picture (Series X / S), DLSS, frame generation, mouse and
  keyboard. A click, Enter or A moves a quick setting to its next value.
- **Game**: every setting of the game's F1 menu, by the menu's own tabs.
- **Settings**: where `game_scarlett_master.exe` is (with **Find**), hiding the launcher while
  playing, VIctory-NVIDIA updates, language, interface sounds (off at first), backgrounds.
  `victory.exe` is the launcher's own: it builds each release and puts it in place.
- **Log**: the game's output and what the launcher did.

The look follows PlayStation's: light display type, PlayStation blue for the focus and the
switches, cyan only under a pointer or the focus (with a white edge, a blue ring and a lift),
and glass: the quick settings show the picture behind them blurred, the cards of the other
pages show the blurred page behind them.

Play steps the interface back under the logo until the game's window is up (with Close the
game at hand, should it take long), then the launcher fades out of the way and comes back when
the game closes.

## One settings file for the launcher and the game

The game keeps its settings in `%LOCALAPPDATA%\victory\victory-settings.txt`
(`VICTORY_X=value` lines). `victory play` applies it at every start and the F1 menu saves to
it. The launcher edits the same file, keeps the lines it does not know, and watches it, so a
change made in F1 shows in the launcher at once and a change made in the launcher shows in F1
the next time it opens. The list of settings comes from `victory.exe menu-items`; for an older
`victory.exe` the launcher has a copy (`src\Assets\victory-menu.json`).

On its first start the launcher turns on mouse and keyboard (`VICTORY_MNK`, with mouse capture)
unless the file already says otherwise.

## In the game

With a `victory.exe` from the `vi/ps5-ui` branch:

- **F1** opens the settings menu, **F3** the stats panel, **F2** what limits the frame rate.
  The menu works with the keyboard (arrows, Enter, Esc, Tab / Q / E for tabs), the mouse
  (click, wheel) and a pad (D-pad, A, B, LB / RB; View + Menu opens it).
- The menu moves as a console's does: it slides in from the right and out again, the focus
  glides from line to line, the tab's pill and a new tab's list slide over, a switch's knob goes
  across (`VICTORY_MENU_MOTION=0` makes it stand still). Its heading wears the launcher's icon
  (`VICTORY_WINDOW_ICON`).
- **Save and restart** ends the game with code 75 (76 with a shader preload first) and the
  launcher starts it again by itself.
- In a window the game gets a dark title bar with the launcher's icon; full screen has no frame.
- The launcher passes the menu's language, the window's title and icon with `--set`.

## Keyboard and gamepad

Arrows (or the D-pad and left stick of an XInput pad) move to the nearest control in that
direction; Enter / A presses it, Esc / B goes back, Ctrl+Tab or LB / RB change the tab,
Start plays, F11 maximizes. On a value with arrows (Game tab), left and right change it. The
pad drives the launcher only while its window is active, never the game.

## Backgrounds

Put `.jpg` or `.png` pictures in `%APPDATA%\VI-Launcher\backgrounds` (Settings → Background
pictures → Open folder). When the folder is empty, the first start unpacks the gallery carried
in the exe there; a new PC then has the slideshow with nothing beside the launcher.

## Build

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

You need the .NET SDK (6 or newer) to build. The result, `VI-Launcher.exe`, runs on the
.NET Framework 4.8 that Windows 10 and 11 already have: one file, nothing to install. The icon
is drawn by the launcher's code (`src\Core\Icon.cs`): the build runs
`VI-Launcher.exe --make-icon` and builds again with it.

For the release folder (the portable exe and the installer):

```powershell
powershell -ExecutionPolicy Bypass -File .\build-release.ps1
```

It writes `dist\VI-Launcher.exe` and `dist\VI-Launcher-Setup.exe` (the launcher alone; it
builds `victory.exe` on its first start) and needs Inno Setup 6
(`winget install JRSoftware.InnoSetup`).

`VI-Launcher.exe --shot <folder>` renders each screen to PNG and exits.

## Settings

`%APPDATA%\VI-Launcher\config.json`; `config.example.json` shows every key. Crashes, if any,
go to `crash.log` next to it.

## Notes

- The launcher contains no game data and no part of VIctory-NVIDIA: it starts the
  `victory.exe` you point it to.
- License: GPL-3.0-or-later.

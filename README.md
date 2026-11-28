# VI-Launcher

A standalone branch picker and launcher for the [Leonida Legacy](https://github.com/ProjectLeonidaL/leonida)
repository. It is split out of `leonida/scripts/build-launcher.ps1`, with its own
settings file and its own executable.

## Build

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This creates `VI-Launcher.exe` in this folder. The first build installs the
`ps2exe` module for the current user. The exe and generated icon are git-ignored.

## Use

1. Start `VI-Launcher.exe`.
2. Open **Settings** and set:
   - **Repository folder** — your local Leonida clone (must contain `.git` and `run-gta6.ps1`);
   - **Game folder** — the folder with `MicrosoftGame.config`;
   - **Arguments** — normally `-GameDir {GTA}`.
3. Pick a branch and press **Start**.

Settings are kept in `%APPDATA%\VI-Launcher\config.json`, outside this
repository. `config.example.json` shows the shape of the file.

## Notes

- The launcher reads branch names from the target repository and starts its
  `run-gta6.ps1`; it does not contain game data.
- Caches, logs and the game itself stay outside this folder.
- License: GPL-3.0-or-later. The launcher code is derived from
  [ProjectLeonidaL/leonida](https://github.com/ProjectLeonidaL/leonida).

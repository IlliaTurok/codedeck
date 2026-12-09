<img src="docs/icon.png" width="96" height="96" alt="">

# CodeDeck

**A profile launcher for VS Code.** CodeDeck is a small Windows app that keeps
several separate VS Code setups side by side (say, *Work*, *University* and
*Personal*) and lets you pick one before VS Code starts.

![CodeDeck in the dark theme](docs/screenshot-dark.png)

## Download

**[Download CodeDeck.exe](https://github.com/IlliaTurok/codedeck/releases/latest/download/CodeDeck.exe)**
from the [latest release](https://github.com/IlliaTurok/codedeck/releases/latest).

There is nothing to install. CodeDeck is a single portable `.exe`:

1. Put it in a folder of your choice, for example
   `%LOCALAPPDATA%\Programs\CodeDeck`.
2. Run it.
3. Right-click it and pin it to Start or the taskbar.

On first start CodeDeck finds your VS Code install and shows one tile for it.

> **Windows SmartScreen.** The exe is not code-signed, so on the first run
> Windows may say *"Windows protected your PC"*. Click **More info** →
> **Run anyway**. You can also check the file against the SHA-256 checksum in
> the release notes, or [build it yourself](#build) from source.

Each profile is a real, fully separate VS Code environment: its own settings,
extensions, keybindings, snippets and signed-in accounts (GitHub, Microsoft and
others). This is not VS Code's built-in `--profile` feature, which shares one
set of accounts and one extensions folder. Every profile runs the same
installed `Code.exe` with its own `--user-data-dir` and `--extensions-dir`.

## Features

- **Profile picker** in the style of a login screen, with a translucent
  "liquid glass" window (Windows 11 Acrylic). It follows the Windows light or
  dark theme.
- **Create profiles** from the picker. A new profile can start empty or as a
  copy of an existing one: settings, keybindings, snippets and every extension
  are copied, but sign-ins are not.
- **Attach an existing folder.** "Find existing" lists `%USERPROFILE%\.vscode-*`
  folders that hold VS Code data but have no tile yet, and adds one without
  copying or changing anything.
- **Edit** a profile's name, subtitle, icon and colour, or remove it. Removing
  a profile never deletes its folders.
- **Start Menu shortcut** "VS Code - <name>" for every profile you create,
  renamed and removed together with the profile.
- **Window title** `[Name] …` in each created profile, so you can tell the VS
  Code windows apart.
- **Glass settings:** ten sliders for tint, sheen, edge glow and so on, with a
  live preview.
- **Languages:** English, Slovak, Russian and Ukrainian. It follows the
  Windows display language until you pick one in settings.
- **Keyboard:** ←/→ or Tab to select, Enter to open, 1–6 to open a profile
  directly, Ctrl+N for a new profile, Ctrl+, for settings, Esc to close.

![CodeDeck in the light theme](docs/screenshot-light.png)

## Requirements

- Windows 10 or 11. The glass look needs Windows 11 22H2 or later; older
  versions get an opaque window.
- [Visual Studio Code](https://code.visualstudio.com/), the user or system
  installer.
- .NET Framework 4.x, which ships with Windows. Nothing else is needed, not
  even to build.

## Build

```bat
build.cmd
```

This compiles `CodeDeck.cs` into `CodeDeck.exe` with the C#
compiler that comes with the .NET Framework
(`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`). The code is
therefore limited to C# 5. Put the exe anywhere and pin it, or make a shortcut
to it.

The app icon (`app.ico`) is drawn by the app itself. To redraw it, delete
`app.ico` and run `build.cmd`, or run `CodeDeck.exe --export-icon app.ico`.

## Usage

```text
CodeDeck.exe                         show the picker
CodeDeck.exe C:\path\to\folder       show the picker, then open the folder
CodeDeck.exe --profile <id> [path]   open a profile without the picker
```

Profile ids are the section names in `profiles.ini`.

- Right-click a tile, or click the pencil on it, to edit it.
- The "+" tile creates a new profile.
- The gear button opens the glass and language settings.

### Where things live

| What | Where |
|---|---|
| Launcher data (`profiles.ini`, `settings.ini`, `last-choice.txt`) | `%APPDATA%\CodeDeck` |
| The built-in profile | the normal VS Code install: `%APPDATA%\Code` and `%USERPROFILE%\.vscode\extensions` |
| Profiles you create | `%USERPROFILE%\.vscode-<name>\data` and `…\extensions` |

### Environment variables

| Variable | Effect |
|---|---|
| `CODEDECK_CODE` | Full path to `Code.exe`, if it is not found automatically |
| `CODEDECK_DATA` | Folder for the launcher's own data, instead of `%APPDATA%\CodeDeck` |
| `CODEDECK_THEME` | `light` or `dark`, overriding the Windows theme |

## Notes

- Copying a profile copies its extensions folder, which can be a gigabyte or
  more. Copying runs in the background with a progress bar.
- VS Code Insiders and portable installs are not supported.

## License

[MIT](LICENSE)

This project is not affiliated with or endorsed by Microsoft. Visual Studio
Code is a trademark of Microsoft Corporation.

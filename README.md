# KeySeek (键搜)

[![Release](https://img.shields.io/github/v/release/reachdis/KeySeek)](https://github.com/reachdis/KeySeek/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

English | [简体中文](README.zh-CN.md)

![Screenshot: searching "replace" in PowerPoint](docs/screenshot.png)

**KeySeek** is a [PowerToys Run](https://learn.microsoft.com/windows/powertoys/run) plugin that searches the commands of the app you are currently using — and runs them with one click. No more digging through menus to find a command or memorizing shortcuts.

## What it does

- **Focus-aware search** — type while an app is focused and results are scoped to *that* app (typing `replace` in PowerPoint shows Replace, Replace Fonts…)
- **One-click execution** — commands with native shortcuts are sent as real keystrokes; commands *without* shortcuts (like PowerPoint's *Replace Fonts*) are triggered through UI Automation menu navigation
- **Fuzzy matching** — typos, skipped characters, pinyin and initials all work: `baocun` or `bc` finds 保存/Save, `yanran` finds 渲染/Render
- **Browse mode** — type `hk` and Enter to list every shortcut of the focused app; right-click any result to copy its keystrokes or menu path

## Supported apps

PowerPoint · Word · Excel · Blender · Photoshop · After Effects · Chrome · Edge · OBS Studio · File Explorer & desktop · Task Manager · VSCode · Windows Settings · WeChat · QQ — 723 commands, see [`data/`](src/AppShortcuts/data) for the full list.

## Install

1. Install [PowerToys](https://aka.ms/install-powertoys) (KeySeek is built and tested against **0.102**)
2. Download `KeySeek-installer-v0.1.0.exe` from [Releases](https://github.com/reachdis/KeySeek/releases/latest) and double-click it — it detects your PowerToys directory automatically (you can browse to another), installs the plugin and restarts PowerToys Run
3. The same installer uninstalls it later

## Usage

| Input | Result |
|---|---|
| `replace` (PowerPoint focused) | PowerPoint replace commands, ranked |
| `hk` + Enter | Browse all shortcuts of the focused app |
| `hk render` | Filter within that list |

Click a result to execute it in the app you came from. The launcher hotkey is whatever you set for PowerToys Run (`Alt+Space` by default).

## Notes

- Menu-triggered commands (no native shortcut) take ~0.5–1.5 s via UI Automation
- Keymaps are recorded with app defaults; WeChat / QQ / PotPlayer can be customized in-app, edit [`data/*.json`](src/AppShortcuts/data) if yours differ
- Command names follow a Chinese Office UI; if yours differ, edit the JSON or [open an issue](https://github.com/reachdis/KeySeek/issues)
- **OBS Studio**: streaming/recording entries click the actual control buttons via UI Automation, so they work regardless of your custom hotkey bindings (OBS hotkeys are empty by default). Requires the OBS UI in Simplified Chinese; the auto-configuration wizard entry needs OBS in the foreground

## Development

Build from source with the .NET 10 SDK: `powershell -File scripts/package.ps1` produces the installer and zip. Details in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

## License

[MIT](LICENSE)

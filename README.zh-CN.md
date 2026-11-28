# 键搜 KeySeek

[![Release](https://img.shields.io/github/v/release/reachdis/KeySeek)](https://github.com/reachdis/KeySeek/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

[English](README.md) | 简体中文

![截图:在 PowerPoint 中搜索"替换"](docs/screenshot.png)

「键搜 KeySeek」是一个 [PowerToys Run](https://learn.microsoft.com/windows/powertoys/run) 插件:搜索你**当前正在使用的应用**的命令快捷键,点击直接执行。不用再翻菜单找功能、背快捷键。

## 能做什么

- **聚焦感知搜索** —— 聚焦某个应用后输入,结果只来自*那个*应用(在 PowerPoint 里输 `replace`,出现的是替换、替换字体…)
- **点击即执行** —— 有原生快捷键的命令直接模拟按键发送;没有快捷键的(如 PowerPoint 的*替换字体*)通过 UI Automation 自动点菜单触发
- **模糊匹配** —— 错字、跳字、拼音、首字母都能搜到:`baocun` 或 `bc` 找到保存,`yanran` 找到渲染
- **浏览模式** —— 输入 `hk` 回车,列出当前应用的全部快捷键;右键结果可复制键位或菜单路径

## 覆盖应用

PowerPoint · Word · Excel · Blender · Photoshop · After Effects · Chrome · Edge · OBS · 资源管理器与桌面 · 任务管理器 · VSCode · Windows 设置 · 微信 · QQ —— 共 723 条命令,完整清单见 [`data/`](src/AppShortcuts/data)。

## 安装

1. 安装 [PowerToys](https://aka.ms/install-powertoys)(键搜按 **0.102** 构建测试)
2. 从 [Releases](https://github.com/reachdis/KeySeek/releases/latest) 下载 `KeySeek-installer-v0.1.0.exe` 双击——自动检测 PowerToys 目录(也可手动选择),装好自动重启 PowerToys Run
3. 以后想卸载,同一个安装器即可

## 使用

| 输入 | 结果 |
|---|---|
| `替换`(PowerPoint 聚焦时) | PowerPoint 的替换相关命令,按相关度排序 |
| `hk` + 回车 | 浏览当前应用全部快捷键 |
| `hk 渲染` | 在列表内继续筛选 |

点击结果即在你刚停留的应用里执行。呼出快捷键就是你为 PowerToys Run 设置的激活键(默认 `Alt+Space`)。

## 说明

- 无原生快捷键、走菜单触发的条目点击后有约 0.5–1.5 秒延迟(UI Automation 定位)
- 键位按应用默认配置录入;微信 / QQ / PotPlayer 可在应用内自定义,如与你配置不符请改 [`data/*.json`](src/AppShortcuts/data)
- 命令名按中文版 Office 界面录入,不同语言/版本如有出入,改 JSON 或[提 Issue](https://github.com/reachdis/KeySeek/issues)
- **OBS Studio**:推流/录制条目通过 UI Automation 点击真实控件按钮,与你在 OBS 里绑定的热键无关(OBS 这些热键默认为空);要求 OBS 界面为简体中文;"自动配置向导"需要 OBS 处于前台

## 开发

安装 .NET 10 SDK 后 `powershell -File scripts/package.ps1` 即可从源码构建安装器与 zip,细节见 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)。

## 许可

[MIT](LICENSE)

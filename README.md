# 键搜 KeySeek — PowerToys Run 插件 (v0.1.0)

[![Release](https://img.shields.io/github/v/release/reachdis/KeySeek)](https://github.com/reachdis/KeySeek/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

![搜索示例:PowerPoint 中搜索"替换"](docs/screenshot.png)

「键搜 KeySeek」:PowerToys Run 插件——搜索"当前聚焦应用"的命令快捷键与菜单项,点击直接执行。**安装最快路径:[Releases](https://github.com/reachdis/KeySeek/releases/latest) 下载 exe 双击**。

内部程序集与安装目录沿用 AppShortcuts(与旧版升级兼容);对用户显示名为「键搜 KeySeek」;激活词 `hk`。

- 有原生快捷键的命令 → 模拟按键发送(SendInput)
- 无快捷键的命令 → UI Automation 自动触发菜单/功能区控件

## 使用

1. Alt+Space(或你设置的激活快捷键)呼出 PowerToys Run
2. 直接输入命令词(模糊支持:错字容错、跳字、拼音/首字母),只显示当前前台应用的匹配项
3. 输入 `hk` 前缀:浏览当前应用全部快捷键;空查询 = 浏览模式
4. 回车/点击执行;右键结果可复制快捷键或菜单路径

## 已覆盖应用(14 个数据集 / 705 条命令)

| 应用 | 进程 | 执行方式 |
|---|---|---|
| PowerPoint / Word / Excel | powerpnt / winword / excel | 按键 + UIA(全区标签页+常用二级) |
| Blender | blender.exe | 按键 |
| Photoshop 2023 | photoshop.exe | 按键 + 3 条菜单触发 |
| After Effects 2024 | afterfx.exe | 按键 |
| Chrome / Edge | chrome.exe / msedge.exe | 按键 |
| 资源管理器/桌面 | explorer.exe | 按键(含 Win+D/E/I/R/L、Ctrl+Shift+Esc) |
| 任务管理器 | taskmgr.exe | 按键 |
| VSCode | Code.exe | 按键(含 Ctrl+K,Z 等双段键) |
| Windows 设置 | SystemSettings.exe | UIA 页面导航 |
| 微信 4.x | Weixin.exe | 按键 |
| QQ (NT) | QQ.exe | 按键 |

## 目录结构

```
src/AppShortcuts/        插件源码(C# net10.0-windows)
  data/*.json            每应用一份数据集(name/keys/keywords/tab/path)
  UiInvoker.cs           UIA 触发引擎
  KeySender.cs           按键解析与发送
  ForegroundTracker.cs   前台应用追踪(含 UWP 框架解析)
  Db.cs                  分层模糊匹配(错字/跳字/拼音/子序列)
  PinyinTable.cs         自动生成的汉字拼音表
src/Installer/           exe 安装器(net48 WinForms,载荷由 package.ps1 注入)
test/ShortcutHarness/    独立自测工具(tracker/uia/db)
scripts/                 打包与生成脚本(package/gen_pinyin/gen_icons/gen_synonyms)
packaging/               安装器模板
```

以下为本地生成物,不入库(见 .gitignore):

- `.dotnet/` 项目级 .NET 10 SDK,重建方式:`powershell -File tools/dotnet-install.ps1 -Channel 10.0 -InstallDir .dotnet`
- `tools/model/` bge-small-zh-v1.5 ONNX 模型,仅 `scripts/gen_synonyms.py` 使用,下载地址见该脚本头部注释
- `build/` 打包输出

### 依赖

- 构建:.NET 10 SDK(见上)+ Python 3(pypinyin,用于 `gen_pinyin.py`)
- 近义词脚本(可选):`pip install onnxruntime tokenizers numpy` + 模型文件

## 数据集格式

```json
{ "name": "替换字体 (Replace Fonts)", "keys": "",
  "tab": "开始", "path": ["替换", "替换字体"],      // 无快捷键:UIA 路径
  "keywords": ["替换字体", "字体替换", "批量替换"] } // 双语关键词,模糊搜索依据
{ "name": "保存 (Save)", "keys": "Ctrl+S", "keywords": ["保存", "存盘", "save"] }
```

## 构建与安装

```bash
# 一键打包(编译 + 组装 + 生成单文件安装器和 zip)
powershell -ExecutionPolicy Bypass -File scripts/package.ps1 -Version 0.1.0
```

**exe 图形安装器**(推荐分发,`build/KeySeek-installer-v0.1.0.exe`,~65KB):
- net48 WinForms,Windows 10/11 **系统自带运行时,目标机器零依赖**,双击即用
- 自动检测 PowerToys 目录(标准路径 + 注册表卸载信息),检测不到或想换位置时用「浏览…」手动选择
- 安装 / 卸载(带确认)一体,卸载只删插件文件夹、不碰 PowerToys 本体
- 也支持命令行(便于脚本化):`--check` / `--install <目录>` / `--uninstall <目录>`
- 载荷(编译产物)内嵌于 exe,单文件分发
- 注意:exe 未签名,从别的机器下载时 SmartScreen 会提示"更多信息→仍要运行"

**单文件 ps1 安装器**(`build/KeySeek-installer-v0.1.0.ps1`,~72KB):同功能的无 GUI 版,载荷 base64 内嵌,适合脚本/无图形会话。

**zip 包**(`build/KeySeek-v0.1.0.zip`):手动解压到 `RunPlugins\AppShortcuts\` 后重启 PowerLauncher。

**版本兼容**:插件编译时引用了 PowerToys 0.102 的 `Wox.Plugin.dll`(仅编译期,运行时用启动器自带)。换机器/换 PowerToys 版本需重新编译:
```bash
./.dotnet/dotnet.exe build src/AppShortcuts/AppShortcuts.csproj -c Release -p:PowerToysDir=<PowerToys安装目录>
```
官方插件 API 有版本差异(如 0.102 要求静态 PluginID 属性),跨版本升级需回归测试。

**开发时的手动安装**:
```bash
./.dotnet/dotnet.exe build src/AppShortcuts/AppShortcuts.csproj -c Release -o build/AppShortcuts
# 拷贝 dll/deps.json/plugin.json/data/Images 到 RunPlugins\AppShortcuts\ 后重启 PowerLauncher
```

改了 data/*.json 的 keywords 后:`python scripts/gen_pinyin.py` 再构建。

**注意**:.ps1 含中文必须保存为带 UTF-8 BOM(package.ps1 输出已处理),否则 PowerShell 5.1 按 GBK 解析会破坏语法。

**社区分发惯例**:开源仓库 + GitHub Release 挂安装器/zip;PowerToys 官方文档维护着第三方插件列表页,成熟后可提 PR 收录。

## 排查

- 插件日志:`%TEMP%\appshortcuts-plugin.log`(仅初始化/执行错误,不记录查询内容)
- 启动器日志:`%LOCALAPPDATA%\Microsoft\PowerToys\PowerToys Run\Logs\<版本>\日期.txt`
- 控件名/键位与实际不符:改对应 data/*.json 条目即可

## 已知边界

- 无快捷键的 UIA 条目点击有 0.5~1.5 秒延迟
- Office「文件」页(Backstage)与 365 独有标签未收录
- PotPlayer/微信/QQ 按默认键位录入,用户改过键位需自行修正数据
- 近义词:运行时为词表匹配,离线候选见 build/synonym_candidates.json

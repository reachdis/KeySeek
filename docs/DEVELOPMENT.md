# 开发文档(键搜 KeySeek)

面向贡献者/二次开发的细节记录。用户向说明见 [README](../README.md) / [README.zh-CN](../README.zh-CN.md)。

## 目录结构

```
src/AppShortcuts/        插件源码(C# net10.0-windows)
  data/*.json            每应用一份数据集(name/keys/keywords/tab/path)
  UiInvoker.cs           UIA 触发引擎
  KeySender.cs           按键解析与发送
  ForegroundTracker.cs   前台应用追踪(含 UWP 框架解析)
  Db.cs                  分层模糊匹配(错字/跳字/拼音/子序列)
  PinyinTable.cs         自动生成的汉字拼音表(数据改动后需重生成)
src/Installer/           exe 安装器(net48 WinForms,载荷由 package.ps1 注入)
test/ShortcutHarness/    独立自测工具(tracker/uia/db)
scripts/                 打包与生成脚本
packaging/               安装器模板(ps1 单文件版)
```

本地生成物不入库(见 .gitignore):

- `.dotnet/` 项目级 .NET 10 SDK:`powershell -File tools/dotnet-install.ps1 -Channel 10.0 -InstallDir .dotnet`
- `tools/model/` bge-small-zh-v1.5 ONNX(仅 `scripts/gen_synonyms.py` 用,下载地址见脚本头注释)
- `build/` 打包输出

### 依赖

- 构建:.NET 10 SDK + Python 3(pypinyin,`gen_pinyin.py` 用)
- 近义词脚本(可选):`pip install onnxruntime tokenizers numpy` + 模型文件

## 数据集格式

```json
{ "name": "替换字体 (Replace Fonts)", "keys": "",
  "tab": "开始", "path": ["替换", "替换字体"],
  "keywords": ["替换字体", "字体替换", "批量替换"] }
{ "name": "保存 (Save)", "keys": "Ctrl+S", "keywords": ["保存", "存盘", "save"] }
```

- 有原生快捷键 → 填 `keys`(格式:`Ctrl+Shift+S`、逗号分段序列 `G, X`、支持 F1-F24/Numpad/OEM 符号/Win 键)
- 无快捷键 → 填 `tab`(功能区标签页)+ `path`(控件名逐段路径),运行时走 UIA
- `keywords` 为双语检索词;**改动后必须重跑 `python scripts/gen_pinyin.py`** 再构建

## 构建与打包

```bash
# 一键产出 exe 安装器 / 单文件 ps1 / zip
powershell -ExecutionPolicy Bypass -File scripts/package.ps1 -Version <版本号>

# 开发时手动安装:编译后把 dll/deps.json/plugin.json/data/Images
# 拷到 %LOCALAPPDATA%\PowerToys\RunPlugins\AppShortcuts\ 并重启 PowerLauncher
```

csproj 的 PowerToys 引用路径已参数化,换机器/版本:`-p:PowerToysDir=<PowerToys安装目录>`。

## 版本兼容

插件编译时引用 PowerToys 安装目录的 `Wox.Plugin.dll`(仅编译期,运行时用启动器自带)。官方 API 有版本差异(如 0.102 要求主类实现 `Name`/`Description` 属性和**静态 `PluginID`** 属性,否则 "Cannot initialize"),跨版本升级需回归测试。

## 排查

- 插件日志:`%TEMP%\appshortcuts-plugin.log`(仅初始化/执行错误,不记录查询内容)
- 启动器 .NET 日志:`%LOCALAPPDATA%\Microsoft\PowerToys\PowerToys Run\Logs\<版本>\日期.txt`
- runner 不会自动拉起被杀的 PowerLauncher,重启需手动 Start-Process

## 实现要点与踩坑记录

**PowerToys Run / 插件层**

- `AppContext.BaseDirectory` 指向 PowerToys 根目录而非插件目录,取插件内资源须用 `Assembly.Location` 推导
- `ContextMenuResult` 无参构造,只有属性

**UIA 层**

- Office 功能区标签页暴露为 `ListItem` 而非 `TabItem`(SelectionItemPattern),FindTab 两种都要找
- 选中标签页后功能区内容是标签条的兄弟窗格,搜索须从窗口根部做
- Office 启动默认进 Backstage,其左侧导航与功能区标签重名,自动化测试要先点"空白演示文稿"
- Office 对话框窗口类是 `NUIDialog` 非 `#32770`
- 同名多匹配按类型优先级取值(ListItem/TreeItem/Button > MenuItem),否则会误中标题栏菜单
- XAML 列表虚拟化:视口外的项不在控件树,查找带重试+滚动兜底
- UWP 应用(设置/计算器等)真窗口挂在 ApplicationFrameHost 框架;SystemSettings.exe 直启会转交 shell,须走 `ms-settings:` URI;CoreWindow 子窗口的 PID 才是真实应用(插件 ForegroundTracker 已解析)
- UWP 框架常拒绝后台进程 SetForegroundWindow → UIA 选择/触发不依赖前台,激活做尽力而为即可

**按键层**

- 中文 IME 会吞 SendInput 纯字母键(进组合缓冲);修饰键和弦(Ctrl+M/Alt+F4)不受影响;`Ctrl+Space` 可关目标窗口 IME——自动化测试优先用修饰键和弦做可观测断言
- 含中文的 .ps1 必须带 UTF-8 BOM,否则 PowerShell 5.1 按 GBK 解析、多字节字符吞引号导致语法错误
- 抓 PowerToys Run 窗口不能用 `Process.MainWindowHandle`(恒为 0),要按 PID+窗口类名 `HwndWrapper[PowerToys.PowerLauncher` 枚举(见 `scripts/screenshot.ps1`)

**OBS Studio 适配要点**(Steam 版 31.0.0 实测)

- **直启必须设工作目录**:直接 Start-Process `bin4bit\obs64.exe` 而不设 WorkingDirectory 会报 `failed to find locale/en-US.ini`;Steam 版路径示例 `D:\software\steam\steamapps\common\OBS Studioin4bit`
- **OBS 热键默认为空**:开始/停止录制、推流等全部由用户自行绑定,猜键位必错——数据集改用 UIA 点控件按钮(控制按钮停靠窗),与键位配置无关
- OBS 31 简体中文界面:按钮是「开始直播/停止直播」(不是"推流");推流/录制/虚拟摄像机控件类型是 `CheckBox`,InvokePattern 可触发
- Qt 停靠窗:`控制按钮` 等容器是 Window 类型且常标 IsOffscreen=true,但子树可搜——引擎支持容器路径段(`["控制按钮","设置"]`)且离屏过滤仅作用叶子
- 菜单弹出窗(QMenu)是独立顶层窗口,主窗口树搜不到;引擎按 PID 枚举同进程顶层窗口逐窗搜索
- 「自动配置向导」在 OBS 非前台时 UIA Invoke 会超时(60s),需 OBS 前台;数据集已标注

**网络**

- 本机代理会掐 HTTP/2 POST 大包,GitHub API 调用须加 `--http1.1`;**git push 同样会 TLS 握手失败**,仓库已 `git config http.version HTTP/1.1` 固化;大 body 用"最小创建 + PATCH 补全"绕过

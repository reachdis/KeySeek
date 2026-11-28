using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using AppShortcuts;

namespace ShortcutHarness
{
    /// <summary>
    /// 插件核心链路的独立自测工具(不依赖 PowerToys 启动器 UI):
    ///   selftest  —— 启动记事本 → 验证前台追踪 → 发送 "h,e,l,l,o" → 读回文本验证
    ///   db        —— 加载插件数据集并跑几组查询
    /// </summary>
    internal static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string windowName);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, StringBuilder lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder name, int count);
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        private const uint WM_GETTEXT = 0x000D;
        private const uint WM_GETTEXTLENGTH = 0x000E;

        private static int Main(string[] args)
        {
            var mode = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
            return mode switch
            {
                "selftest" => SelfTest(),
                "letters" => LettersTest(),
                "altf4" => AltF4Test(),
                "uia" => UiaTest(args),
                "uiadump" => UiaDump(args),
                "uiafind" => UiaFind(args),
                "db" => DbTest(),
                _ => Help(),
            };
        }

        private static int Help()
        {
            Console.WriteLine("用法: ShortcutHarness <selftest|db>");
            return 1;
        }

        private static int SelfTest()
        {
            var tracker = new ForegroundTracker();
            var notepad = Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = true });
            Thread.Sleep(1500);

            ForegroundApp app = null;
            for (int i = 0; i < 16; i++)
            {
                app = tracker.LastApp();
                if (app?.ProcessName == "notepad.exe") break;
                notepad.Refresh();
                if (notepad.MainWindowHandle != IntPtr.Zero)
                    KeySender.ActivateWindow(notepad.MainWindowHandle);
                Thread.Sleep(500);
            }

            Console.WriteLine($"追踪到前台应用: {app?.ToString() ?? "(无)"}");
            if (app == null || app.ProcessName != "notepad.exe")
            {
                Console.WriteLine("[FAIL] 未追踪到 notepad.exe");
                return 2;
            }
            Console.WriteLine("[PASS] 前台追踪");

            bool ok = KeySender.SendTo(app.Hwnd, "h,e,l,l,o", out var error);
            if (!ok)
            {
                Console.WriteLine($"[FAIL] 发送失败: {error}");
                notepad.Kill();
                return 3;
            }
            Console.WriteLine("[PASS] SendInput 发送完成");

            Thread.Sleep(800);
            string text = ReadNotepadText(notepad);
            Console.WriteLine($"记事本内容: \"{text}\"");
            bool contains = text.Replace(" ", "").Contains("hello");
            Console.WriteLine(contains ? "[PASS] 记事本收到 hello" : "[FAIL] 内容不匹配");
            notepad.Kill();
            return contains ? 0 : 4;
        }

        /// <summary>字母键入测试:清掉旧 notepad → 发送 Shift+H 和 h → 双路读回。</summary>
        private static int LettersTest()
        {
            foreach (var p in Process.GetProcessesByName("notepad"))
                try { p.Kill(); } catch { }
            Thread.Sleep(800);

            var tracker = new ForegroundTracker();
            var notepad = Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = true });
            Thread.Sleep(1500);

            ForegroundApp app = null;
            for (int i = 0; i < 16; i++)
            {
                app = tracker.LastApp();
                if (app?.ProcessName == "notepad.exe") break;
                notepad.Refresh();
                if (notepad.MainWindowHandle != IntPtr.Zero)
                    KeySender.ActivateWindow(notepad.MainWindowHandle);
                Thread.Sleep(500);
            }

            Console.WriteLine($"追踪到前台应用: {app?.ToString() ?? "(无)"}");
            if (app == null || app.ProcessName != "notepad.exe")
            {
                Console.WriteLine("[FAIL] 未追踪到 notepad.exe");
                return 2;
            }

            bool ok = KeySender.SendTo(app.Hwnd, "Ctrl+Space", out var imeErr);
            Console.WriteLine($"Ctrl+Space(尝试关闭 IME) = {ok} {(imeErr ?? "")}");
            Thread.Sleep(500);

            ok = KeySender.SendTo(app.Hwnd, "Shift+H, e, l, l, o", out var error);
            Console.WriteLine($"SendTo = {ok} {(error ?? "")}");
            Thread.Sleep(800);

            notepad.Refresh();
            var main = notepad.MainWindowHandle;
            Console.WriteLine($"MainWindowHandle = {main}");
            var edit = FindWindowEx(main, IntPtr.Zero, "Edit", null);
            Console.WriteLine($"Edit child = {edit}");

            var sb = new StringBuilder(256);
            GetWindowText(edit, sb, 256);
            Console.WriteLine($"GetWindowText(edit): \"{sb}\"");

            int len = (int)SendMessage(edit, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero);
            var sb2 = new StringBuilder(len + 2);
            SendMessage(edit, WM_GETTEXT, (IntPtr)(len + 1), sb2);
            Console.WriteLine($"WM_GETTEXT(len={len}): \"{sb2}\"");

            bool contains = sb.ToString().Contains("Hello") || sb2.ToString().Contains("Hello");
            Console.WriteLine(contains ? "[PASS] 记事本收到 Hello" : "[FAIL] 内容不匹配");
            notepad.Kill();
            return contains ? 0 : 4;
        }

        /// <summary>向记事本发送 Alt+F4:进程退出 ⇒ SendInput+焦点链路完全打通。</summary>
        private static int AltF4Test()
        {
            var tracker = new ForegroundTracker();
            var notepad = Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = true });
            Thread.Sleep(1500);

            ForegroundApp app = null;
            for (int i = 0; i < 16; i++)
            {
                app = tracker.LastApp();
                if (app?.ProcessName == "notepad.exe") break;
                notepad.Refresh();
                if (notepad.MainWindowHandle != IntPtr.Zero)
                    KeySender.ActivateWindow(notepad.MainWindowHandle);
                Thread.Sleep(500);
            }

            Console.WriteLine($"追踪到前台应用: {app?.ToString() ?? "(无)"}");
            if (app == null || app.ProcessName != "notepad.exe")
            {
                Console.WriteLine("[FAIL] 未追踪到 notepad.exe");
                return 2;
            }

            bool ok = KeySender.SendTo(app.Hwnd, "Alt+F4", out var error);
            Console.WriteLine($"SendTo(Alt+F4) = {ok} {(error ?? "")}");
            Thread.Sleep(1500);
            notepad.Refresh();
            bool exited = notepad.HasExited;
            Console.WriteLine(exited ? "[PASS] 记事本收到 Alt+F4 并退出" : "[FAIL] 记事本未退出");
            if (!exited) notepad.Kill();
            return exited ? 0 : 5;
        }

        /// <summary>UIA 实测:启动 PowerPoint → 触发 开始▸替换▸替换字体 → 检查弹窗标题。</summary>
        private static int UiaTest(string[] args)
        {
            // 用法: uia <进程名> <标签页> <路径段...>,缺省测 PowerPoint 替换字体
            string proc = args.Length > 1 ? args[1] : "POWERPNT";
            // 清理上次测试泄漏的空白实例(仅当窗口无文档标题时才杀,避免误伤用户文档)
            foreach (var stale in Process.GetProcessesByName(proc))
            {
                stale.Refresh();
                var t = stale.MainWindowTitle ?? "";
                if (t.Length == 0 || t == proc || t.Contains("PowerPoint") && !t.Contains(" - "))
                {
                    Console.WriteLine($"清理遗留实例 PID {stale.Id} (\"{t}\")");
                    stale.Kill();
                    Thread.Sleep(1000);
                }
            }
            bool spawnedByUs = false;
            Process p;
            if (proc.Equals("SystemSettings", StringComparison.OrdinalIgnoreCase))
            {
                // SystemSettings 直启会转交 shell 后退出,必须走 ms-settings: URI
                Process.Start("explorer.exe", "ms-settings:");
                p = null;
                for (int i = 0; i < 30 && p == null; i++)
                {
                    var ps = Process.GetProcessesByName(proc);
                    if (ps.Length > 0) p = ps[0];
                    else Thread.Sleep(500);
                }
            }
            else
            {
                p = Process.GetProcessesByName(proc).FirstOrDefault();
                if (p == null) { p = StartResolved(proc); spawnedByUs = true; }
            }
            string tab = args.Length > 2 ? args[2] : "开始";
            var path = args.Length > 3 ? args[3].Split('/') : new[] { "替换", "替换字体" };
            if (p == null)
            {
                Console.WriteLine($"[FAIL] 无法启动 {proc}");
                return 2;
            }
            Console.WriteLine($"目标进程: {p.ProcessName} (PID {p.Id}),等待窗口...");

            // UWP 应用(设置等):真窗口挂在 ApplicationFrameHost 的框架上,
            // 用 CoreWindow 子窗口的 PID 精确匹配我们启动的设置进程
            IntPtr mainHwnd = IntPtr.Zero;
            bool isUwp = proc.Equals("SystemSettings", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < 40 && mainHwnd == IntPtr.Zero; i++)
            {
                if (isUwp)
                {
                    mainHwnd = FindUwpFrame((uint)p.Id);
                }
                else
                {
                    p.Refresh();
                    mainHwnd = p.MainWindowHandle;
                }
                if (mainHwnd == IntPtr.Zero) Thread.Sleep(500);
            }
            if (mainHwnd == IntPtr.Zero)
            {
                Console.WriteLine("[FAIL] 无主窗口");
                return 2;
            }
            Console.WriteLine($"主窗口句柄: {mainHwnd}");
            Thread.Sleep(3000); // 等 UI 就绪

            // 等窗口真正可激活(启动动画期间 SetForegroundWindow 可能被拒)
            bool activated = false;
            for (int i = 0; i < 15 && !activated; i++)
            {
                activated = AppShortcuts.KeySender.ActivateWindow(mainHwnd);
                if (!activated) Thread.Sleep(1000);
            }
            Console.WriteLine($"激活窗口: {activated}");
            if (!activated)
            {
                // UWP 框架窗口常拒绝后台进程的前台切换;UIA 的选择/触发操作不需要前台
                Console.WriteLine("[WARN] 激活失败,直接尝试 UIA");
            }

            // Office 启动默认进 Backstage(文件菜单/开始屏幕):点"空白演示文稿"进入编辑界面
            var hwnd = mainHwnd;
            if (!isUwp && AppShortcuts.UiInvoker.InvokeFirst(hwnd, "空白演示文稿", out _))
            {
                Console.WriteLine("已通过 UIA 点开空白演示文稿(退出 Backstage)");
                Thread.Sleep(3500);
            }
            else if (proc.Equals("POWERPNT", StringComparison.OrdinalIgnoreCase))
            {
                AppShortcuts.KeySender.SendTo(hwnd, "Ctrl+N", out _); // 仅 PowerPoint 需要
                Thread.Sleep(2000);
            }
            Console.WriteLine($"最终窗口句柄: {hwnd}");

            var watch = System.Diagnostics.Stopwatch.StartNew();
            bool ok = AppShortcuts.UiInvoker.Invoke(hwnd, tab, path, out var error);
            watch.Stop();
            Console.WriteLine($"Invoke({tab} ▸ {string.Join(" ▸ ", path)}) = {ok}  耗时 {watch.ElapsedMilliseconds}ms  {(error ?? "")}");
            if (!ok)
            {
                Console.WriteLine("--- 失败后树转储(命名元素) ---");
                try
                {
                    var root2 = System.Windows.Automation.AutomationElement.FromHandle(hwnd);
                    var els = root2.FindAll(System.Windows.Automation.TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
                    int shown = 0;
                    foreach (System.Windows.Automation.AutomationElement e in els)
                    {
                        try
                        {
                            var nm = e.Current.Name;
                            if (!string.IsNullOrWhiteSpace(nm) && shown < 45)
                            {
                                Console.WriteLine($"  {e.Current.ControlType?.ProgrammaticName} \"{nm}\"");
                                shown++;
                            }
                        }
                        catch { }
                    }
                    Console.WriteLine($"(共 {els.Count} 个元素)");
                }
                catch (Exception dex) { Console.WriteLine("转储失败: " + dex.Message); }
                Console.WriteLine("[FAIL]");
                if (spawnedByUs) { try { if (!p.HasExited) p.Kill(); } catch { } }
                return 3;
            }

            Thread.Sleep(1200);
            // 枚举该进程所有顶层窗口,确认对话框(Office 对话框类名多为 NUIDialog)
            bool dialogFound = false;
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out uint pid);
                if (pid != (uint)p.Id) return true;
                if (!IsWindowVisible(h)) return true;
                var cls = new StringBuilder(128); GetClassName(h, cls, 128);
                var title = new StringBuilder(128); GetWindowText(h, title, 128);
                Console.WriteLine($"  窗口: class={cls} title=\"{title}\"");
                var t = title.ToString();
                if (t.Contains("替换") || t.Contains("字体")) dialogFound = true;
                return true;
            }, IntPtr.Zero);
            Console.WriteLine(dialogFound ? "[PASS] 替换字体对话框已出现" : "[FAIL] 未检测到对话框");
            if (spawnedByUs) { try { if (!p.HasExited) p.Kill(); } catch { } }
            return dialogFound ? 0 : 4;
        }

        /// <summary>通过注册表 App Paths 解析 Office 等应用的完整路径再启动。</summary>
        private static Process StartResolved(string name)
        {
            try
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{name}.exe");
                var path = key?.GetValue(null) as string;
                if (string.IsNullOrEmpty(path) && name.Equals("SystemSettings", StringComparison.OrdinalIgnoreCase))
                    path = @"C:\Windows\ImmersiveControlPanel\SystemSettings.exe";
                if (!string.IsNullOrEmpty(path))
                    return Process.Start(new ProcessStartInfo(path.Replace("\"", "")) { UseShellExecute = true });
            }
            catch { }
            return null;
        }

        /// <summary>UIA 树诊断:转储前两层子树 + 列出名字含"开始"的元素及其模式。</summary>
        private static int UiaDump(string[] args)
        {
            string proc = args.Length > 1 ? args[1] : "POWERPNT";
            var p = Process.GetProcessesByName(proc).FirstOrDefault();
            if (p == null || p.MainWindowHandle == IntPtr.Zero)
            {
                Console.WriteLine("[FAIL] 找不到目标进程/窗口");
                return 2;
            }
            p.Refresh();
            var root = System.Windows.Automation.AutomationElement.FromHandle(p.MainWindowHandle);
            Console.WriteLine($"Root: {root.Current.Name} [{root.Current.ControlType?.ProgrammaticName}]");

            Console.WriteLine("--- 第一层子树 ---");
            foreach (System.Windows.Automation.AutomationElement el in
                     root.FindAll(System.Windows.Automation.TreeScope.Children, System.Windows.Automation.Condition.TrueCondition))
                Console.WriteLine($"  {el.Current.ControlType?.ProgrammaticName}  \"{el.Current.Name}\"");

            Console.WriteLine("--- 名字含\"开始\"的元素(全树) ---");
            var all = root.FindAll(System.Windows.Automation.TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
            Console.WriteLine($"全树元素总数: {all.Count}");
            foreach (System.Windows.Automation.AutomationElement el in all)
            {
                try
                {
                    var n = el.Current.Name ?? "";
                    if (n.Length == 0) continue;
                    if (!new[] { "开始", "替换", "查找", "选择", "编辑", "字体", "剪贴板" }.Any(k => n.Contains(k))) continue;
                    var pats = string.Join(",", el.GetSupportedPatterns().Select(x => x.ProgrammaticName));
                    Console.WriteLine($"  {el.Current.ControlType?.ProgrammaticName}  \"{n}\"  patterns=[{pats}]");
                }
                catch { }
            }
            // TreeWalker 手动下钻对照(Office 功能区常需绕过 FindAll 的遍历限制)
            var walker = System.Windows.Automation.TreeWalker.RawViewWalker;
            int count = 0;
            void Dfs(System.Windows.Automation.AutomationElement el, int depth)
            {
                if (el == null || depth > 8 || count > 8000) return;
                count++;
                try
                {
                    var pad = new string(' ', depth * 2);
                    var n = el.Current.Name ?? "";
                    var cc = walker.GetFirstChild(el) != null ? "+" : ".";
                    Console.WriteLine($"{pad}{cc}{el.Current.ControlType?.ProgrammaticName} \"{n}\"");
                }
                catch { }
                var child = walker.GetFirstChild(el);
                while (child != null)
                {
                    Dfs(child, depth + 1);
                    child = walker.GetNextSibling(child);
                }
            }
            try { Dfs(root, 0); } catch (Exception ex) { Console.WriteLine("DFS 异常: " + ex.Message); }
            Console.WriteLine($"TreeWalker DFS 节点数: {count}");
            return 0;
        }

        /// <summary>枚举顶层窗口,找 CoreWindow 子窗口 PID 等于目标进程的 UWP 框架窗口。</summary>
        private static IntPtr FindUwpFrame(uint targetPid)
        {
            IntPtr result = IntPtr.Zero;
            EnumWindows((h, _) =>
            {
                var cls = new StringBuilder(64); GetClassName(h, cls, 64);
                if (cls.ToString() != "ApplicationFrameWindow" || !IsWindowVisible(h)) return true;
                var core = FindWindowEx(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                if (core == IntPtr.Zero) return true;
                GetWindowThreadProcessId(core, out uint upid);
                if (upid == targetPid) { result = h; return false; }
                return true;
            }, IntPtr.Zero);
            return result;
        }

        /// <summary>用与插件一致的 UIA 路径列出名字匹配的元素(位置/可见性/父链/模式)。</summary>
        private static int UiaFind(string[] args)
        {
            string proc = args.Length > 1 ? args[1] : "obs64";
            string want = args.Length > 2 ? args[2] : "设置";
            var pl = Process.GetProcessesByName(proc).FirstOrDefault();
            if (pl == null || pl.MainWindowHandle == IntPtr.Zero) { Console.WriteLine("[FAIL] 无进程/窗口"); return 2; }
            pl.Refresh();
            var root = System.Windows.Automation.AutomationElement.FromHandle(pl.MainWindowHandle);
            var all = root.FindAll(System.Windows.Automation.TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
            Console.WriteLine("元素总数: " + all.Count);
            foreach (System.Windows.Automation.AutomationElement e in all)
            {
                try
                {
                    if (e.Current.Name != want) continue;
                    var r = e.Current.BoundingRectangle;
                    var walk = System.Windows.Automation.TreeWalker.ControlViewWalker;
                    var p2 = walk.GetParent(e); var chain = "";
                    while (p2 != null && chain.Length < 150) { chain += "[" + p2.Current.Name + "]"; p2 = walk.GetParent(p2); }
                    var pats = string.Join(",", e.GetSupportedPatterns().Select(x => x.ProgrammaticName.Replace("PatternIdentifiers.", "")));
                    Console.WriteLine($"  {e.Current.ControlType.ProgrammaticName} offscreen={e.Current.IsOffscreen} rect={r.Width:F0}x{r.Height:F0}@({r.X:F0},{r.Y:F0}) pats=[{pats}] parent={chain}");
                }
                catch (Exception ex) { Console.WriteLine("  (err " + ex.Message + ")"); }
            }
            return 0;
        }

        private static string ReadNotepadText(Process p)
        {
            p.Refresh();
            var main = p.MainWindowHandle;
            if (main == IntPtr.Zero) return "(找不到主窗口)";
            var edit = FindWindowEx(main, IntPtr.Zero, "Edit", null);
            if (edit == IntPtr.Zero) return "(找不到编辑控件)";
            int len = (int)SendMessage(edit, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero);
            var sb = new StringBuilder(len + 2);
            SendMessage(edit, WM_GETTEXT, (IntPtr)(len + 1), sb);
            return sb.ToString();
        }

        private static int DbTest()
        {
            var db = Db.LoadAll(System.IO.Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "src", "AppShortcuts", "data"));

            Console.WriteLine($"数据集数: {db.Count}, 应用: {string.Join(", ", db.AppNames())}");

            string[] queries = { "新建幻灯片", "替换", "字体", "保存", "移动 x", "渲染", "undo", "相机",
                                 "渲然", "新灯", "幻灯片", "baocun", "bc", "yanran", "slid", "存盘",
                                 "筛选", "行距", "标题", "羽化", "盖印", "变换", "倍速", "音轨", "sum",
                                 "关键帧", "预合成", "不透明度", "图像大小", "智能对象", "参考线" };
            foreach (var q in queries)
            {
                Console.WriteLine($"\n查询: \"{q}\"");
                bool any = false;
                foreach (var ds in db.Datasets())
                {
                    var list = ds.Search(q, 9);
                    foreach (var cmd in list)
                        Console.WriteLine($"  [{ds.DisplayName}] {cmd.Name}  ->  {cmd.Keys}{(cmd.Note.Length > 0 ? $"  ({cmd.Note})" : "")}");
                    if (list.Count > 0) any = true;
                }
                if (!any) Console.WriteLine("  (无匹配)");
            }
            return 0;
        }
    }
}

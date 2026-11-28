using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AppShortcuts
{
    /// <summary>最近一次(非启动器)前台应用快照。</summary>
    public sealed class ForegroundApp
    {
        public IntPtr Hwnd;
        public string ProcessName;
        public string Title;

        public override string ToString() => $"{ProcessName} ({Title})";
    }

    /// <summary>
    /// 用 SetWinEventHook 持续记录"上一个前台窗口"。
    /// PowerLauncher 自己成为前台时(用户按下 Alt+Space/Alt+Enter)忽略自身,
    /// 保留用户之前聚焦的应用 —— 这正是插件搜索时需要的目标窗口。
    /// </summary>
    public sealed class ForegroundTracker : IDisposable
    {
        private IntPtr _hook;
        private Thread _thread;
        private WinEventProc _proc;   // 字段持有,防止委托被 GC
        private volatile bool _running;

        private readonly object _lock = new object();
        private IntPtr _lastHwnd;
        private string _lastName = "";
        private string _lastTitle = "";
        private readonly uint _selfPid;
        private readonly Dictionary<int, string> _pidCache = new Dictionary<int, string>();

        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;

        private delegate void WinEventProc(IntPtr hHook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmod, WinEventProc proc, uint idProcess, uint idThread, uint flags);
        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hHook);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string windowName);
        [DllImport("user32.dll")]
        private static extern int GetMessage(out NativeMessage msg, IntPtr hWnd, uint min, uint max);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeMessage
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        public ForegroundTracker()
        {
            _selfPid = (uint)Environment.ProcessId;
            _proc = OnWinEvent;
            _running = true;
            _thread = new Thread(Run) { IsBackground = true, Name = "AppShortcuts-FgHook" };
            _thread.Start();
        }

        private void Run()
        {
            _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
            if (_hook == IntPtr.Zero)
            {
                PluginLog.Write("ForegroundTracker: SetWinEventHook 失败");
                return;
            }
            while (_running && GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
            UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }

        private void OnWinEvent(IntPtr hHook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || hwnd == IntPtr.Zero) return; // OBJID_WINDOW

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == _selfPid) return; // 忽略启动器自身

            string name;
            lock (_pidCache)
            {
                if (!_pidCache.TryGetValue((int)pid, out name))
                {
                    name = LookupProcessName(pid);
                    _pidCache[(int)pid] = name;
                }
            }

            // UWP 应用(设置/计算器等)的真窗口挂在 ApplicationFrameHost 框架上,
            // 通过框架里的 CoreWindow 子窗口解析出真实应用进程名
            if (name == "applicationframehost.exe")
            {
                var core = FindWindowEx(hwnd, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                if (core != IntPtr.Zero)
                {
                    GetWindowThreadProcessId(core, out uint upid);
                    if (upid != 0 && upid != pid)
                    {
                        lock (_pidCache)
                        {
                            if (!_pidCache.TryGetValue((int)upid, out name))
                            {
                                name = LookupProcessName(upid);
                                _pidCache[(int)upid] = name;
                            }
                        }
                    }
                }
            }

            var sb = new StringBuilder(256);
            GetWindowText(hwnd, sb, 256);

            lock (_lock)
            {
                _lastHwnd = hwnd;
                _lastName = name;
                _lastTitle = sb.ToString();
            }
        }

        private static string LookupProcessName(uint pid)
        {
            try
            {
                using var p = Process.GetProcessById((int)pid);
                return (p.ProcessName + ".exe").ToLowerInvariant();
            }
            catch
            {
                return "unknown.exe";
            }
        }

        /// <summary>返回当前可用的"上一个前台应用";窗口已失效则返回 null。</summary>
        public ForegroundApp LastApp()
        {
            lock (_lock)
            {
                if (_lastHwnd == IntPtr.Zero || !IsWindow(_lastHwnd)) return null;
                return new ForegroundApp { Hwnd = _lastHwnd, ProcessName = _lastName, Title = _lastTitle };
            }
        }

        public void Dispose()
        {
            _running = false;
        }
    }

    /// <summary>极简日志,便于确认插件是否被启动器加载(不依赖任何日志框架)。</summary>
    public static class PluginLog
    {
        private static readonly string Path =
            Environment.GetEnvironmentVariable("APPSHORTCUTS_LOG")
            ?? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "appshortcuts-plugin.log");

        public static void Write(string line)
        {
            try
            {
                System.IO.File.AppendAllText(Path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ") + line + Environment.NewLine);
            }
            catch { }
        }
    }
}

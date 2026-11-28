using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace KeySeekInstaller
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // 命令行模式(便于自动化/脚本):--check / --install <目录> / --uninstall <目录>
            // <目录> 省略时自动检测
            if (args.Length > 0)
            {
                return RunCli(args);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new InstallerForm());
            return 0;
        }

        private static int RunCli(string[] args)
        {
            var op = args[0].ToLowerInvariant();
            try
            {
                string dir = args.Length > 1 ? args[1] : PowerToysLocator.Find();
                switch (op)
                {
                    case "--check":
                        Console.WriteLine("PowerToys: " + (dir ?? "未检测到"));
                        if (dir != null)
                        {
                            var dest = Path.Combine(dir, "RunPlugins", "KeySeek");
                            Console.WriteLine("插件: " + (Directory.Exists(dest) ? "已安装" : "未安装"));
                        }
                        return 0;
                    case "--install":
                        Installer.Install(dir);
                        return 0;
                    case "--uninstall":
                        Installer.Uninstall(dir);
                        return 0;
                    default:
                        Console.WriteLine("用法: KeySeekInstaller [--check|--install <目录>|--uninstall <目录>]");
                        return 1;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("错误: " + ex.Message);
                return 2;
            }
        }
    }

    /// <summary>定位与核心安装/卸载逻辑,GUI 与 CLI 共用。</summary>
    internal static class PowerToysLocator
    {
        public static string Find(string hint = null)
        {
            var candidates = new System.Collections.Generic.List<string>();
            if (!string.IsNullOrEmpty(hint)) candidates.Add(hint);
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PowerToys"));
            if (Environment.GetEnvironmentVariable("ProgramFiles") is string pf) candidates.Add(Path.Combine(pf, "PowerToys"));
            if (Environment.GetEnvironmentVariable("ProgramFiles(x86)") is string pfx86) candidates.Add(Path.Combine(pfx86, "PowerToys"));

            // 注册表卸载信息兜底(机器级/用户级)
            foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                try
                {
                    var root = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (root == null) continue;
                    foreach (var key in root.GetSubKeyNames().Where(k => k.IndexOf("PowerToys", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        using var k = root.OpenSubKey(key);
                        var loc = k?.GetValue("InstallLocation") as string;
                        if (string.IsNullOrEmpty(loc) && k?.GetValue("DisplayIcon") is string icon && icon.Length > 0)
                            loc = Path.GetDirectoryName(icon.Split(',')[0]);
                        if (!string.IsNullOrEmpty(loc)) candidates.Add(loc);
                    }
                }
                catch { }
            }

            return candidates.FirstOrDefault(c => c != null && File.Exists(Path.Combine(c, "PowerToys.PowerLauncher.exe")));
        }
    }

    internal static class Installer
    {
        public const string Version = "0.1.0";
        private const string PluginFolder = "KeySeek";

        public static void Install(string ptDir)
        {
            ptDir = RequirePtDir(ptDir);
            var dest = Path.Combine(ptDir, "RunPlugins", PluginFolder);
            Log($"PowerToys: {ptDir}");

            bool wasRunning = StopRun();
            RemoveLegacy(dest);
            Directory.CreateDirectory(dest);
            CleanDirectory(dest);
            ExtractPayload(dest);
            Log("已安装插件: " + dest);
            if (wasRunning || true) StartRun(ptDir);
            Log("PowerToys Run 已重启。聚焦目标应用 → 呼出搜索栏 → 输入 hk 浏览快捷键。");
        }

        public static void Uninstall(string ptDir)
        {
            ptDir = RequirePtDir(ptDir);
            var dest = Path.Combine(ptDir, "RunPlugins", PluginFolder);
            Log($"PowerToys: {ptDir}");

            bool wasRunning = StopRun();
            if (Directory.Exists(dest))
            {
                CleanDirectory(dest);
                Directory.Delete(dest, true);
                Log("已移除插件: " + dest);
            }
            else
            {
                Log("插件本就未安装");
            }
            RemoveLegacy(dest);
            if (wasRunning) StartRun(ptDir);
            Log("卸载完成。");
        }

        private static string RequirePtDir(string ptDir)
        {
            if (string.IsNullOrEmpty(ptDir)) ptDir = PowerToysLocator.Find();
            if (ptDir == null) throw new InvalidOperationException("未检测到 PowerToys 安装目录,请手动选择(需包含 PowerToys.PowerLauncher.exe)");
            if (!File.Exists(Path.Combine(ptDir, "PowerToys.PowerLauncher.exe")))
                throw new InvalidOperationException("所选目录不是 PowerToys 安装目录(缺少 PowerToys.PowerLauncher.exe): " + ptDir);
            return ptDir;
        }

        /// <summary>清理 v0.1.0 早期使用过的 AppShortcuts 目录(改名前)。</summary>
        private static void RemoveLegacy(string dest)
        {
            var legacy = Path.Combine(Path.GetDirectoryName(dest), "AppShortcuts");
            if (Directory.Exists(legacy))
            {
                Directory.Delete(legacy, true);
                Log("已清理旧版目录: " + legacy);
            }
        }

        private static bool StopRun()
        {
            var proc = Process.GetProcessesByName("PowerToys.PowerLauncher");
            if (proc.Length == 0) return false;
            foreach (var p in proc) { try { p.Kill(); } catch { } }
            Thread.Sleep(2000);
            return true;
        }

        private static void StartRun(string ptDir)
        {
            Process.Start(new ProcessStartInfo(Path.Combine(ptDir, "PowerToys.PowerLauncher.exe")) { UseShellExecute = true });
        }

        private static void CleanDirectory(string dir)
        {
            var di = new DirectoryInfo(dir);
            if (!di.Exists) return;
            foreach (var f in di.GetFiles()) { try { f.Delete(); } catch { } }
            foreach (var d in di.GetDirectories()) { try { d.Delete(true); } catch { } }
        }

        /// <summary>把内嵌在 exe 资源里的载荷 zip 解压到插件目录。</summary>
        private static void ExtractPayload(string dest)
        {
            var asm = Assembly.GetExecutingAssembly();
            var resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("payload.zip"));
            if (resName == null) throw new InvalidOperationException("安装器内缺少插件载荷(打包异常)");
            using var stream = asm.GetManifestResourceStream(resName);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            foreach (var entry in archive.Entries)
            {
                var target = Path.Combine(dest, entry.FullName);
                if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\")) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using var es = entry.Open();
                using var fs = File.Create(target);
                es.CopyTo(fs);
            }
        }

        public static void Log(string msg) => Console.WriteLine(msg);
    }

    /// <summary>图形界面:自动检测 + 手动选择目录 + 安装/卸载。</summary>
    internal class InstallerForm : Form
    {
        private readonly TextBox _dirBox;
        private readonly TextBox _log;
        private readonly Button _installBtn;
        private readonly Button _uninstallBtn;

        public InstallerForm()
        {
            Text = $"键搜 KeySeek (KeySeek) 安装器 v{Installer.Version}";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new System.Drawing.Size(560, 330);
            Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);

            var lbl1 = new Label { Text = "PowerToys 安装目录(已自动检测,可修改):", AutoSize = true, Left = 16, Top = 16 };
            _dirBox = new TextBox { Left = 16, Top = 40, Width = 440 };
            var browse = new Button { Text = "浏览…", Left = 464, Top = 38, Width = 80 };
            browse.Click += (s, e) =>
            {
                using var dlg = new FolderBrowserDialog { Description = "选择 PowerToys 安装目录(需包含 PowerToys.PowerLauncher.exe)" };
                if (dlg.ShowDialog(this) == DialogResult.OK) _dirBox.Text = dlg.SelectedPath;
            };

            var status = new Label
            {
                Text = "兼容范围: 按 PowerToys 0.102 (net10) 构建,其他大版本需重新编译插件",
                AutoSize = true, Left = 16, Top = 74,
                ForeColor = System.Drawing.Color.Gray,
            };

            _installBtn = new Button { Text = "安装", Left = 16, Top = 100, Width = 120, Height = 34 };
            _uninstallBtn = new Button { Text = "卸载", Left = 148, Top = 100, Width = 120, Height = 34 };
            var closeBtn = new Button { Text = "关闭", Left = 424, Top = 100, Width = 120, Height = 34 };
            _installBtn.Click += (s, e) => RunAsync("安装", () => Installer.Install(CurrentDir()));
            _uninstallBtn.Click += (s, e) =>
            {
                if (MessageBox.Show("确定卸载「键搜 KeySeek」插件?", "卸载", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                RunAsync("卸载", () => Installer.Uninstall(CurrentDir()));
            };
            closeBtn.Click += (s, e) => Close();

            _log = new TextBox
            {
                Left = 16, Top = 148, Width = 528, Height = 160,
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BackColor = System.Drawing.Color.White,
            };

            Controls.AddRange(new Control[] { lbl1, _dirBox, browse, status, _installBtn, _uninstallBtn, closeBtn, _log });

            // 启动时自动检测
            _dirBox.Text = PowerToysLocator.Find() ?? "";
            Log(_dirBox.Text.Length > 0 ? "已检测到 PowerToys 安装目录。" : "未检测到 PowerToys,请点击\"浏览…\"手动选择安装目录。");
        }

        private string CurrentDir()
        {
            var dir = _dirBox.Text.Trim().TrimEnd('\\');
            if (dir.Length == 0) throw new InvalidOperationException("请先填写或选择 PowerToys 安装目录");
            return dir;
        }

        private void RunAsync(string title, Action action)
        {
            SetBusy(true);
            Log($"—— {title}开始 ——");
            Task.Run(() =>
            {
                try
                {
                    action();
                    Log("—— 完成 ——");
                }
                catch (Exception ex)
                {
                    Log("错误: " + ex.Message);
                }
            }).ContinueWith(_ => BeginInvoke((MethodInvoker)(() => SetBusy(false))));
        }

        private void SetBusy(bool busy)
        {
            _installBtn.Enabled = _uninstallBtn.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        }

        private void Log(string msg)
        {
            if (_log.InvokeRequired) { _log.BeginInvoke((MethodInvoker)(() => Log(msg))); return; }
            _log.AppendText(msg + Environment.NewLine);
        }
    }
}

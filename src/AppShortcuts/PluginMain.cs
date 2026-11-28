using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wox.Plugin;

namespace AppShortcuts
{
    /// <summary>
    /// PowerToys Run 插件:搜索"当前聚焦应用"的命令快捷键,点击后把键位模拟发送给该应用。
    /// 无前缀全局搜索 → 只返回当前前台应用的匹配项;
    /// "hk" 前缀 → 浏览当前应用全部快捷键(空查询)或搜索。
    /// </summary>
    public class AppShortcutsPlugin : IPlugin, IContextMenu
    {
        private const string IconDark = "Images\\app.dark.png";
        private const int MaxResults = 9;

        /// <summary>0.102+ 启动器用此静态属性校验插件身份,必须与 plugin.json 的 ID 一致。</summary>
        public static string PluginID => "6E1F2A34-9C0D-4B7A-8E52-3D91C2F4A7B8";

        private PluginInitContext _ctx;
        private Db _db;
        private static ForegroundTracker _tracker;

        public string Name => "键搜 KeySeek";
        public string Description => "键搜:搜索当前聚焦应用的命令快捷键与菜单项,点击即执行";

        /// <summary>插件安装目录(AppContext.BaseDirectory 指向 PowerToys 根目录,不能用)。</summary>
        internal static string PluginDir =>
            Path.GetDirectoryName(typeof(AppShortcutsPlugin).Assembly.Location);

        public string IconPath => Path.Combine(PluginDir, IconDark);

        public void Init(PluginInitContext context)
        {
            _ctx = context;
            try
            {
                _db = Db.LoadAll(Path.Combine(PluginDir, "data"));
            }
            catch (Exception ex)
            {
                _db = new Db();
                PluginLog.Write("Init: 加载数据失败 " + ex);
            }
            _tracker ??= new ForegroundTracker();
            PluginLog.Write($"Init ok: datasets={_db.Count}, dir={PluginDir}, pid={Environment.ProcessId}");
        }

        public List<Result> Query(Query query)
        {
            var results = new List<Result>();
            try
            {
                bool keywordScope = !string.IsNullOrEmpty(query.ActionKeyword);
                string search = query.Search?.Trim() ?? "";

                var app = _tracker?.LastApp();
                if (app == null)
                {
                    if (keywordScope)
                        AddHint(results, "未捕捉到前台应用,请切到目标应用后重新呼出搜索栏");
                    return results;
                }

                var ds = _db?.ForProcess(app.ProcessName);
                if (ds == null)
                {
                    if (keywordScope)
                        AddHint(results, $"{app.ProcessName} 尚未收录快捷键数据(已收录:{string.Join("、", _db.AppNames())})");
                    return results;
                }

                // 全局无前缀搜索设分数门槛(精确/拼音全拼才出现),hk 前缀模式放行模糊结果
                var matched = keywordScope
                    ? ds.Search(search, MaxResults)
                    : ds.Search(search, MaxResults, minScore: 8);
                if (matched.Count == 0)
                {
                    if (keywordScope)
                        AddHint(results, $"在 {ds.DisplayName} 的快捷键表中没有匹配\"{search}\"的命令");
                    return results;
                }

                foreach (var cmd in matched)
                    results.Add(MakeResult(cmd, app, ds.DisplayName));

                if (keywordScope && search.Length == 0)
                {
                    var total = ds.Commands.Count;
                    if (total > matched.Count)
                        AddHint(results, $"共 {total} 条 {ds.DisplayName} 快捷键,继续输入筛选……");
                }
            }
            catch (Exception ex)
            {
                PluginLog.Write("Query 异常: " + ex);
            }
            return results;
        }

        private Result MakeResult(Command cmd, ForegroundApp app, string appName)
        {
            string subtitle;
            if (cmd.IsUia)
                subtitle = string.Join(" ▸ ", cmd.Path) + (string.IsNullOrEmpty(cmd.Note) ? "" : $"    ·    {cmd.Note}");
            else
                subtitle = $"{cmd.Keys}" + (string.IsNullOrEmpty(cmd.Note) ? "" : $"    ·    {cmd.Note}");

            return new Result
            {
                Title = cmd.Name,
                SubTitle = subtitle,
                IcoPath = IconPath,
                Score = 10,
                ContextData = cmd,
                Action = _ =>
                {
                    try
                    {
                        if (cmd.IsUia)
                        {
                            PluginLog.Write($"执行(UIA): {string.Join("/", cmd.Path)} @ {app.ProcessName}");
                            bool ok = UiInvoker.Invoke(app.Hwnd, cmd.Tab, cmd.Path, out var uiaError);
                            if (!ok)
                            {
                                PluginLog.Write("UIA 执行失败: " + uiaError);
                                return false;
                            }
                        }
                        else
                        {
                            PluginLog.Write($"执行: {cmd.Name} -> {cmd.Keys} @ {app.ProcessName}");
                            bool ok = KeySender.SendTo(app.Hwnd, cmd.Keys, out var error);
                            if (!ok)
                            {
                                PluginLog.Write("执行失败: " + error);
                                return false;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Write("执行异常: " + ex);
                        return false;
                    }
                    return true;
                },
            };
        }

        private void AddHint(List<Result> results, string text)
        {
            results.Add(new Result
            {
                Title = text,
                SubTitle = "AppShortcuts",
                IcoPath = IconPath,
                Score = 1,
            });
        }

        public List<ContextMenuResult> LoadContextMenus(Result selectedResult)
        {
            var list = new List<ContextMenuResult>();
            if (selectedResult?.ContextData is Command cmd)
            {
                string copyText = cmd.Keys.Length > 0 ? cmd.Keys : (cmd.IsUia ? cmd.Tab + " ▸ " + string.Join(" ▸ ", cmd.Path) : "");
                list.Add(new ContextMenuResult
                {
                    Title = cmd.Keys.Length > 0 ? "复制快捷键" : "复制菜单路径",
                    Glyph = "\uE8C8",
                    Action = _ =>
                    {
                        try { KeySender.CopyText(copyText); return true; }
                        catch (Exception ex) { PluginLog.Write("复制失败: " + ex); return false; }
                    },
                });
            }
            return list;
        }
    }
}

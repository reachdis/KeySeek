using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace AppShortcuts
{
    /// <summary>
    /// 通过 UI Automation 触发 Office 功能区/菜单命令:
    /// 切到指定标签页 → 按 Path 逐段找控件(精确→前缀→包含) → 中间段展开、末段触发。
    /// 控件树由应用自己暴露,名字即界面中文文字;找不到控件时记录原因、不误触。
    /// </summary>
    public static class UiInvoker
    {
        // 值得触发的控件类型(排除纯容器与静态文本)
        private static readonly ControlType[] InvokableTypes =
        {
            ControlType.Button, ControlType.MenuItem, ControlType.SplitButton,
            ControlType.ListItem, ControlType.ComboBox, ControlType.CheckBox,
            ControlType.Hyperlink, ControlType.DataItem, ControlType.RadioButton,
            ControlType.TreeItem, ControlType.TabItem,
        };

        public static bool Invoke(IntPtr hwnd, string tab, string[] path, out string error)
        {
            error = null;
            if (path == null || path.Length == 0)
            {
                error = "未配置 UIA 路径";
                return false;
            }
            // 激活尽力而为:UIA 的选择/触发模式不依赖前台窗口
            KeySender.ActivateWindow(hwnd);
            Thread.Sleep(150);

            AutomationElement root;
            try
            {
                root = AutomationElement.FromHandle(hwnd);
            }
            catch (Exception ex)
            {
                error = "连接 UIA 失败: " + ex.Message;
                return false;
            }

            // 1. 定位并选中标签页
            AutomationElement scope = root;
            if (!string.IsNullOrEmpty(tab))
            {
                var target = FindTab(root, tab);
                if (target == null)
                {
                    error = $"未找到标签页\"{tab}\"(应用可能没有该标签)";
                    return false;
                }
                try
                {
                    var sel = target.GetCurrentPattern(SelectionItemPattern.Pattern) as SelectionItemPattern;
                    sel?.Select();
                }
                catch (Exception ex)
                {
                    error = "切换标签页失败: " + ex.Message;
                    return false;
                }
                Thread.Sleep(250);
                // 选中标签页让该页内容进入控件树;内容是标签条的兄弟窗格,须从根部搜索
                scope = root;
            }

            // 2. 沿路径逐段走
            var popupScope = scope;
            for (int i = 0; i < path.Length; i++)
            {
                bool isLast = i == path.Length - 1;
                var el = FindByNameWithRetry(popupScope, path[i]);
                if (el == null)
                {
                    error = $"未找到控件\"{path[i]}\"{(i > 0 ? $"(展开\"{path[i - 1]}\"后)" : "")}";
                    return false;
                }

                if (isLast)
                {
                    return TryInvoke(el, out error);
                }

                if (!TryExpand(el, out error))
                    return false;
                Thread.Sleep(200);
                // 展开后的菜单是新的弹出窗口,挂在窗口根部
                popupScope = root;
            }
            return true;
        }

        /// <summary>按名字查找窗口内任意可触发元素并触发(供开始屏幕等场景)。</summary>
        public static bool InvokeFirst(IntPtr hwnd, string name, out string error)
        {
            error = null;
            AutomationElement root;
            try { root = AutomationElement.FromHandle(hwnd); }
            catch (Exception ex) { error = "连接 UIA 失败: " + ex.Message; return false; }
            var el = FindByName(root, name);
            if (el == null)
            {
                error = $"未找到元素\"{name}\"";
                return false;
            }
            return TryInvoke(el, out error);
        }

        private static AutomationElement FindTab(AutomationElement root, string tab)
        {
            // Office 的标签页可能暴露为 TabItem 或 ListItem(都在可选项里)
            foreach (var type in new[] { ControlType.TabItem, ControlType.ListItem })
            {
                var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, type);
                var tabs = root.FindAll(TreeScope.Descendants, cond);
                foreach (AutomationElement t in tabs)
                {
                    try
                    {
                        if (t.Current.Name != null && t.Current.Name.Contains(tab)) return t;
                    }
                    catch { }
                }
            }
            return null;
        }

        /// <summary>带重试的查找:UWP/XAML 页面异步加载、列表虚拟化会让节点延迟出现。
        /// 持续找不到时滚动可见列表(虚拟化列表只有进入视口的项才在控件树里)再找。</summary>
        private static AutomationElement FindByNameWithRetry(AutomationElement scope, string want)
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                var el = FindByName(scope, want);
                if (el != null) return el;
                Thread.Sleep(500);
            }
            // 滚动兜底
            for (int round = 0; round < 3; round++)
            {
                if (TryScrollDown(scope))
                {
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        var el = FindByName(scope, want);
                        if (el != null) return el;
                        Thread.Sleep(300);
                    }
                }
            }
            return null;
        }

        /// <summary>在 scope 子树里找一个可滚动容器并向下滚动一格。</summary>
        private static bool TryScrollDown(AutomationElement scope)
        {
            var all = scope.FindAll(TreeScope.Descendants, Condition.TrueCondition);
            foreach (AutomationElement el in all)
            {
                if (el.TryGetCurrentPattern(ScrollPattern.Pattern, out var pattern))
                {
                    var scroll = (ScrollPattern)pattern;
                    if (scroll.Current.VerticallyScrollable)
                    {
                        scroll.ScrollVertical(ScrollAmount.LargeIncrement);
                        scroll.ScrollVertical(ScrollAmount.LargeIncrement);
                        Thread.Sleep(400);
                        return true;
                    }
                }
            }
            return false;
        }

        // 同名多匹配时的类型优先级:页面内容控件优先于标题栏菜单等系统杂项
        private static readonly ControlType[] TypePriority =
        {
            ControlType.ListItem, ControlType.TreeItem, ControlType.Button, ControlType.SplitButton,
            ControlType.Hyperlink, ControlType.ComboBox, ControlType.CheckBox, ControlType.DataItem,
            ControlType.RadioButton, ControlType.TabItem, ControlType.MenuItem,
        };

        private static AutomationElement FindByName(AutomationElement scope, string want)
        {
            // 三级匹配:精确 > 前缀 > 包含(容忍"替换字体..."这类省略号后缀)
            var exact = new List<AutomationElement>();
            var prefix = new List<AutomationElement>();
            var contains = new List<AutomationElement>();
            var all = scope.FindAll(TreeScope.Descendants, Condition.TrueCondition);
            foreach (AutomationElement el in all)
            {
                string name;
                try
                {
                    name = el.Current.Name;
                }
                catch { continue; }
                if (string.IsNullOrWhiteSpace(name)) continue;

                if (!IsInvokableType(el)) continue;

                if (name.Equals(want, StringComparison.Ordinal)) exact.Add(el);
                else if (name.StartsWith(want, StringComparison.Ordinal)) prefix.Add(el);
                else if (name.Contains(want)) contains.Add(el);
            }
            return PickByType(exact) ?? PickByType(prefix) ?? PickByType(contains);
        }

        private static AutomationElement PickByType(List<AutomationElement> candidates)
        {
            foreach (var type in TypePriority)
            {
                foreach (var el in candidates)
                {
                    try
                    {
                        if (el.Current.ControlType == type) return el;
                    }
                    catch { }
                }
            }
            return candidates.FirstOrDefault();
        }

        private static bool IsInvokableType(AutomationElement el)
        {
            try
            {
                var ct = el.Current.ControlType;
                return ct != null && InvokableTypes.Contains(ct);
            }
            catch { return false; }
        }

        private static bool TryInvoke(AutomationElement el, out string error)
        {
            error = null;
            object pattern;
            if (el.TryGetCurrentPattern(InvokePattern.Pattern, out pattern))
            {
                ((InvokePattern)pattern).Invoke();
                return true;
            }
            if (el.TryGetCurrentPattern(TogglePattern.Pattern, out pattern))
            {
                ((TogglePattern)pattern).Toggle();
                return true;
            }
            if (el.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out pattern))
            {
                ((ExpandCollapsePattern)pattern).Expand(); // 展开即为所求(如打开下拉)
                return true;
            }
            if (el.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern))
            {
                ((SelectionItemPattern)pattern).Select();
                return true;
            }
            error = $"控件\"{el.Current.Name}\"不支持自动触发";
            return false;
        }

        private static bool TryExpand(AutomationElement el, out string error)
        {
            error = null;
            object pattern;
            if (el.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out pattern))
            {
                ((ExpandCollapsePattern)pattern).Expand();
                return true;
            }
            if (el.TryGetCurrentPattern(InvokePattern.Pattern, out pattern))
            {
                ((InvokePattern)pattern).Invoke(); // 部分按钮用点击展开下拉
                return true;
            }
            error = $"控件\"{el.Current.Name}\"无法展开";
            return false;
        }
    }
}

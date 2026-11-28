using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AppShortcuts
{
    public sealed class Command
    {
        public string Name { get; set; } = "";
        public string Keys { get; set; } = "";
        public string[] Keywords { get; set; } = Array.Empty<string>();
        public string Note { get; set; } = "";
        // 无原生快捷键的命令:通过 UIA 在功能区触发。Tab=所在标签页;Path=控件名逐段路径。
        public string Tab { get; set; } = "";
        public string[] Path { get; set; } = Array.Empty<string>();
        public bool IsUia => Keys.Length == 0 && Path.Length > 0;
    }

    public sealed class AppDataset
    {
        public string App { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string[] Processes { get; set; } = Array.Empty<string>();
        public List<Command> Commands { get; set; } = new List<Command>();

        // 匹配层级分值:越高越精确。精确/前缀/拼音全拼视为明确意图,其余算模糊。
        private const int TierExact = 10;
        private const int TierPinyinFull = 8;
        private const int TierPrefix = 6;
        private const int TierContains = 4;
        private const int TierPinyinInitials = 4;
        private const int TierFuzzy = 3;      // 编辑距离容错 / 跳字子序列

        /// <summary>
        /// 分层模糊匹配:所有查询词都必须命中该命令的某个关键词(允许错字、跳字、拼音)。
        /// 含模糊命中的结果总分 ×0.6 降权,保证精确结果始终排前。
        /// minScore 用于全局搜索门槛(避免弱匹配噪音);query 为空时返回浏览列表。
        /// </summary>
        public List<Command> Search(string query, int max = 9, int minScore = 0)
        {
            var tokens = (query ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
                return Commands.Take(max).ToList();

            var scored = new List<(Command cmd, int score)>();
            foreach (var cmd in Commands)
            {
                int total = 0;
                bool ok = true;
                bool anyFuzzy = false;
                foreach (var token in tokens)
                {
                    int best = BestTokenScore(cmd.Keywords, token, out bool tokenFuzzy);
                    if (best == 0) { ok = false; break; }
                    total += best;
                    anyFuzzy |= tokenFuzzy;
                }
                if (!ok) continue;
                if (anyFuzzy) total = (int)(total * 0.6);
                if (total >= minScore && total > 0)
                    scored.Add((cmd, total));
            }

            return scored.OrderByDescending(s => s.score).Take(max).Select(s => s.cmd).ToList();
        }

        /// <summary>取所有关键词中对 token 的最高匹配分;tokenFuzzy 表示最高分本身是否模糊。</summary>
        private static int BestTokenScore(string[] keywords, string token, out bool tokenFuzzy)
        {
            tokenFuzzy = true;
            int best = 0;
            foreach (var kw in keywords)
            {
                if (string.IsNullOrEmpty(kw)) continue;
                int s = ScoreAgainstKeyword(kw, token, out bool kwFuzzy);
                if (s > best)
                {
                    best = s;
                    tokenFuzzy = kwFuzzy;
                }
            }
            return best;
        }

        private static int ScoreAgainstKeyword(string kwRaw, string token, out bool fuzzy)
        {
            fuzzy = false;
            string kw = kwRaw.ToLowerInvariant();
            if (kw.Length == 0 || token.Length == 0) return 0;

            if (kw == token) return TierExact;
            if ((token.StartsWith(kw) && kw.Length >= 2) || kw.StartsWith(token)) return TierPrefix;
            if ((token.Contains(kw) && kw.Length >= 2) || (kw.Contains(token) && token.Length >= 2))
                return TierContains;

            // 拼音全拼 / 首字母(拉丁用户或英文输入法模式)
            string py = PinyinTable.Of(kw);
            if (py == token) return TierPinyinFull;
            string ini = PinyinTable.Initials(kw);
            if (ini == token) return TierPinyinInitials;
            int pyThr = Math.Max(py.Length, token.Length) <= 3 ? 1
                      : Math.Max(py.Length, token.Length) <= 6 ? 2 : 3;
            if (token.Length >= 3)
            {
                int d = Levenshtein(py, token);
                if (d <= pyThr)
                {
                    fuzzy = true;
                    return Math.Max(1, TierFuzzy - (d - 1)); // 距离越近分越高
                }
            }

            // 中文错字/漏字容错
            int maxlen = Math.Max(kw.Length, token.Length);
            int thr = maxlen <= 3 ? 1 : maxlen <= 6 ? 2 : 3;
            {
                int d = Levenshtein(kw, token);
                if (d <= thr)
                {
                    fuzzy = true;
                    return Math.Max(1, TierFuzzy - (d - 1));
                }
            }

            // 跳字匹配:"新灯" ⊆ "新建幻灯片"
            if (token.Length >= 2 && IsSubsequence(token, kw))
            {
                fuzzy = true;
                return TierFuzzy;
            }
            return 0;
        }

        private static bool IsSubsequence(string needle, string haystack)
        {
            if (needle.Length > haystack.Length) return false;
            int i = 0;
            foreach (char c in haystack)
            {
                if (c == needle[i] && ++i == needle.Length) return true;
            }
            return false;
        }

        private static int Levenshtein(string a, string b)
        {
            if (a.Length == 0) return b.Length;
            if (b.Length == 0) return a.Length;
            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                }
                (prev, cur) = (cur, prev);
            }
            return prev[b.Length];
        }
    }

    /// <summary>加载并检索各应用的快捷键数据集。</summary>
    public sealed class Db
    {
        private readonly List<AppDataset> _datasets = new List<AppDataset>();

        public static Db LoadAll(string dataDir)
        {
            var db = new Db();
            if (!Directory.Exists(dataDir))
            {
                PluginLog.Write($"Db: 数据目录不存在 {dataDir}");
                return db;
            }

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };

            foreach (var file in Directory.GetFiles(dataDir, "*.json"))
            {
                try
                {
                    var ds = JsonSerializer.Deserialize<AppDataset>(File.ReadAllText(file), options);
                    if (ds?.Commands == null || ds.Commands.Count == 0) continue;
                    ds.Processes = ds.Processes.Select(p => p.ToLowerInvariant()).ToArray();
                    db._datasets.Add(ds);
                }
                catch (Exception ex)
                {
                    PluginLog.Write($"Db: 解析 {file} 失败 {ex.Message}");
                }
            }

            PluginLog.Write($"Db: 已加载 {db._datasets.Count} 个数据集, 共 {db._datasets.Sum(d => d.Commands.Count)} 条命令");
            return db;
        }

        public int Count => _datasets.Count;

        public IEnumerable<string> AppNames() => _datasets.Select(d => d.DisplayName);

        public IEnumerable<AppDataset> Datasets() => _datasets;

        /// <summary>按进程名(如 powerpnt.exe)取数据集。</summary>
        public AppDataset ForProcess(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return null;
            processName = processName.ToLowerInvariant();
            return _datasets.FirstOrDefault(d => d.Processes.Contains(processName));
        }
    }
}

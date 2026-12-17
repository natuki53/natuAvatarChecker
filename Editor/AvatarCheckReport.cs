using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    public enum CheckSeverity
    {
        Info,
        Warn,
        Error,
    }

    /// <summary>指摘の分類。ウィンドウのタブや Markdown の節に使う。</summary>
    public static class CheckCategory
    {
        public const string Environment = "環境";
        public const string Basic = "基本設定";
        public const string Expression = "Expression";
        public const string Component = "コンポーネント";
        public const string Material = "マテリアル";
        public const string Performance = "パフォーマンス";
        public const string Lighting = "ライティング";
        public const string Fallback = "セーフティ";
        public const string Animator = "アニメーター";
        public const string PhysBone = "PhysBone";

        public static readonly string[] All =
        {
            Environment, Basic, Expression, Component, Material, Performance, Lighting, Fallback, Animator, PhysBone,
        };
    }

    [Serializable]
    public class CheckItem
    {
        public string severity;
        public string category;
        public string message;
        /// <summary>直し方の一言説明。</summary>
        public string hint;
        /// <summary>元のアバターのルートからの相対パス（"" はルート自身）。null なら対象オブジェクトなし。</summary>
        public string objectPath;
        /// <summary>アセット（マテリアルやコントローラーなど）を指すときの参照。JSON には出さない。</summary>
        [NonSerialized] public UnityEngine.Object context;
        [NonSerialized] internal RootFix fix;

        public CheckSeverity Severity =>
            Enum.TryParse(severity, out CheckSeverity s) ? s : CheckSeverity.Info;

        public bool HasTarget => context != null || objectPath != null;
    }

    [Serializable]
    public class MetricItem
    {
        public string name;
        public string value;
    }

    /// <summary>パフォーマンスの 1 項目。上限値は SDK が持つ公式値。</summary>
    [Serializable]
    public class PerfRow
    {
        [NonSerialized] public string hint;
        public string platform;   // "PC" / "Quest"
        public string category;   // AvatarPerformanceCategory 名
        public string label;      // 表示名
        public string value;      // 現在値
        public string rating;     // Excellent / Good / Medium / Poor / Very Poor
        public string excellent;
        public string good;
        public string medium;
        public string poor;
    }

    /// <summary>撮影結果。texture はウィンドウ表示用で JSON には出さない。</summary>
    [Serializable]
    public class CaptureInfo
    {
        public string id;
        public string group;       // "lighting" / "fallback"
        public string label;
        public string description;
        public string fileName;
        public float whiteRatio;
        public float blackRatio;
        public bool detailChecked;
        public string detailFileName;
        public float meanLuminance;
        public string verdict;     // 一言の判定
        public string severity;    // 判定の重要度
        [NonSerialized] public Texture2D texture;
        [NonSerialized] public Texture2D detailTexture;
    }

    /// <summary>シェーダーがブロックされたときの予測（マテリアル単位）。</summary>
    [Serializable]
    public class FallbackRow
    {
        public string material;
        public string shader;
        public string fallbackTag;
        public string predicted;
        public string outcome;     // "消える" / "Standard" / "変化なし" / "簡易表示"
        public string severity;
        public string objectPath;
        [NonSerialized] public Material materialRef;
    }

    [Serializable]
    public class EnvRow
    {
        public string name;
        public string value;
        public string severity;
    }

    [Serializable]
    public class ReportDto
    {
        public string platform;
        public string checkOptions;
        public string tool;
        public string checkedAt;
        public string avatarName;
        public string target;
        public string buildState;
        public string verdict;
        public int errorCount;
        public int warnCount;
        public int infoCount;
        public string pcRating;
        public string questRating;
        public List<EnvRow> environment;
        public AvatarBundleSize bundleSize;
        public List<MetricItem> metrics;
        public List<CheckItem> items;
        public List<PerfRow> performance;
        public List<CaptureInfo> captures;
        public List<FallbackRow> fallback;
    }

    /// <summary>
    /// 1 アバター分の検査結果。ToText で人が読む形式、ToJson で機械可読な形式、ToMarkdown でレポート用に変換する。
    /// </summary>
    public class AvatarCheckReport
    {
        public const string ToolName = "natuAvatarChecker";
        public static readonly string ToolVersion =
            UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(AvatarCheckReport).Assembly)?.version ?? "dev";

        public string AvatarName { get; }
        public string Target { get; }
        public string CheckOptions { get; set; }
        public DateTime CheckedAt { get; } = DateTime.Now;

        /// <summary>NDMF を適用した状態で数えたかなど、検査対象の状態の説明。</summary>
        public string BuildState { get; set; } = Tr("ビルド前の構成", "Before build");
        public string PcRating { get; set; } = "-";
        public string QuestRating { get; set; } = "-";
        public AvatarPlatform Platform { get; internal set; } = AvatarPlatform.PC;
        public string Rating => Platform == AvatarPlatform.Quest ? QuestRating : PcRating;
        public string RatingSummary => $"{Platform} {Rating}";

        private readonly List<CheckItem> _items = new List<CheckItem>();
        private readonly List<MetricItem> _metrics = new List<MetricItem>();

        public List<PerfRow> Performance { get; } = new List<PerfRow>();
        public List<CaptureInfo> Captures { get; } = new List<CaptureInfo>();
        public List<FallbackRow> Fallback { get; } = new List<FallbackRow>();
        public List<EnvRow> Environment { get; } = new List<EnvRow>();
        public AvatarBundleSize BundleSize { get; private set; }
        private readonly List<CheckItem> sizeIssues = new List<CheckItem>();

        internal void SetBundleSize(AvatarBundleSize size, WarningSettings warnings)
        {
            foreach (var issue in sizeIssues) _items.Remove(issue);
            sizeIssues.Clear();
            BundleSize = size;
            foreach (bool download in new[] { true, false })
            {
                long bytes = size.Bytes(download);
                long limit = size.Max(download);
                long warning = warnings.SizeWarning(Platform, download);
                bool error = bytes > limit;
                var mode = warnings.Get(CheckCategory.Performance);
                if (!error && (warning <= 0 || bytes <= warning || mode == WarningSettings.Mode.Hidden)) continue;
                var severity = error ? CheckSeverity.Error :
                    mode == WarningSettings.Mode.Info ? CheckSeverity.Info : CheckSeverity.Warn;
                string label = AvatarBundleSize.Title(download);
                string bound = AvatarBundleSize.Format(error ? limit : warning);
                string threshold = error ? Tr("SDK 上限", "SDK limit") : Tr("警告値", "warning threshold");
                sizeIssues.Add(Add(severity, CheckCategory.Performance,
                    Tr($"[{Platform}] 前回のビルドの{label}容量が{threshold}を超えています（{AvatarBundleSize.Format(bytes)} / {bound}）。",
                        $"[{Platform}] Last build — {label} size exceeds the {threshold} ({AvatarBundleSize.Format(bytes)} / {bound})."), null));
            }
        }

        public IReadOnlyList<CheckItem> Items => _items;
        public IReadOnlyList<MetricItem> Metrics => _metrics;

        public AvatarCheckReport(string avatarName, string target)
        {
            AvatarName = avatarName;
            Target = target;
        }

        public void Add(CheckSeverity severity, string category, string message)
        {
            Add(severity, category, message, null);
        }

        public CheckItem Add(CheckSeverity severity, string category, string message, string hint,
            string objectPath = null, UnityEngine.Object context = null)
        {
            var item = new CheckItem
            {
                severity = severity.ToString(),
                category = category,
                message = message,
                hint = hint,
                objectPath = objectPath,
                context = context,
            };
            _items.Add(item);
            return item;
        }

        public void AddMetric(string name, string value)
        {
            _metrics.Add(new MetricItem { name = name, value = value });
        }

        public void AddEnv(string name, string value, CheckSeverity severity)
        {
            Environment.Add(new EnvRow { name = name, value = value, severity = severity.ToString() });
        }

        public int ErrorCount => CountOf(CheckSeverity.Error);
        public int WarnCount => CountOf(CheckSeverity.Warn);
        public int InfoCount => CountOf(CheckSeverity.Info);
        public bool HasErrors => ErrorCount > 0;
        internal readonly HashSet<string> HiddenWarnings = new HashSet<string>();

        internal void ApplyWarnings(WarningSettings settings)
        {
            foreach (var category in CheckCategory.All)
                if (settings.Get(category) == WarningSettings.Mode.Hidden) HiddenWarnings.Add(category);
            _items.RemoveAll(i => i.Severity == CheckSeverity.Warn && HiddenWarnings.Contains(i.category));
            foreach (var i in _items)
                if (i.Severity == CheckSeverity.Warn && settings.Get(i.category) == WarningSettings.Mode.Info)
                    i.severity = nameof(CheckSeverity.Info);

            // Keep measurements and predictions even when the related warning is disabled.
            string RatingFor(string severity, string category) =>
                severity == nameof(CheckSeverity.Warn) && settings.Get(category) != WarningSettings.Mode.Warning
                    ? nameof(CheckSeverity.Info) : severity;
            foreach (var row in Environment) row.severity = RatingFor(row.severity, CheckCategory.Environment);
            foreach (var row in Fallback) row.severity = RatingFor(row.severity, CheckCategory.Fallback);
            foreach (var row in Captures) row.severity = RatingFor(row.severity, CheckCategory.Lighting);
            if (HiddenWarnings.Count > 0) CheckOptions += ", Muted=" + string.Join("/", HiddenWarnings);
        }

        /// <summary>OK / 要確認 / NG の 3 段階。エラーが 1 つでもあれば NG。</summary>
        public string Verdict => ErrorCount > 0 ? "NG" : WarnCount > 0 ? "要確認" : "OK";
        internal string DisplayVerdict => WarnCount > 0 && !HasErrors ? Tr("要確認", "Review") : Verdict;

        public IEnumerable<CheckItem> ItemsSorted =>
            _items.OrderByDescending(i => (int)i.Severity)
                .ThenBy(i => Array.IndexOf(CheckCategory.All, i.category));

        private int CountOf(CheckSeverity severity)
        {
            var name = severity.ToString();
            int n = 0;
            foreach (var item in _items)
            {
                if (item.severity == name) n++;
            }
            return n;
        }

        public static string SeverityLabel(string severity)
        {
            switch (severity)
            {
                case "Error": return Tr("エラー", "Error");
                case "Warn": return Tr("警告", "Warning");
                default: return Tr("情報", "Info");
            }
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"=== {ToolName} {ToolVersion}: {AvatarName} ===");
            sb.AppendLine(Tr($"対象: {Target}", $"Target — {Target}"));
            sb.AppendLine(Tr($"状態: {BuildState}", $"Configuration — {BuildState}"));
            sb.AppendLine(Tr($"判定: {Verdict}（エラー {ErrorCount} / 警告 {WarnCount} / 情報 {InfoCount}）", $"{DisplayVerdict} ({ErrorCount} errors / {WarnCount} warnings / {InfoCount} info)"));
            sb.AppendLine(Tr($"パフォーマンス: {RatingSummary}", $"Performance — {RatingSummary}"));
            sb.AppendLine(Tr("--- 指標 ---", "--- Metrics ---"));
            if (BundleSize != null)
            {
                sb.AppendLine(Tr("  最終ビルド ", "  Last build ") + (BundleSize.builtAt ?? "—"));
                foreach (bool download in new[] { true, false })
                    sb.AppendLine($"  {AvatarBundleSize.Title(download)}  {BundleSize.Summary(download)}");
            }
            foreach (var m in _metrics)
            {
                sb.AppendLine($"  {m.name}: {m.value}");
            }
            sb.AppendLine(Tr("--- 検出事項 ---", "--- Issues ---"));
            if (_items.Count == 0)
            {
                sb.AppendLine(Tr("  なし", "  None"));
            }
            foreach (var item in ItemsSorted)
            {
                sb.AppendLine($"  [{SeverityLabel(item.severity)}] ({Category(item.category)}) {item.message}");
                if (!string.IsNullOrEmpty(item.hint)) sb.AppendLine($"      → {item.hint}");
            }
            return sb.ToString();
        }

        public ReportDto ToDto()
        {
            return new ReportDto
            {
                checkOptions = CheckOptions,
                platform = Platform.ToString(),
                tool = $"{ToolName} {ToolVersion}",
                checkedAt = CheckedAt.ToString("yyyy-MM-ddTHH:mm:ss"),
                avatarName = AvatarName,
                target = Target,
                buildState = BuildState,
                verdict = Verdict,
                errorCount = ErrorCount,
                warnCount = WarnCount,
                infoCount = InfoCount,
                pcRating = PcRating,
                questRating = QuestRating,
                environment = Environment,
                bundleSize = BundleSize,
                metrics = _metrics,
                items = ItemsSorted.ToList(),
                performance = Performance,
                captures = Captures,
                fallback = Fallback,
            };
        }

        public string ToJson() => JsonUtility.ToJson(ToDto(), true);
    }
}

using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>レポートを Markdown・画像・JSON・テキストで書き出す。</summary>
    public static class ReportExporter
    {
        public const string DefaultRoot = "natuAvatarCheckerReports";

        public static string DefaultFolder(AvatarCheckReport report)
        {
            return Path.Combine(Path.GetFullPath(DefaultRoot), $"{SafeFileName(report.AvatarName)}_{report.CheckedAt:yyyyMMdd_HHmmss}");
        }

        /// <summary>フォルダに書き出し、Markdown のパスを返す。</summary>
        public static string Save(AvatarCheckReport report, string folder)
        {
            Directory.CreateDirectory(folder);
            var imagesDir = Path.Combine(folder, "images");
            var utf8 = new UTF8Encoding(false);

            foreach (var c in report.Captures.Where(c => c.texture != null))
            {
                Directory.CreateDirectory(imagesDir);
                File.WriteAllBytes(Path.Combine(imagesDir, c.fileName), c.texture.EncodeToPNG());
                if (c.detailTexture != null)
                    File.WriteAllBytes(Path.Combine(imagesDir, c.detailFileName), c.detailTexture.EncodeToPNG());
            }

            var md = Path.Combine(folder, "report.md");
            File.WriteAllText(md, ToMarkdown(report), utf8);
            File.WriteAllText(Path.Combine(folder, "report.json"), report.ToJson(), utf8);
            File.WriteAllText(Path.Combine(folder, "report.txt"), report.ToText(), utf8);
            return md;
        }

        public static string SafeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "avatar";
            // 他の OS で作成したレポートも Windows で開けるようにする。
            var chars = name.Trim().TrimEnd('.', ' ').ToCharArray();
            if (chars.Length == 0) return "avatar";
            for (int i = 0; i < chars.Length; i++)
            {
                if (char.IsControl(chars[i]) || "<>:\"/\\|?*".IndexOf(chars[i]) >= 0) chars[i] = '_';
            }
            var safe = new string(chars);
            var stem = safe.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" ||
                (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
                 "123456789¹²³".IndexOf(stem[3]) >= 0))
                return "_" + safe;
            return safe;
        }

        private static string Esc(string s) => (s ?? "").Replace("|", "\\|").Replace("\n", " ");

        private static string Mark(string severity)
        {
            switch (severity)
            {
                case "Error": return Tr("🔴 エラー", "🔴 Error");
                case "Warn": return Tr("🟡 警告", "🟡 Warning");
                default: return Tr("🔵 情報", "🔵 Info");
            }
        }

        public static string ToMarkdown(AvatarCheckReport r)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Tr($"# {Esc(r.AvatarName)} の検査レポート", $"# {Esc(r.AvatarName)} check report"));
            sb.AppendLine();
            string verdictMark = r.Verdict == "NG" ? "🔴" : r.Verdict == "要確認" ? "🟡" : "🟢";
            sb.AppendLine(Tr($"**判定: {verdictMark} {r.Verdict}**（エラー {r.ErrorCount} / 警告 {r.WarnCount} / 情報 {r.InfoCount}）", $"**Result {verdictMark} {r.DisplayVerdict}** ({r.ErrorCount} errors / {r.WarnCount} warnings / {r.InfoCount} info)"));
            sb.AppendLine();
            sb.AppendLine(Tr("| 項目 | 内容 |", "| Item | Value |"));
            sb.AppendLine("|---|---|");
            sb.AppendLine(Tr($"| 対象 | `{Esc(r.Target)}` |", $"| Target | `{Esc(r.Target)}` |"));
            sb.AppendLine(Tr($"| 検査日時 | {r.CheckedAt:yyyy-MM-dd HH:mm:ss} |", $"| Checked | {r.CheckedAt:yyyy-MM-dd HH:mm:ss} |"));
            sb.AppendLine(Tr($"| 計測した状態 | {Esc(r.BuildState)} |", $"| Configuration | {Esc(r.BuildState)} |"));
            if (r.BundleSize != null)
            {
                sb.AppendLine($"| {Tr("最終ビルド", "Last build")} | {r.BundleSize.builtAt ?? "—"} |");
                foreach (bool download in new[] { true, false })
                    sb.AppendLine($"| {AvatarBundleSize.Title(download)} / {Tr("上限", "Limit")} | {r.BundleSize.Summary(download)} |");
            }
            sb.AppendLine(Tr($"| パフォーマンス（SDK 判定） | {r.Platform} **{r.Rating}** |", $"| Performance (SDK) | {r.Platform} **{r.Rating}** |"));
            sb.AppendLine(Tr($"| ツール | {AvatarCheckReport.ToolName} {AvatarCheckReport.ToolVersion} |", $"| Tool | {AvatarCheckReport.ToolName} {AvatarCheckReport.ToolVersion} |"));
            sb.AppendLine();

            var standard = r.Captures.FirstOrDefault(c => c.id == "standard");
            if (standard != null && standard.texture != null)
            {
                sb.AppendLine(Tr($"<img src=\"images/{standard.fileName}\" width=\"240\" alt=\"標準ライトでの見た目\">", $"<img src=\"images/{standard.fileName}\" width=\"240\" alt=\"Standard lighting\">"));
                sb.AppendLine();
            }

            // 指摘一覧
            sb.AppendLine(Tr("## 指摘一覧", "## Issues"));
            sb.AppendLine();
            if (r.Items.Count == 0)
            {
                sb.AppendLine(Tr("指摘はありません。", "No issues."));
            }
            foreach (var group in r.ItemsSorted.GroupBy(i => i.category).OrderBy(g => Array.IndexOf(CheckCategory.All, g.Key)))
            {
                sb.AppendLine($"### {Category(group.Key)}");
                sb.AppendLine();
                foreach (var item in group.OrderByDescending(i => (int)i.Severity))
                {
                    sb.AppendLine($"- {Mark(item.severity)} {Esc(item.message)}");
                    if (!string.IsNullOrEmpty(item.hint)) sb.AppendLine(Tr($"  - 直し方: {Esc(item.hint)}", $"  - How to check — {Esc(item.hint)}"));
                    if (!string.IsNullOrEmpty(item.objectPath)) sb.AppendLine(Tr($"  - 対象: `{Esc(item.objectPath)}`", $"  - Object — `{Esc(item.objectPath)}`"));
                    else if (item.context != null) sb.AppendLine(Tr($"  - 対象: `{Esc(item.context.name)}`", $"  - Asset — `{Esc(item.context.name)}`"));
                }
                sb.AppendLine();
            }

            // パフォーマンス
            foreach (var platform in new[] { "PC", "Quest" })
            {
                var rows = r.Performance.Where(p => p.platform == platform).ToList();
                if (rows.Count == 0) continue;
                sb.AppendLine(Tr($"## パフォーマンス（{platform}: {(platform == "PC" ? r.PcRating : r.QuestRating)}）", $"## Performance ({platform}, {(platform == "PC" ? r.PcRating : r.QuestRating)})"));
                sb.AppendLine();
                sb.AppendLine(Tr("| 項目 | 値 | ランク | Excellent | Good | Medium | Poor |", "| Item | Value | Rank | Excellent | Good | Medium | Poor |"));
                sb.AppendLine("|---|---:|---|---:|---:|---:|---:|");
                foreach (var p in rows)
                {
                    var rating = p.rating == "Very Poor" ? "**Very Poor**" : p.rating;
                    sb.AppendLine($"| {Esc(p.label)} | {Esc(p.value)} | {rating} | {Esc(p.excellent)} | {Esc(p.good)} | {Esc(p.medium)} | {Esc(p.poor)} |");
                }
                sb.AppendLine();
                sb.AppendLine(Tr("上限値は VRChat SDK が持つ公式の値です。", "Rank limits come from the VRChat SDK."));
                sb.AppendLine();
            }

            // ライティング
            var lighting = r.Captures.Where(c => c.group == "lighting").ToList();
            if (lighting.Count > 0)
            {
                sb.AppendLine(Tr("## ライティング", "## Lighting"));
                sb.AppendLine();
                sb.AppendLine(Tr("光量を変えると模様や陰影が戻る範囲を示します。検出画像では赤が白飛び、水色が黒つぶれです。", "Marked areas regain detail at a different light level. Red shows clipped highlights and cyan shows crushed shadows."));
                sb.AppendLine();
                sb.AppendLine(Tr("| 条件 | 画像 | 判定 | 白飛び | 黒つぶれ | 平均輝度 |", "| Preset | Image | Result | Highlights | Shadows | Mean luminance |"));
                sb.AppendLine("|---|---|---|---:|---:|---:|");
                foreach (var c in lighting)
                {
                    string mark = string.IsNullOrEmpty(c.detailFileName) ? "" : $"<br>[{Tr("検出画像", "Detail loss")}](images/{c.detailFileName})";
                    string Percent(float value) => c.detailChecked ? LightingChecks.Pct(value) : "—";
                    sb.AppendLine($"| **{Esc(c.label)}**<br>{Esc(c.description)} | <img src=\"images/{c.fileName}\" width=\"120\">{mark} | {Esc(c.verdict)} | {Percent(c.whiteRatio)} | {Percent(c.blackRatio)} | {c.meanLuminance:0.00} |");
                }
                sb.AppendLine();
            }

            // セーフティ
            if (r.Fallback.Count > 0)
            {
                sb.AppendLine(Tr("## セーフティ（シェーダーブロック時の予測）", "## Safety (shader fallback preview)"));
                sb.AppendLine();
                if (r.Captures.Any(c => c.group == "fallback"))
                {
                    sb.AppendLine(Tr("| 照明 | 通常 | セーフティ（予測） |", "| Lighting | Normal | Safety preview |"));
                    sb.AppendLine("|---|---|---|");
                    foreach (var preset in LightingPresets.All)
                    {
                        var fb = r.Captures.FirstOrDefault(c => c.id == FallbackChecks.CaptureId(preset.Id));
                        if (fb == null) continue;
                        var normal = r.Captures.FirstOrDefault(c => c.id == preset.Id);
                        var image = normal == null ? "—" : $"<img src=\"images/{normal.fileName}\" width=\"180\">";
                        sb.AppendLine($"| {preset.DisplayLabel} | {image} | <img src=\"images/{fb.fileName}\" width=\"180\"> |");
                    }
                    sb.AppendLine();
                }
                sb.AppendLine(Tr("| マテリアル | シェーダー | VRCFallback | 置き換え先 | 結果 |", "| Material | Shader | VRCFallback | Replacement | Result |"));
                sb.AppendLine("|---|---|---|---|---|");
                foreach (var f in r.Fallback)
                {
                    sb.AppendLine($"| {Esc(f.material)} | {Esc(f.shader)} | {Esc(f.fallbackTag)} | {Esc(f.predicted)} | {Esc(f.outcome)} |");
                }
                sb.AppendLine();
                sb.AppendLine(Tr("予測は VRChat 公式の Shader Fallback の規則に沿ったものです。実機では Action Menu > Options > Avatar > Fallback Shaders で確認できます。", "Based on VRChat's Shader Fallback rules. Check in VRChat with Fallback Shaders."));
                sb.AppendLine();
            }

            // 環境と指標
            sb.AppendLine(Tr("## 環境", "## Environment"));
            sb.AppendLine();
            sb.AppendLine(Tr("| 項目 | 値 |", "| Item | Value |"));
            sb.AppendLine("|---|---|");
            foreach (var e in r.Environment)
            {
                sb.AppendLine($"| {Esc(e.name)} | {(e.severity == "Info" ? "" : "⚠ ")}{Esc(e.value)} |");
            }
            sb.AppendLine();
            sb.AppendLine(Tr("## 指標", "## Metrics"));
            sb.AppendLine();
            sb.AppendLine(Tr("| 項目 | 値 |", "| Item | Value |"));
            sb.AppendLine("|---|---|");
            foreach (var m in r.Metrics)
            {
                sb.AppendLine($"| {Esc(m.name)} | {Esc(m.value)} |");
            }
            return sb.ToString();
        }
    }
}

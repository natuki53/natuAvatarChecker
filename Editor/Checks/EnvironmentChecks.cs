using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>プロジェクトの環境（Unity・パス・VCC・SDK・関連ツール）を確認する。</summary>
    public static class EnvironmentChecks
    {
        /// <summary>VRChat が現在推奨している Unity のバージョン。</summary>
        public const string RecommendedUnity = "2022.3.22f1";

        public static void Run(AvatarCheckReport report)
        {
            PackageVersions.Invalidate();
            const string cat = CheckCategory.Environment;

            // Unity のバージョン
            var unity = Application.unityVersion;
            if (unity == RecommendedUnity)
            {
                report.AddEnv("Unity", unity, CheckSeverity.Info);
            }
            else
            {
                report.AddEnv("Unity", Tr($"{unity}（推奨 {RecommendedUnity}）", $"{unity} (recommended {RecommendedUnity})"), CheckSeverity.Warn);
                report.Add(CheckSeverity.Warn, cat, Tr($"Unity {unity} を使っています。VRChat の推奨は {RecommendedUnity} です。", $"Unity {unity} is installed. VRChat recommends {RecommendedUnity}."),
                    Tr("VRChat Creator Companion（VCC）から推奨バージョンでプロジェクトを開き直してください。", "Open this project in the recommended version using VRChat Creator Companion (VCC)."));
            }

            // プロジェクトのパス
            var projectPath = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            bool nonAscii = projectPath.Any(c => c > 0x7E);
            bool hasSpace = projectPath.Contains(' ');
            if (nonAscii)
            {
                report.AddEnv(Tr("プロジェクトのパス", "Project path"), Tr("ASCII 範囲外の文字あり", "Non-ASCII characters"), CheckSeverity.Warn);
                report.Add(CheckSeverity.Warn, cat, Tr("プロジェクトのパスに日本語などの ASCII 範囲外の文字が含まれています。", "The project path contains non-ASCII characters."),
                    Tr("ビルドやシェーダーのコンパイルが失敗する原因になります。半角英数字だけのフォルダ（例: C:\\VRChat\\Project）へ移してください。", "Use an ASCII-only path to avoid problems with builds and shader compilation."));
            }
            else
            {
                report.AddEnv(Tr("プロジェクトのパス", "Project path"), hasSpace ? Tr("空白あり", "Contains spaces") : Tr("問題なし", "OK"), CheckSeverity.Info);
                if (hasSpace)
                {
                    report.Add(CheckSeverity.Info, cat, Tr("プロジェクトのパスに空白が含まれています。", "The project path contains spaces."),
                        Tr("一部のツールで問題が出ることがあります。気になる場合は空白のないフォルダへ移してください。", "Some tools require a path without spaces."));
                }
            }

            // VCC 管理か
            var vpmManifest = Path.Combine(projectPath, "Packages", "vpm-manifest.json");
            bool isVcc = File.Exists(vpmManifest);
            report.AddEnv(Tr("VCC 管理", "VCC project"), isVcc ? Tr("はい（vpm-manifest.json あり）", "Yes (vpm-manifest.json found)") : Tr("いいえ", "No"), isVcc ? CheckSeverity.Info : CheckSeverity.Warn);
            if (!isVcc)
            {
                report.Add(CheckSeverity.Warn, cat, Tr("VRChat Creator Companion（VCC）で管理されたプロジェクトではありません。", "No VCC manifest found for this project."),
                    Tr("SDK や関連ツールの更新が難しくなります。VCC にプロジェクトを追加して管理してください。", "Add this project to VCC to manage the SDK and tools."));
            }

            // SDK
            var avatarsSdk = PackageVersions.Get("com.vrchat.avatars");
            var baseSdk = PackageVersions.Get("com.vrchat.base");
            if (avatarsSdk == null)
            {
                report.AddEnv("VRChat SDK (Avatars)", Tr("見つかりません", "Missing"), CheckSeverity.Error);
                report.Add(CheckSeverity.Error, cat, Tr("VRChat Avatars SDK のパッケージ情報が見つかりません。", "VRChat Avatars SDK package information is missing."),
                    Tr("VCC で「VRChat SDK - Avatars」を追加してください。", "Install VRChat SDK - Avatars in VCC."));
            }
            else
            {
                report.AddEnv("VRChat SDK (Avatars)", avatarsSdk + (baseSdk != null && baseSdk != avatarsSdk ? $"（Base {baseSdk}）" : ""), CheckSeverity.Info);
            }

            // 関連ツール（入っていれば表示）
            AddOptional(report, "NDMF", "nadena.dev.ndmf");
            AddOptional(report, "Modular Avatar", "nadena.dev.modular-avatar");
            AddOptional(report, "Avatar Optimizer (AAO)", "com.anatawa12.avatar-optimizer");
            AddOptional(report, "Gesture Manager", "vrchat.blackstartx.gesture-manager");
            AddOptional(report, "Av3Emulator", "lyuma.av3emulator");
            AddOptional(report, "lilToon", "jp.lilxyzw.liltoon");
            AddOptional(report, "Poiyomi Toon", "com.poiyomi.toon");

            // ビルドターゲット
            var target = EditorUserBuildSettings.activeBuildTarget;
            report.AddEnv(Tr("Unity ビルドターゲット", "Unity build target"), target.ToString(), CheckSeverity.Info);
        }

        private static void AddOptional(AvatarCheckReport report, string label, string package)
        {
            var v = PackageVersions.Get(package);
            if (v != null) report.AddEnv(label, v, CheckSeverity.Info);
        }
    }
}

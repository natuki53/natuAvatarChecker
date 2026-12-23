using System;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    public class CheckOptions
    {
        public AvatarPlatform Platform = AvatarPlatform.Auto;
        public GameObject ComparisonAvatar;
        /// <summary>NDMF（Modular Avatar など）を適用した後の状態で数える。</summary>
        public bool ApplyNdmf = true;
        /// <summary>複数のライティング条件で撮影して判定する。</summary>
        public bool CaptureLighting = true;
        /// <summary>シェーダーブロック時の見た目を予測して撮影する。</summary>
        public bool CaptureFallback = true;
        public int CaptureWidth = 384;
        public int CaptureHeight = 576;
        internal WarningSettings Warnings = new WarningSettings();
        /// <summary>進捗の通知（説明, 0〜1）。</summary>
        public Action<string, float> Progress;

        public static CheckOptions Default => new CheckOptions();
    }

    /// <summary>各検査に渡す共通の情報。</summary>
    public class CheckContext
    {
        public AvatarCheckReport Report;
        public AvatarWorkspace Workspace;
        public CheckOptions Options;
        internal readonly AnimationUsage Animations = new AnimationUsage();
        public VRCAvatarDescriptor OriginalDescriptor;
        public VRCAvatarDescriptor CopyDescriptor;

        public GameObject Original => Workspace.Original;
        public GameObject Copy => Workspace.Copy;

        /// <summary>元アバター上のオブジェクトについての指摘。</summary>
        public CheckItem AddOnOriginal(CheckSeverity severity, string category, string message, string hint, Transform target)
        {
            return Report.Add(severity, category, message, hint, AvatarPaths.RelativePath(Original.transform, target));
        }

        /// <summary>コピー（NDMF 適用後）上のオブジェクトについての指摘。元アバターに同じパスがあればそこを指す。</summary>
        public CheckItem AddOnCopy(CheckSeverity severity, string category, string message, string hint, Transform target)
        {
            var path = target != null ? Workspace.MapToOriginal(Workspace.PathInCopy(target)) : null;
            return Report.Add(severity, category, message, hint, path);
        }

        public CheckItem AddAsset(CheckSeverity severity, string category, string message, string hint, UnityEngine.Object asset)
        {
            return Report.Add(severity, category, message, hint, null, asset);
        }

        /// <summary>表示用のパス（ルート名から始まる）。</summary>
        public string Display(Transform copyOrOriginal)
        {
            if (copyOrOriginal == null) return Tr("(なし)", "(None)");
            var root = AvatarPaths.IsUnder(copyOrOriginal, Copy.transform) ? Copy.transform : Original.transform;
            var rel = AvatarPaths.RelativePath(root, copyOrOriginal);
            return string.IsNullOrEmpty(rel) ? Original.name : rel;
        }
    }

    /// <summary>
    /// アップロード前の検査の入口。ウィンドウ・メニュー・バッチのどこから呼んでも同じ検査を行う。
    /// 性能のランク判定・許可コンポーネント・許可シェーダーは VRChat SDK の公式ロジックをそのまま呼ぶ。
    /// 検査は検査専用のプレビューシーンに作ったコピーで行い、ユーザーのシーンやアバターは変更しない。
    /// </summary>
    public static class AvatarChecker
    {
        /// <summary>子オブジェクトを渡されても、Avatar Descriptor のあるルートを返す。</summary>
        public static GameObject FindAvatarRoot(GameObject any)
        {
            if (any == null) return null;
            var d = any.GetComponentInParent<VRCAvatarDescriptor>(true);
            if (d != null) return d.gameObject;
            d = any.GetComponentInChildren<VRCAvatarDescriptor>(true);
            return d != null ? d.gameObject : null;
        }

        /// <summary>プロジェクト内のプレハブを検査する（プレハブ本体は変更しない）。</summary>
        public static AvatarCheckReport CheckAsset(GameObject prefab, string assetPath)
        {
            return Run(prefab, assetPath, CheckOptions.Default);
        }

        /// <summary>シーン上の GameObject、またはプレハブを検査する。</summary>
        public static AvatarCheckReport Check(GameObject root, string target)
        {
            return Run(root, target, CheckOptions.Default);
        }

        public static string DescribeTarget(GameObject avatar)
        {
            var assetPath = AssetDatabase.GetAssetPath(avatar);
            if (!string.IsNullOrEmpty(assetPath)) return assetPath;
            var scenePath = avatar.scene.path;
            return $"{(string.IsNullOrEmpty(scenePath) ? avatar.scene.name : scenePath)} : {avatar.name}";
        }

        public static AvatarCheckReport Run(GameObject avatar, string target, CheckOptions options)
        {
            options = options ?? CheckOptions.Default;
            var root = FindAvatarRoot(avatar) ?? avatar;
            var originalDescriptor = root.GetComponent<VRCAvatarDescriptor>();
            var report = new AvatarCheckReport(
                originalDescriptor != null && !string.IsNullOrWhiteSpace(originalDescriptor.Name) ? originalDescriptor.Name : root.name,
                target ?? DescribeTarget(root));
            report.CheckOptions = $"NDMF={options.ApplyNdmf}, Lighting={options.CaptureLighting}, Fallback={options.CaptureFallback}";
            report.Platform = PlatformDetection.Resolve(root, options.Platform, out var reason);
            if (originalDescriptor) report.SetBundleSize(AvatarBuildSizes.Last(root, report.Platform), options.Warnings);
            report.AddEnv(Tr("検査対象", "Platform"), $"{report.Platform}（{reason}）", CheckSeverity.Info);

            void Step(string label, float t) => options.Progress?.Invoke(label, t);

            Step(Tr("環境を確認しています", "Checking environment"), 0.02f);
            EnvironmentChecks.Run(report);

            if (originalDescriptor == null)
            {
                report.Add(CheckSeverity.Error, CheckCategory.Basic,
                    Tr("VRCAvatarDescriptor が見つからないため、アバターではありません。以降の検査を省略します。", "No VRC Avatar Descriptor found. Remaining checks skipped."),
                    Tr("アバターのルートに VRC Avatar Descriptor を追加してください。", "Add a VRC Avatar Descriptor to the avatar root."), "");
                report.ApplyWarnings(options.Warnings);
                return report;
            }

            Step(Tr("検査用のコピーを作っています", "Preparing a copy"), 0.06f);
            PlatformComparison snapshot = null;
            using (var ws = AvatarWorkspace.Create(root, options.ApplyNdmf))
            {
                report.BuildState = ws.NdmfStatus;
                var ctx = new CheckContext
                {
                    Report = report,
                    Workspace = ws,
                    Options = options,
                    OriginalDescriptor = originalDescriptor,
                    CopyDescriptor = ws.Copy.GetComponent<VRCAvatarDescriptor>(),
                };
                if (ws.NdmfError != null)
                {
                    report.Add(CheckSeverity.Warn, CheckCategory.Environment,
                        Tr($"NDMF（Modular Avatar など）の適用に失敗しました: {ws.NdmfError}", $"NDMF processing failed. {ws.NdmfError}"),
                        Tr("このままではアップロード時にも同じエラーが出る可能性があります。Console のエラーを確認してください。", "Check Console errors before uploading."));
                }

                RunStep(Tr("基本設定", "Basics"), 0.12f, () => BasicChecks.Run(ctx), report, Step);
                RunStep("Expression", 0.18f, () => ExpressionChecks.Run(ctx), report, Step);
                RunStep(Tr("コンポーネント", "Components"), 0.22f, () => ComponentChecks.Run(ctx), report, Step);
                RunStep("Modular Avatar", 0.24f, () => ModularAvatarChecks.Run(ctx), report, Step);
                RunStep(Tr("マテリアル", "Materials"), 0.28f, () => MaterialChecks.Run(ctx), report, Step);
                RunStep(Tr("パフォーマンス", "Performance"), 0.36f, () => PerformanceChecks.Run(ctx), report, Step);
                RunStep(Tr("アニメーター", "Animator"), 0.44f, () => AnimatorChecks.Run(ctx), report, Step);
                RunStep("PhysBone", 0.50f, () => PhysBoneChecks.Run(ctx), report, Step);
                RunStep(Tr("ライティング", "Lighting"), 0.56f, () => LightingChecks.Run(ctx), report, Step);
                RunStep(Tr("セーフティ（シェーダーブロック）", "Safety (blocked shaders)"), 0.82f, () => FallbackChecks.Run(ctx), report, Step);
                if (options.ComparisonAvatar && ws.NdmfError == null)
                    snapshot = new PlatformComparison(ctx.CopyDescriptor);
            }

            if (snapshot != null)
                RunStep(Tr("別プラットフォームと比較", "Compare platforms"), 0.99f,
                    () => snapshot.Compare(root, options, report), report, Step);
            report.ApplyWarnings(options.Warnings);
            Step(Tr("完了", "Done"), 1f);
            return report;
        }

        private static void RunStep(string name, float t, Action action, AvatarCheckReport report, Action<string, float> step)
        {
            step(Tr($"{name}を検査しています", $"Checking {name}"), t);
            try
            {
                action();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                report.Add(CheckSeverity.Warn, CheckCategory.Environment,
                    Tr($"「{name}」の検査中に内部エラーが起きたため、一部を検査できませんでした: {e.Message}", $"An internal error interrupted the {name} check. {e.Message}"),
                    Tr("ツールの不具合の可能性があります。Console の詳細を添えて報告してください。", "Include the Console details when reporting this problem."));
            }
        }
    }
}

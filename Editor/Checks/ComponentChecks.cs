using System.Linq;
using UnityEditor;
using UnityEngine;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>Missing Script と、SDK の許可リスト外のコンポーネント・シェーダーを確認する。</summary>
    public static class ComponentChecks
    {
        private const string Cat = CheckCategory.Component;

        public static void Run(CheckContext ctx)
        {
            // Missing Script は元のアバターで見る（直す場所がそこなので）
            var missing = ctx.Original.GetComponentsInChildren<Transform>(true)
                .Where(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0)
                .ToList();
            foreach (var t in missing.Take(10))
            {
                ctx.AddOnOriginal(CheckSeverity.Error, Cat, Tr($"スクリプトが欠けたコンポーネント（Missing Script）があります: {ctx.Display(t)}", $"Missing script at {ctx.Display(t)}."),
                    Tr("アップロードできません。必要なパッケージを入れ直すか、Inspector で Missing のコンポーネントを削除してください。", "Restore the missing package or remove the broken component in the Inspector."), t);
            }
            if (missing.Count > 10)
            {
                ctx.Report.Add(CheckSeverity.Error, Cat, Tr($"Missing Script はほかに {missing.Count - 10} 箇所あります。", $"{missing.Count - 10} more scripts are missing."),
                    Tr("まとめて消す場合は Hierarchy でアバターを選び、Remove Missing Scripts 系のツールを使ってください。", "Use a missing script removal tool on the avatar to review them together."), "");
            }

            // 許可リストは SDK の公式リストをそのまま使う（NDMF 適用後のコピーで判定）
            foreach (var c in VRC.SDK3.Validation.AvatarValidation.FindIllegalComponents(ctx.Copy).Distinct())
            {
                if (c == null) continue;
                ctx.AddOnCopy(CheckSeverity.Error, Cat,
                    Tr($"アップロードできないコンポーネントがあります: {c.GetType().Name}（{ctx.Display(c.transform)}）", $"Unsupported component {c.GetType().Name} on {ctx.Display(c.transform)}."),
                    Tr("VRChat ではこのコンポーネントを使えません。削除するか、EditorOnly タグのオブジェクトに移してください。", "Remove this component or move it to an EditorOnly object."), c.transform);
            }

            if (ctx.Report.Platform != AvatarPlatform.Quest) return;
            var illegalShaders = VRC.SDK3.Validation.AvatarValidation.FindIllegalShaders(ctx.Copy)
                .Where(s => s != null).Select(s => s.name).Distinct().ToList();
            if (illegalShaders.Count > 0)
            {
                ctx.Report.Add(CheckSeverity.Info, Cat,
                    Tr("SDK の許可リスト外のシェーダーを使っています: ", "Shaders outside the SDK allowlist — ") + AvatarPaths.Summarize(illegalShaders, 4),
                    Tr("許可リストは主に Quest 向けです。Quest 版を作るときは VRChat/Mobile 系のシェーダーに置き換えてください。", "Use VRChat/Mobile shaders for the Quest version."));
            }
        }
    }
}

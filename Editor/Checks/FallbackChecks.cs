using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>
    /// シェーダーがブロックされたとき（Safety 設定で非表示・フォールバックになったとき）の見た目を予測する。
    /// 予測はマテリアル単位で一覧にし、コピーのマテリアルを置き換えて撮影する。
    /// </summary>
    public static class FallbackChecks
    {
        private const string Cat = CheckCategory.Fallback;

        public static void Run(CheckContext ctx)
        {
            var renderers = ctx.Copy.GetComponentsInChildren<Renderer>(true)
                .Where(r => r is SkinnedMeshRenderer || r is MeshRenderer)
                .ToList();

            var predictions = new Dictionary<Material, FallbackPrediction>();
            var firstUser = new Dictionary<Material, Renderer>();
            foreach (var r in renderers)
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || predictions.ContainsKey(m)) continue;
                    predictions[m] = FallbackPredictor.Predict(m);
                    firstUser[m] = r;
                }
            }

            foreach (var kv in predictions.OrderBy(kv => kv.Value.Outcome == FallbackOutcome.Unchanged).ThenBy(kv => kv.Key.name))
            {
                var m = kv.Key;
                var p = kv.Value;
                var path = ctx.Workspace.MapToOriginal(ctx.Workspace.PathInCopy(firstUser[m].transform));
                var severity = p.Outcome == FallbackOutcome.Standard ? CheckSeverity.Warn :
                    p.Outcome == FallbackOutcome.Hidden ? CheckSeverity.Info : CheckSeverity.Info;
                ctx.Report.Fallback.Add(new FallbackRow
                {
                    material = m.name,
                    shader = m.shader != null ? m.shader.name : Tr("(なし)", "(None)"),
                    fallbackTag = string.IsNullOrEmpty(p.Tag) ? "-" : p.Tag,
                    predicted = p.Predicted,
                    outcome = OutcomeLabel(p.Outcome),
                    severity = severity.ToString(),
                    objectPath = path,
                    materialRef = m,
                });
            }

            var toStandard = predictions.Where(kv => kv.Value.Outcome == FallbackOutcome.Standard).Select(kv => kv.Key).ToList();
            var hidden = predictions.Where(kv => kv.Value.Outcome == FallbackOutcome.Hidden).Select(kv => kv.Key).ToList();
            var noMainTex = predictions
                .Where(kv => kv.Value.Outcome != FallbackOutcome.Hidden && kv.Value.Outcome != FallbackOutcome.Unchanged)
                .Where(kv => !kv.Key.HasProperty("_MainTex") || kv.Key.GetTexture("_MainTex") == null)
                .Where(kv => kv.Key.GetTexturePropertyNames().Any(n => kv.Key.GetTexture(n) != null))
                .Select(kv => kv.Key).ToList();

            if (toStandard.Count > 0)
            {
                ctx.AddAsset(CheckSeverity.Warn, Cat,
                    Tr($"シェーダーがブロックされると Standard になるマテリアルが {toStandard.Count} 個あります: {AvatarPaths.Summarize(toStandard.Select(m => m.name), 4)}", $"{toStandard.Count} materials fall back to Standard, including {AvatarPaths.Summarize(toStandard.Select(m => m.name), 4)}."),
                    Tr("テカリや暗さで見た目が大きく変わります。シェーダーの設定で VRCFallback（Toon など）を指定してください（lilToon・Poiyomi はマテリアルの設定から選べます）。", "Set VRCFallback to Toon or a similar option if the result is too shiny or dark."),
                    OriginalMaterial(ctx, toStandard[0]));
            }
            if (hidden.Count > 0)
            {
                ctx.AddAsset(CheckSeverity.Info, Cat,
                    Tr($"シェーダーがブロックされると消えるマテリアルが {hidden.Count} 個あります: {AvatarPaths.Summarize(hidden.Select(m => m.name), 4)}", $"{hidden.Count} materials disappear when shaders are blocked, including {AvatarPaths.Summarize(hidden.Select(m => m.name), 4)}."),
                    Tr("エフェクト用なら問題ありません。体や服に使っている場合は VRCFallback を Toon などにしてください。", "For body or clothing, check the VRCFallback setting. This may be intentional for effects."),
                    OriginalMaterial(ctx, hidden[0]));
            }
            if (noMainTex.Count > 0)
            {
                ctx.AddAsset(CheckSeverity.Info, Cat,
                    Tr($"フォールバック時の色の元になる _MainTex が空のマテリアルがあります: {AvatarPaths.Summarize(noMainTex.Select(m => m.name), 4)}", $"Missing fallback texture (_MainTex) on {AvatarPaths.Summarize(noMainTex.Select(m => m.name), 4)}."),
                    Tr("フォールバック時は _MainTex と _Color だけが引き継がれるため、単色になります。メインテクスチャを _MainTex に入れてください。", "Assign the main texture to _MainTex to avoid solid colors."),
                    OriginalMaterial(ctx, noMainTex[0]));
            }

            ctx.Report.AddMetric(Tr("セーフティ（フォールバック）", "Safety (fallback)"),
                Tr($"簡易表示 {predictions.Count(kv => kv.Value.Outcome == FallbackOutcome.Simplified)} / Standard {toStandard.Count} / 消える {hidden.Count} / 変化なし {predictions.Count(kv => kv.Value.Outcome == FallbackOutcome.Unchanged)}", $"Simplified {predictions.Count(kv => kv.Value.Outcome == FallbackOutcome.Simplified)} / Standard {toStandard.Count} / Hidden {hidden.Count} / Unchanged {predictions.Count(kv => kv.Value.Outcome == FallbackOutcome.Unchanged)}"));

            if (ctx.Options.CaptureFallback && CaptureRenderer.IsAvailable)
            {
                Capture(ctx, renderers, predictions);
            }
        }

        public static string OutcomeLabel(FallbackOutcome o)
        {
            switch (o)
            {
                case FallbackOutcome.Hidden: return Tr("消える", "Hidden");
                case FallbackOutcome.Standard: return "Standard";
                case FallbackOutcome.Unchanged: return Tr("変化なし", "Unchanged");
                default: return Tr("簡易表示", "Simplified");
            }
        }

        // Preserve the standard capture ID for existing reports.
        internal static string CaptureId(string preset) => preset == "standard" ? "fallback" : "fallback_" + preset;

        private static void Capture(CheckContext ctx, List<Renderer> renderers, Dictionary<Material, FallbackPrediction> predictions)
        {
            var bounds = CaptureRenderer.AvatarBounds(ctx.Copy);
            var hiddenMat = ctx.Workspace.Own(FallbackPredictor.CreateHiddenMaterial());
            var replacements = new Dictionary<Material, Material>();
            foreach (var kv in predictions)
            {
                replacements[kv.Key] = kv.Value.Outcome == FallbackOutcome.Hidden
                    ? hiddenMat
                    : kv.Value.Outcome == FallbackOutcome.Unchanged
                        ? kv.Key
                        : ctx.Workspace.Own(FallbackPredictor.CreatePreviewMaterial(kv.Key, kv.Value));
            }

            // コピーのマテリアルだけを差し替えて撮影し、元に戻す
            var saved = renderers.ToDictionary(r => r, r => r.sharedMaterials);
            try
            {
                foreach (var r in renderers)
                {
                    r.sharedMaterials = r.sharedMaterials.Select(m => m != null && replacements.TryGetValue(m, out var x) ? x : m).ToArray();
                }
                for (int i = 0; i < LightingPresets.All.Length; i++)
                {
                    var preset = LightingPresets.All[i];
                    ctx.Options.Progress?.Invoke(Tr($"セーフティを撮影しています（{preset.DisplayLabel}）", $"Capturing Safety ({preset.DisplayLabel})"), 0.82f + 0.17f * i / LightingPresets.All.Length);
                    var result = CaptureRenderer.Render(ctx.Workspace, preset, bounds,
                        ctx.Options.CaptureWidth, ctx.Options.CaptureHeight);
                    ctx.Report.Captures.Add(new CaptureInfo
                    {
                        id = CaptureId(preset.Id),
                        group = "fallback",
                        label = preset.DisplayLabel,
                        description = Tr("シェーダーブロック時の予測", "Shader fallback preview"),
                        fileName = $"fallback_{preset.Id}.png",
                        whiteRatio = result.WhiteRatio,
                        blackRatio = result.BlackRatio,
                        meanLuminance = result.MeanLuminance,
                        verdict = Tr($"写っている面積 {result.Coverage * 100f:0.0}%", $"Coverage {result.Coverage * 100f:0.0}"),
                        severity = CheckSeverity.Info.ToString(),
                        texture = result.Image,
                    });
                }
            }
            finally
            {
                foreach (var kv in saved) kv.Key.sharedMaterials = kv.Value;
            }
        }

        /// <summary>NDMF が複製したマテリアルでなく、プロジェクト内の元のマテリアルを指す（名前で探す）。</summary>
        private static Object OriginalMaterial(CheckContext ctx, Material m)
        {
            if (UnityEditor.AssetDatabase.Contains(m)) return m;
            var cleanName = m.name.Replace("(Clone)", "").Trim();
            foreach (var r in ctx.Original.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var om in r.sharedMaterials)
                {
                    if (om != null && om.name == cleanName) return om;
                }
            }
            return m;
        }
    }
}

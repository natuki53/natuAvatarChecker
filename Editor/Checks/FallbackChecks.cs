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
                .Where(r => (r is SkinnedMeshRenderer || r is MeshRenderer) && !AvatarPaths.EditorOnly(r.transform))
                .ToList();

            var predictions = new Dictionary<Material, FallbackPrediction>();
            var firstUser = new Dictionary<Material, Renderer>();
            var visible = new HashSet<Material>();
            foreach (var r in renderers)
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    if (r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff) visible.Add(m);
                    if (predictions.ContainsKey(m)) continue;
                    predictions[m] = FallbackPredictor.Predict(m);
                    firstUser[m] = r;
                }
            }

            foreach (var kv in predictions.OrderBy(kv => kv.Value.Outcome == FallbackOutcome.Unchanged).ThenBy(kv => kv.Key.name))
            {
                var m = kv.Key;
                var p = kv.Value;
                var path = ctx.Workspace.MapToOriginal(ctx.Workspace.PathInCopy(firstUser[m].transform));
                var severity = visible.Contains(m) ? CheckSettings(ctx, m, p) : CheckSeverity.Info;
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
            if (hidden.Count > 0)
            {
                ctx.AddAsset(CheckSeverity.Info, Cat,
                    Tr($"シェーダーがブロックされると消えるマテリアルが {hidden.Count} 個あります: {AvatarPaths.Summarize(hidden.Select(m => m.name), 4)}", $"{hidden.Count} materials disappear when shaders are blocked, including {AvatarPaths.Summarize(hidden.Select(m => m.name), 4)}."),
                    Tr("エフェクト用なら問題ありません。体や服に使っている場合は VRCFallback を Toon などにしてください。", "For body or clothing, check the VRCFallback setting. This may be intentional for effects."),
                    OriginalMaterial(ctx, hidden[0]));
            }

            ctx.Report.AddMetric(Tr("セーフティ（フォールバック）", "Safety (fallback)"),
                Tr($"簡易表示 {predictions.Count(kv => kv.Value.Outcome == FallbackOutcome.Simplified)} / Standard {toStandard.Count} / 消える {hidden.Count} / 変化なし {predictions.Count(kv => kv.Value.Outcome == FallbackOutcome.Unchanged)}", $"Simplified {predictions.Count(kv => kv.Value.Outcome == FallbackOutcome.Simplified)} / Standard {toStandard.Count} / Hidden {hidden.Count} / Unchanged {predictions.Count(kv => kv.Value.Outcome == FallbackOutcome.Unchanged)}"));

            if (ctx.Options.CaptureFallback && CaptureRenderer.IsAvailable)
            {
                Capture(ctx, renderers, predictions);
            }
        }

        // Check the default material settings without relying on the lighting or rendered pixels.
        private static CheckSeverity CheckSettings(CheckContext ctx, Material m, FallbackPrediction p)
        {
            if (p.Outcome == FallbackOutcome.Hidden || p.Outcome == FallbackOutcome.Unchanged)
                return CheckSeverity.Info;

            bool invalidTag = p.Outcome == FallbackOutcome.Standard && !string.IsNullOrEmpty(p.Tag) && p.Tag != "Standard";
            if (invalidTag)
                ctx.AddAsset(CheckSeverity.Warn, Cat,
                    Tr($"「{m.name}」の VRCFallback「{p.Tag}」を認識できないため、Standard への置き換えを予測しています。",
                        $"{m.name} has an unrecognized VRCFallback tag ({p.Tag}). The predicted fallback is Standard."),
                    Tr("シェーダーの VRCFallback の指定を確認してください。", "Check the VRCFallback tag in the shader settings."), OriginalMaterial(ctx, m));

            var severity = invalidTag ? CheckSeverity.Warn : CheckSeverity.Info;
            if (!m.shader || !m.shader.name.Contains("lilToon") || !m.HasProperty("_MainTexHSVG") ||
                !m.HasProperty("_MainTex")) return severity;

            var corrections = new List<string>();
            var hsvg = m.GetVector("_MainTexHSVG");
            if (!Mathf.Approximately(Mathf.DeltaAngle(0, hsvg.x * 360), 0)) corrections.Add(Tr("色相", "hue"));
            if (!Mathf.Approximately(hsvg.y, 1)) corrections.Add(Tr("彩度", "saturation"));
            if (!Mathf.Approximately(hsvg.z, 1)) corrections.Add(Tr("明度", "value"));
            if (!Mathf.Approximately(hsvg.w, 1)) corrections.Add(Tr("ガンマ", "gamma"));
            if (m.HasProperty("_MainGradationStrength") && m.GetFloat("_MainGradationStrength") > 0 &&
                m.HasProperty("_MainGradationTex") && m.GetTexture("_MainGradationTex"))
                corrections.Add(Tr("グラデーションマップ", "gradation map"));

            var main = m.GetTexture("_MainTex");
            if (main is Texture2D && corrections.Count > 0)
            {
                severity = CheckSeverity.Warn;
                var names = string.Join(Tr("・", ", "), corrections);
                ctx.AddAsset(severity, Cat,
                    Tr($"「{m.name}」の{names}は lilToon で補正しています。シェーダーブロック時は {p.Predicted} に置き換わり、この補正が外れます。",
                        $"{m.name} uses lilToon color correction ({names}). The {p.Predicted} fallback omits this correction."),
                    Tr("補正後の色を残すには、マテリアルを複製し、メインカラーの「焼き込み」で別名保存してください。出力した画像が _MainTex に入り、補正が初期値に戻ったことを確認してください。",
                        "To keep this color, duplicate the material and bake Main Color to a new file. Verify _MainTex uses the result and the correction is reset."),
                    OriginalMaterial(ctx, m));
            }

            // A separate decorative layer is intentional in many outfits. Only warn when
            // the layer supplies a texture but the fallback has no base texture at all.
            foreach (string layer in new[] { "2nd", "3rd" })
            {
                string tex = "_Main" + layer + "Tex";
                bool Enabled(string key) => m.HasProperty(key) && m.GetFloat(key) > 0;
                if (!Enabled("_UseMain" + layer + "Tex") || !m.HasProperty(tex) ||
                    Enabled(tex + "IsDecal") || Enabled(tex + "_UVMode") ||
                    (m.HasProperty("_Color" + layer) && m.GetColor("_Color" + layer).a <= 0) ||
                    (m.HasProperty(tex + "_ScrollRotate") && m.GetVector(tex + "_ScrollRotate") != Vector4.zero)) continue;
                var texture = m.GetTexture(tex);
                string mask = "_Main" + layer + "BlendMask";
                if (texture != null && !(texture is Texture2D)) continue;
                if (!texture && !(m.HasProperty(mask) && m.GetTexture(mask) is Texture2D)) continue;
                bool missing = texture && !main;
                if (missing) severity = CheckSeverity.Warn;
                string source = texture ? tex : mask;
                ctx.AddAsset(missing ? CheckSeverity.Warn : CheckSeverity.Info, Cat,
                    Tr($"「{m.name}」のメインカラー {layer}（{source}）は {p.Predicted} で合成されません。" + (missing ? "代わりに使う _MainTex が空です。" : ""),
                        $"{m.name} uses Main Color {layer} ({source}), which {p.Predicted} does not composite." + (missing ? " The fallback _MainTex is empty." : "")),
                    Tr("常に表示したい柄や色なら、複製したマテリアルでこのレイヤーをメインテクスチャに焼き込んでください。切り替え用のレイヤーならそのままで構いません。",
                        "For a permanent design, bake this layer into the main texture on a duplicate material. Leave switchable layers separate."),
                    OriginalMaterial(ctx, m));
            }
            return severity;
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
            var bounds = CaptureRenderer.PrepareCapture(ctx.Workspace);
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
                        ctx.Options.CaptureWidth, ctx.Options.CaptureHeight, checkDetail: false);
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
                if (AvatarPaths.EditorOnly(r.transform)) continue;
                foreach (var om in r.sharedMaterials)
                {
                    if (om != null && om.name == cleanName) return om;
                }
            }
            return m;
        }
    }
}

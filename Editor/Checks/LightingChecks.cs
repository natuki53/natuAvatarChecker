using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>
    /// ライティングまわりを確認する。
    /// ・MA Mesh Settings などの処理後に Anchor Override を確認する
    /// ・複数のライト条件で撮影し、白飛び・黒つぶれ・暗所での光りすぎを判定する（NDMF 適用後のコピーを撮る）
    /// </summary>
    public static class LightingChecks
    {
        private const string Cat = CheckCategory.Lighting;

        public static void Run(CheckContext ctx)
        {
            CheckAnchorOverride(ctx);
            if (!ctx.Options.CaptureLighting) return;
            if (!CaptureRenderer.IsAvailable)
            {
                ctx.Report.Add(CheckSeverity.Info, Cat, Tr("グラフィックスなし（-nographics）で実行しているため、ライティングの撮影を省略しました。", "Lighting capture skipped in -nographics mode."),
                    Tr("撮影するには -nographics を付けずに実行してください。", "Run Unity without -nographics to capture images."));
                return;
            }
            CaptureAll(ctx);
        }

        private static void CheckAnchorOverride(CheckContext ctx)
        {
            var renderers = ctx.Copy.GetComponentsInChildren<Renderer>(true)
                .Where(r => r is SkinnedMeshRenderer || r is MeshRenderer)
                .Where(r => !AvatarPaths.EditorOnly(r.transform))
                .ToList();

            // Different materials may deliberately use different lighting. List settings only.
            var materials = renderers.SelectMany(r => r.sharedMaterials).Where(m => m && m.shader &&
                m.shader.name.Contains("lilToon") && m.HasProperty("_LightMinLimit") && m.HasProperty("_LightMaxLimit")).Distinct();
            foreach (var m in materials.OrderBy(m => m.name))
            {
                string Value(string key) => m.HasProperty(key) ? m.GetFloat(key).ToString("0.###") : "—";
                ctx.Report.AddMetric("lilToon / " + m.name,
                    $"Min {Value("_LightMinLimit")}   Max {Value("_LightMaxLimit")}   As Unlit {Value("_AsUnlit")}   Shadow {Value("_UseShadow")}");
            }
            if (renderers.Count <= 1) return;
            var groups = renderers.Where(r => r.lightProbeUsage != LightProbeUsage.Off).GroupBy(r => r.probeAnchor).ToList();
            string Name(Transform t) => t == null ? Tr("未設定", "None") :
                t == ctx.Copy.transform ? ctx.Copy.name : ctx.Display(t);
            ctx.Report.AddMetric("Anchor Override", string.Join(" / ", groups.Select(g => $"{Name(g.Key)} ×{g.Count()}")));

            if (groups.Count > 1)
            {
                var majority = groups.OrderByDescending(g => g.Count()).First();
                var odd = groups.Where(g => g != majority).SelectMany(g => g).ToList();
                foreach (var group in groups.Where(g => g != majority))
                    ctx.Report.AddMetric("Anchor Override / " + Name(group.Key),
                        string.Join(", ", group.Select(r => ctx.Display(r.transform))));
                ctx.AddOnCopy(CheckSeverity.Warn, Cat,
                    Tr($"Anchor Override がメッシュによって違います（多いのは「{Name(majority.Key)}」、違うものが {odd.Count} 個: {AvatarPaths.Summarize(odd.Select(r => r.name), 4)}）。", $"Anchor Override differs from {Name(majority.Key)} on {odd.Count} meshes including {AvatarPaths.Summarize(odd.Select(r => r.name), 4)}."),
                    Tr("意図しない明るさの差がある場合は、MA Mesh Settings や Renderer の Anchor Override を確認してください。", "For unintended lighting seams, check MA Mesh Settings and the renderer probe anchors."),
                    odd[0].transform);
            }
            else if (groups.Count == 1 && groups[0].Count() > 1 && groups[0].Key == null)
            {
                ctx.AddOnCopy(CheckSeverity.Info, Cat, Tr("どのメッシュにも Anchor Override が設定されていません。", "No meshes have an Anchor Override."),
                    Tr("ワールドのライトプローブによっては、メッシュごとに明るさがずれます。全メッシュに同じボーン（Chest や Hips など）を指定すると安定します。", "Set the same anchor on all meshes to sample light probes consistently."),
                    groups[0].First().transform);
            }

            var probesOff = renderers.Where(r => r.lightProbeUsage == LightProbeUsage.Off).ToList();
            if (probesOff.Count > 0)
            {
                ctx.AddOnCopy(CheckSeverity.Warn, Cat,
                    Tr($"Light Probes がオフのメッシュがあります: {AvatarPaths.Summarize(probesOff.Select(r => r.name), 4)}", $"Light probes are off on {AvatarPaths.Summarize(probesOff.Select(r => r.name), 4)}."),
                    Tr("ワールドの明るさを受け取れず、そのメッシュだけ明るさが浮きます。Light Probes を Blend Probes にしてください。", "Choose Blend Probes to match the lighting of nearby meshes."),
                    probesOff[0].transform);
            }
        }

        private static void CaptureAll(CheckContext ctx)
        {
            var bounds = CaptureRenderer.PrepareCapture(ctx.Workspace);
            var results = new Dictionary<string, CaptureResult>();
            int w = ctx.Options.CaptureWidth, h = ctx.Options.CaptureHeight;

            for (int i = 0; i < LightingPresets.All.Length; i++)
            {
                var preset = LightingPresets.All[i];
                ctx.Options.Progress?.Invoke(Tr($"ライティングを撮影しています（{preset.DisplayLabel}）", $"Capturing lighting ({preset.DisplayLabel})"), 0.56f + 0.24f * i / LightingPresets.All.Length);
                results[preset.Id] = CaptureRenderer.Render(ctx.Workspace, preset, bounds, w, h);
            }

            var standard = results["standard"];
            if (standard.Coverage < 0.002f)
            {
                ctx.Report.Add(CheckSeverity.Warn, Cat, Tr("撮影した画像にアバターが写っていません。", "The avatar is missing from the capture."),
                    Tr("メッシュが非表示になっているか、範囲（Bounds）が大きく外れています。表示状態を確認してください。", "Check mesh visibility and bounds."));
            }

            foreach (var preset in LightingPresets.All)
            {
                var r = results[preset.Id];
                var (verdict, severity) = Judge(ctx, preset, r, standard);
                ctx.Report.Captures.Add(new CaptureInfo
                {
                    id = preset.Id,
                    group = "lighting",
                    label = preset.DisplayLabel,
                    description = preset.Description,
                    fileName = $"lighting_{preset.Id}.png",
                    whiteRatio = r.WhiteRatio,
                    blackRatio = r.BlackRatio,
                    meanLuminance = r.MeanLuminance,
                    verdict = verdict,
                    severity = severity.ToString(),
                    texture = r.Image,
                    detailChecked = preset.Id != "nolight" && r.Coverage >= 0.002f,
                    detailTexture = r.DetailImage,
                    detailFileName = r.DetailImage ? $"lighting_{preset.Id}_detail.png" : null,
                });
            }
        }

        internal static string Pct(float v) => v > 0 && v < 0.001f ? "<0.1%" : $"{v * 100f:0.#}%";

        /// <summary>条件ごとの判定。暗所の光りすぎは標準との比で見る（シェーダーの明るさの差に強くするため）。</summary>
        internal static (string, CheckSeverity) Judge(CheckContext ctx, LightingPreset p, CaptureResult r, CaptureResult std)
        {
            if (r.Coverage < 0.002f) return (Tr("アバターが写っていません", "Avatar missing"), CheckSeverity.Info);
            float ratio = std.MeanLuminance > 0.001f ? r.MeanLuminance / std.MeanLuminance : 0f;

            // Compare percentages without treating rounding at the exact limit as a warning.
            bool Exceeds(float fraction, int limit) => fraction * 100f > limit && !Mathf.Approximately(fraction * 100f, limit);
            bool white = p.Id == "standard" && Exceeds(r.WhiteRatio, ctx.Options.Warnings.standardWhite) ||
                         p.Id == "bright" && Exceeds(r.WhiteRatio, ctx.Options.Warnings.brightWhite);
            bool black = p.Id == "standard" && Exceeds(r.BlackRatio, ctx.Options.Warnings.standardBlack) ||
                         p.Id == "dark" && Exceeds(r.BlackRatio, ctx.Options.Warnings.darkBlack);
            var warnings = new List<string>();
            if (white)
            {
                warnings.Add(Tr("白飛び", "Clipped highlights"));
                ctx.Report.Add(CheckSeverity.Warn, Cat,
                    Tr($"「{p.DisplayLabel}」で白飛びの可能性があります。光量を下げると {Pct(r.WhiteRatio)} の範囲で模様や陰影が戻ります。",
                        $"Possible highlight clipping under {p.DisplayLabel}. Lower light restores detail on {Pct(r.WhiteRatio)} of the avatar."),
                    Tr("ライティングの赤い範囲を確認し、意図しない場合は明るさの上限や発光を見直してください。",
                        "Check the red areas in Lighting. Review maximum brightness and emission if unintended."));
            }
            if (black)
            {
                warnings.Add(Tr("黒つぶれ", "Crushed shadows"));
                ctx.Report.Add(CheckSeverity.Warn, Cat,
                    Tr($"「{p.DisplayLabel}」で黒つぶれの可能性があります。光量を上げると {Pct(r.BlackRatio)} の範囲で模様や陰影が戻ります。",
                        $"Possible shadow clipping under {p.DisplayLabel}. Higher light restores detail on {Pct(r.BlackRatio)} of the avatar."),
                    Tr("ライティングの水色の範囲を確認し、意図しない場合は影色や明るさの下限を見直してください。",
                        "Check the cyan areas in Lighting. Review shadow color and minimum brightness if unintended."));
            }
            if (p.Id == "dark" && r.MeanLuminance > 0.25f && ratio > ctx.Options.Warnings.darkRatio / 100f)
            {
                warnings.Add(Tr("暗所で光りすぎ", "Bright in dark"));
                ctx.Report.Add(CheckSeverity.Warn, Cat, Tr($"暗い場所でも標準の {Pct(ratio)} の明るさがあり、光って見えます。", $"The avatar retains {Pct(ratio)} of standard brightness in the dark."),
                    Tr("発光（Emission）や明るさの下限を確認してください。", "Check emission and minimum brightness."));
            }
            if (warnings.Count > 0) return (string.Join(" / ", warnings), CheckSeverity.Warn);

            switch (p.Id)
            {
                case "standard":
                case "bright":
                    return (Tr("警告なし", "No warnings"), CheckSeverity.Info);

                case "dark":
                    return (Tr($"標準比 {Pct(ratio)}", $"{Pct(ratio)} of standard"), CheckSeverity.Info);

                case "nolight":
                    if (r.MeanLuminance < 0.02f)
                        return Issue(ctx, CheckSeverity.Info, Tr("ライトのないワールドで真っ黒になります。", "The avatar is black with all lights off."),
                            Tr("ライトのないワールドでは見えなくなります。シェーダーに明るさの下限があれば少し上げてください。", "Raise the minimum brightness if the shader supports it."), Tr("真っ黒", "Black"));
                    if (ratio > 0.7f && r.MeanLuminance > 0.3f)
                        return Issue(ctx, CheckSeverity.Info, Tr($"ライトのないワールドでも標準の {Pct(ratio)} の明るさで表示されます。", $"The avatar retains {Pct(ratio)} of standard brightness with no lights."),
                            Tr("暗いワールドで周りから浮いて見えることがあります。意図したものか確認してください。", "Check if this is intentional in dark worlds."), Tr("明るいまま", "Stays bright"));
                    return (Tr($"標準比 {Pct(ratio)}", $"{Pct(ratio)} of standard"), CheckSeverity.Info);

                case "backlight":
                    if (r.BlackRatio > 0.5f)
                        return Issue(ctx, CheckSeverity.Info, Tr($"逆光で正面の {Pct(r.BlackRatio)} が黒くつぶれます。", $"Backlighting crushes {Pct(r.BlackRatio)} of the shadows."),
                            Tr("リムライトや環境光の影響を強めると、逆光でも顔が見えやすくなります。", "Try more rim light or ambient light to keep the face visible."), Tr("黒つぶれあり", "Crushed shadows"));
                    return (Tr("警告なし", "No warnings"), CheckSeverity.Info);

                case "shadow":
                    if (ratio < 0.25f)
                        return Issue(ctx, CheckSeverity.Info, Tr($"影の中で標準の {Pct(ratio)} まで暗くなります。", $"Brightness falls to {Pct(ratio)} of standard in shadow."),
                            Tr("影色や環境光の受け方を見直すと、日陰でも見えやすくなります。", "Check the shadow color and ambient light response."), Tr("暗くなりすぎ", "Too dark"));
                    return (Tr($"標準比 {Pct(ratio)}", $"{Pct(ratio)} of standard"), CheckSeverity.Info);

                default:
                    if (r.WhiteRatio > 0.25f)
                        return Issue(ctx, CheckSeverity.Info, Tr($"「{p.DisplayLabel}」で {Pct(r.WhiteRatio)} が白飛びします。", $"{p.DisplayLabel} clips {Pct(r.WhiteRatio)} of highlights."),
                            Tr("色付きの強い光に弱い設定です。明るさの上限を設定してください。", "Set a brightness limit for strong colored lights."), Tr("白飛びあり", "Clipped highlights"));
                    return (Tr("警告なし", "No warnings"), CheckSeverity.Info);
            }
        }

        private static (string, CheckSeverity) Issue(CheckContext ctx, CheckSeverity s, string message, string hint, string shortVerdict)
        {
            ctx.Report.Add(s, Cat, message, hint);
            return (shortVerdict, s);
        }
    }
}

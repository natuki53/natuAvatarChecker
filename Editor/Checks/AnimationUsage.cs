using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using static VrcAvatarChecker.CheckerPreferences;
using Layer = VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.AnimLayerType;

namespace VrcAvatarChecker
{
    // Index effective clips once per check. The same bindings are used for path,
    // constraint, mask and PhysBone checks, including object-reference curves.
    internal sealed class AnimationUsage
    {
        private readonly Dictionary<AnimationClip, EditorCurveBinding[]> bindings = new();
        internal readonly HashSet<Transform> AnimatedBones = new();
        private readonly HashSet<string> gesturePaths = new();
        private readonly List<AvatarMask> fxMasks = new();
        private readonly Dictionary<string, HashSet<string>> broken = new();
        private readonly HashSet<string> constraints = new();
        private readonly Dictionary<string, List<string>> tracking = new();
        private readonly HashSet<string> drivers = new();
        private const string Cat = CheckCategory.Animator;

        internal void AddFxMask(AvatarMask mask) => fxMasks.Add(mask);

        internal void Behaviour(CheckContext ctx, StateMachineBehaviour behaviour, string state)
        {
            if (behaviour is VRCAnimatorTrackingControl tc)
            {
                void Track(string part, string mode)
                {
                    if (mode == "NoChange") return;
                    string key = part + " / " + mode;
                    if (!tracking.TryGetValue(key, out var list)) tracking[key] = list = new List<string>();
                    list.Add(state);
                }
                Track("Eyes", tc.trackingEyes.ToString());
                Track("Mouth", tc.trackingMouth.ToString());
            }
            if (!(behaviour is VRCAvatarParameterDriver driver) || driver.parameters == null) return;
            var d = ctx.CopyDescriptor;
            foreach (var p in driver.parameters)
            {
                if (p == null || string.IsNullOrEmpty(p.name)) continue;
                var operation = p.type.ToString();
                if (operation != "Add" && operation != "Random") continue;
                var target = d.customExpressions && d.expressionParameters ? d.expressionParameters.FindParameter(p.name) : null;
                ctx.Report.AddMetric($"{state} / {operation} {p.name}",
                    $"Local Only {(driver.localOnly ? "ON" : "OFF")}   Synced {(target?.networkSynced == true ? "ON" : "OFF")}");
                if (!driver.localOnly && target?.networkSynced == true) drivers.Add($"{state} / {operation} {p.name}");
            }
        }

        internal void Motion(CheckContext ctx, Layer layer, AvatarMask mask, string state, Motion motion,
            Dictionary<AnimationClip, AnimationClip> overrides)
        {
            if (motion is BlendTree tree)
            {
                foreach (var child in tree.children) Motion(ctx, layer, mask, state, child.motion, overrides);
                return;
            }
            if (!(motion is AnimationClip clip)) return;
            if (overrides.TryGetValue(clip, out var replacement) && replacement) clip = replacement;
            if (!bindings.TryGetValue(clip, out var curves))
                bindings[clip] = curves = AnimationUtility.GetCurveBindings(clip)
                    .Concat(AnimationUtility.GetObjectReferenceCurveBindings(clip)).ToArray();
            foreach (var b in curves)
            {
                if (b.type == null || b.type == typeof(Animator)) continue;
                var path = b.path;
                // These bindings are markers, intentionally pointing at no scene object.
                if (path == "__vrc_internal_empty" || path == "__MA/ShapeChanger/PrepassPlaceholder" ||
                    string.Equals(path, "dummy", System.StringComparison.OrdinalIgnoreCase)) continue;
                var target = string.IsNullOrEmpty(path) ? ctx.Copy.transform : ctx.Copy.transform.Find(path);
                if (target && AvatarPaths.EditorOnly(target)) continue;
                var key = $"{state} / {clip.name} → {path}";
                if (!target || (b.type != typeof(GameObject) && typeof(Component).IsAssignableFrom(b.type) && !target.GetComponent(b.type)))
                {
                    Missing($"{path} ({b.type.Name})", state, clip);
                    continue;
                }
                if (b.type == typeof(SkinnedMeshRenderer) && b.propertyName.StartsWith("blendShape."))
                {
                    var mesh = target.GetComponent<SkinnedMeshRenderer>().sharedMesh;
                    if (mesh && mesh.GetBlendShapeIndex(b.propertyName.Substring("blendShape.".Length)) < 0)
                        Missing($"{path} / {b.propertyName}", state, clip);
                }
                if (b.type == typeof(Transform) && !string.IsNullOrEmpty(path) && Allows(mask, path))
                {
                    AnimatedBones.Add(target);
                    if (layer == Layer.Gesture) gesturePaths.Add(path);
                }
                if (b.isPPtrCurve && b.type.Name.EndsWith("Constraint") &&
                    b.propertyName.EndsWith("Transform", System.StringComparison.OrdinalIgnoreCase))
                    constraints.Add(key + " / " + b.propertyName);
            }
        }

        private void Missing(string target, string state, AnimationClip clip)
        {
            if (!broken.TryGetValue(target, out var uses)) broken[target] = uses = new HashSet<string>();
            uses.Add($"{state} / {clip.name}");
        }

        internal static bool Allows(AvatarMask mask, string path)
        {
            if (!mask || mask.transformCount == 0) return true;
            for (string candidate = path; ; )
            {
                for (int i = 0; i < mask.transformCount; i++)
                    if (mask.GetTransformPath(i) == candidate) return mask.GetTransformActive(i);
                if (string.IsNullOrEmpty(candidate)) return false;
                int slash = candidate.LastIndexOf('/');
                candidate = slash >= 0 ? candidate.Substring(0, slash) : "";
            }
        }

        internal void Report(CheckContext ctx)
        {
            void Info(IEnumerable<string> values, string title, string hint)
            {
                var list = values.OrderBy(s => s).ToList();
                if (list.Count == 0) return;
                ctx.Report.Add(CheckSeverity.Info, Cat, $"{title} ({list.Count})  {AvatarPaths.Summarize(list, 3)}", hint);
                foreach (var value in list) ctx.Report.AddMetric(title, value);
            }
            if (broken.Count > 0)
            {
                var label = Tr("アニメーションの対象が見つかりません", "Unresolved animation targets");
                var summary = broken.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key} ×{kv.Value.Count}");
                ctx.Report.Add(CheckSeverity.Info, Cat, $"{label}  {AvatarPaths.Summarize(summary, 4)}",
                    Tr("概要の「環境と指標」で該当クリップを確認し、改名・移動や MA のパスモードを見直してください。別衣装用なら変更不要です。",
                        "See Overview metrics for clips. Check object paths and MA path mode. Optional outfit targets can be intentional."));
                foreach (var pair in broken.OrderBy(kv => kv.Key))
                    foreach (var use in pair.Value.OrderBy(s => s)) ctx.Report.AddMetric(label, $"{use} → {pair.Key}");
            }
            Info(constraints, Tr("Constraint の参照先をアニメーションで変更しています", "Animated constraint references"),
                Tr("アバターでは参照先を固定し、複数の Source の Weight で切り替えてください。", "Use fixed sources and animate their weights."));
            Info(gesturePaths.Where(path => fxMasks.Any(mask => Allows(mask, path))),
                Tr("Gesture で動かす Transform が FX マスクでも有効です", "Gesture transforms also enabled in FX"),
                Tr("小物などが動かない場合は FX の Avatar Mask で対象を除外してください。", "If motion is blocked, exclude the affected path from the FX mask."));
            Info(drivers, Tr("同期値の計算結果が他の人とずれる可能性があります", "Driver results can differ between users"),
                Tr("同じ結果を共有する場合は Parameter Driver の Local Only と出力先の Synced を確認してください。",
                    "For shared results check Local Only on the driver and Synced on the destination."));
            foreach (var kv in tracking) ctx.Report.AddMetric(kv.Key, string.Join(", ", kv.Value));
            foreach (var part in new[] { "Eyes", "Mouth" })
                if (tracking.TryGetValue(part + " / Animation", out var states) && !tracking.ContainsKey(part + " / Tracking"))
                    Info(states, Tr($"{part} を Animation に切り替えた後、Tracking に戻す設定が見つかりません",
                        $"No Tracking restore found for {part}"),
                        Tr("表情解除後にまばたきや口パクが止まる場合は Tracking Control を確認してください。常時制御する場合は変更不要です。",
                            "Check Tracking Control if blinking or lip sync stops after an expression. Persistent overrides may be intentional."));
        }
    }
}

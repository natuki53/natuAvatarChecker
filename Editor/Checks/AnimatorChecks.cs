using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>
    /// Playable Layer のアニメーターを確認する（NDMF 適用後のコピーを見るので、Modular Avatar のマージ結果も含む）。
    /// Write Defaults の混在、空のステート、存在しないパラメーターの参照、Expression との不一致を見る。
    /// </summary>
    public static class AnimatorChecks
    {
        private const string Cat = CheckCategory.Animator;

        // VRChat が自動で値を入れるパラメーター（Animator 側に無くても問題にしない対象の判定に使う）
        private static readonly HashSet<string> BuiltIn = new HashSet<string>
        {
            "IsLocal", "PreviewMode", "Viseme", "Voice", "GestureLeft", "GestureRight", "GestureLeftWeight", "GestureRightWeight",
            "AngularY", "VelocityX", "VelocityY", "VelocityZ", "VelocityMagnitude", "Upright", "Grounded", "Seated", "AFK",
            "TrackingType", "VRMode", "MuteSelf", "InStation", "Earmuffs", "IsOnFriendsList", "AvatarVersion", "IsAnimatorEnabled",
            "ScaleModified", "ScaleFactor", "ScaleFactorInverse", "EyeHeightAsMeters", "EyeHeightAsPercent",
        };

        private class LayerInfo
        {
            public VRCAvatarDescriptor.AnimLayerType Type;
            public AnimatorController Controller;
        }

        public static void Run(CheckContext ctx)
        {
            var d = ctx.CopyDescriptor;
            var layers = new List<LayerInfo>();
            if (d.baseAnimationLayers != null)
            {
                foreach (var l in d.baseAnimationLayers.Concat(d.specialAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0]))
                {
                    if (l.isDefault || l.animatorController == null) continue;
                    var controller = ToController(l.animatorController);
                    if (controller != null) layers.Add(new LayerInfo { Type = l.type, Controller = controller });
                }
            }

            if (layers.Count == 0)
            {
                ctx.Report.Add(CheckSeverity.Info, Cat, Tr("Playable Layer にアニメーターが設定されていません（すべて既定）。", "All playable layers use defaults."),
                    Tr("表情やギミックを使う場合は Descriptor の Playable Layers に FX などを設定してください。", "For custom expressions, assign controllers such as FX in Playable Layers."), "");
                return;
            }

            var allParams = new HashSet<string>();
            foreach (var layer in layers)
            {
                foreach (var p in layer.Controller.parameters) allParams.Add(p.name);
                CheckController(ctx, layer);
            }

            // Expression パラメーターが Animator のどこにもない
            var expr = d.customExpressions ? d.expressionParameters : null;
            if (expr != null && expr.parameters != null)
            {
                var unused = expr.parameters
                    .Where(p => !string.IsNullOrEmpty(p.name) && !allParams.Contains(p.name))
                    .Select(p => p.name).ToList();
                if (unused.Count > 0)
                {
                    ctx.AddAsset(CheckSeverity.Info, Cat,
                        Tr($"Expression パラメーターのうち {unused.Count} 個がどのアニメーターにもありません: {AvatarPaths.Summarize(unused, 5)}", $"{unused.Count} expression parameters are missing from all Animators, including {AvatarPaths.Summarize(unused, 5)}."),
                        Tr("メニューを操作しても何も起きません。OSC や PhysBone 用でなければ、アニメーター側にパラメーターを追加するか削除してください。", "Unless used by OSC or PhysBones, add them to an Animator or remove them."),
                        ctx.OriginalDescriptor.expressionParameters);
                }
            }
        }

        private static AnimatorController ToController(RuntimeAnimatorController rac)
        {
            while (rac is AnimatorOverrideController aoc) rac = aoc.runtimeAnimatorController;
            return rac as AnimatorController;
        }

        private static void CheckController(CheckContext ctx, LayerInfo layer)
        {
            var controller = layer.Controller;
            var paramNames = new HashSet<string>(controller.parameters.Select(p => p.name));
            var label = $"{layer.Type}（{controller.name}）";
            var asset = OriginalController(ctx, layer.Type) ?? (Object)controller;

            int wdOn = 0, wdOff = 0;
            var emptyWdOff = new List<string>();
            var missing = new Dictionary<string, string>(); // パラメーター名 -> 使っている場所

            foreach (var animLayer in controller.layers)
            {
                if (animLayer.stateMachine == null) continue;
                foreach (var (state, smPath) in AllStates(animLayer.stateMachine, animLayer.name))
                {
                    // 遷移の 1 本もない、BlendTree の Direct 用などの「空の器」は数えない
                    bool isDirectBlend = state.motion is BlendTree bt && bt.blendType == BlendTreeType.Direct;
                    if (!isDirectBlend)
                    {
                        if (state.writeDefaultValues) wdOn++; else wdOff++;
                    }
                    if (state.motion == null && !state.writeDefaultValues)
                    {
                        emptyWdOff.Add($"{smPath}/{state.name}");
                    }

                    if (state.speedParameterActive) Use(state.speedParameter, Tr($"{smPath}/{state.name} の Speed", $"{smPath}/{state.name} Speed"));
                    if (state.timeParameterActive) Use(state.timeParameter, Tr($"{smPath}/{state.name} の Motion Time", $"{smPath}/{state.name} Motion Time"));
                    if (state.mirrorParameterActive) Use(state.mirrorParameter, Tr($"{smPath}/{state.name} の Mirror", $"{smPath}/{state.name} Mirror"));
                    if (state.cycleOffsetParameterActive) Use(state.cycleOffsetParameter, Tr($"{smPath}/{state.name} の Cycle Offset", $"{smPath}/{state.name} Cycle Offset"));
                    if (state.motion is BlendTree tree) UseBlendTree(tree, $"{smPath}/{state.name}");
                    foreach (var t in state.transitions) UseConditions(t.conditions, Tr($"{smPath}/{state.name} からの遷移", $"{smPath}/{state.name} transition"));
                    foreach (var b in state.behaviours) UseDriver(b, Tr($"{smPath}/{state.name} の Parameter Driver", $"{smPath}/{state.name} Parameter Driver"));
                }
                foreach (var t in AllAnyAndEntryTransitions(animLayer.stateMachine))
                {
                    UseConditions(t.conditions, Tr($"{animLayer.name} の Any State / Entry 遷移", $"{animLayer.name} Any State / Entry transition"));
                }
            }

            void Use(string name, string where)
            {
                if (string.IsNullOrEmpty(name) || paramNames.Contains(name) || missing.ContainsKey(name)) return;
                missing[name] = where;
            }
            void UseConditions(AnimatorCondition[] conditions, string where)
            {
                foreach (var c in conditions) Use(c.parameter, where);
            }
            void UseBlendTree(BlendTree tree, string where)
            {
                if (tree.blendType != BlendTreeType.Direct) Use(tree.blendParameter, where + Tr(" の BlendTree", " Blend Tree"));
                if (tree.blendType != BlendTreeType.Simple1D && tree.blendType != BlendTreeType.Direct) Use(tree.blendParameterY, where + Tr(" の BlendTree", " Blend Tree"));
                foreach (var child in tree.children)
                {
                    if (tree.blendType == BlendTreeType.Direct) Use(child.directBlendParameter, where + Tr(" の Direct BlendTree", " Direct Blend Tree"));
                    if (child.motion is BlendTree sub) UseBlendTree(sub, where);
                }
            }
            void UseDriver(StateMachineBehaviour b, string where)
            {
                foreach (var n in DriverParameterNames(b)) Use(n, where);
            }

            ctx.Report.AddMetric(Tr($"アニメーター {layer.Type}", $"Animator {layer.Type}"), Tr($"レイヤー {controller.layers.Length} / パラメーター {paramNames.Count} / WD オン {wdOn}・オフ {wdOff}", $"Layers {controller.layers.Length} / Parameters {paramNames.Count} / Write Defaults on {wdOn}, off {wdOff}"));

            if (wdOn > 0 && wdOff > 0)
            {
                var severity = layer.Type == VRCAvatarDescriptor.AnimLayerType.FX ? CheckSeverity.Warn : CheckSeverity.Info;
                ctx.AddAsset(severity, Cat,
                    Tr($"{label} で Write Defaults のオンとオフが混在しています（オン {wdOn} / オフ {wdOff}）。", $"{label} mixes Write Defaults settings ({wdOn} on and {wdOff} off)."),
                    Tr("表情やギミックが戻らない・効かない原因になります。どちらかに揃えてください（Modular Avatar の Merge Animator は既存に合わせる設定があります）。", "Use a consistent setting to keep expressions and features working. Merge Animator can match existing states."),
                    asset);
            }
            if (emptyWdOff.Count > 0)
            {
                ctx.AddAsset(CheckSeverity.Info, Cat,
                    Tr($"{label} に、Motion が空で Write Defaults がオフのステートが {emptyWdOff.Count} 個あります: {AvatarPaths.Summarize(emptyWdOff, 3)}", $"{label} has {emptyWdOff.Count} empty states with Write Defaults off, including {AvatarPaths.Summarize(emptyWdOff, 3)}."),
                    Tr("直前のアニメーションの値が残り続けます。意図しない場合は空のアニメーションを入れるか、Write Defaults を揃えてください。", "Values from the previous animation may persist. Check the motion and Write Defaults."),
                    asset);
            }
            var realMissing = missing.Where(kv => !BuiltIn.Contains(kv.Key)).ToList();
            var builtInMissing = missing.Where(kv => BuiltIn.Contains(kv.Key)).ToList();
            if (realMissing.Count > 0)
            {
                var names = AvatarPaths.Summarize(realMissing.Select(kv => $"{kv.Key} ({kv.Value})"), 4);
                ctx.AddAsset(CheckSeverity.Warn, Cat,
                    Tr($"{label} が、パラメーター一覧にない名前を使っています: {names}", $"{label} uses missing parameters including {names}."),
                    Tr("その条件は常に成り立たず、ギミックが動きません。パラメーター名の綴りを確認するか、Parameters に追加してください。", "Check the name or add the missing Animator parameter."),
                    asset);
            }
            if (builtInMissing.Count > 0)
            {
                ctx.AddAsset(CheckSeverity.Warn, Cat,
                    Tr($"{label} が VRChat 標準のパラメーターを使っていますが、Parameters に登録されていません: {AvatarPaths.Summarize(builtInMissing.Select(kv => kv.Key), 5)}", $"{label} uses unregistered built-in parameters including {AvatarPaths.Summarize(builtInMissing.Select(kv => kv.Key), 5)}."),
                    Tr("VRChat 標準のパラメーターも、アニメーターの Parameters に同じ名前・型で追加しないと値が届きません。", "Add VRChat parameters with matching names and types."),
                    asset);
            }
        }

        private static Object OriginalController(CheckContext ctx, VRCAvatarDescriptor.AnimLayerType type)
        {
            var d = ctx.OriginalDescriptor;
            foreach (var l in (d.baseAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0])
                     .Concat(d.specialAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0]))
            {
                if (l.type == type && !l.isDefault && l.animatorController != null) return l.animatorController;
            }
            return null;
        }

        private static IEnumerable<(AnimatorState, string)> AllStates(AnimatorStateMachine sm, string path)
        {
            foreach (var s in sm.states) yield return (s.state, path);
            foreach (var child in sm.stateMachines)
            {
                foreach (var x in AllStates(child.stateMachine, path + "/" + child.stateMachine.name)) yield return x;
            }
        }

        private static IEnumerable<AnimatorTransitionBase> AllAnyAndEntryTransitions(AnimatorStateMachine sm)
        {
            foreach (var t in sm.anyStateTransitions) yield return t;
            foreach (var t in sm.entryTransitions) yield return t;
            foreach (var child in sm.stateMachines)
            {
                foreach (var t in sm.GetStateMachineTransitions(child.stateMachine)) yield return t;
                foreach (var x in AllAnyAndEntryTransitions(child.stateMachine)) yield return x;
            }
        }

        /// <summary>VRC Avatar Parameter Driver が書き込む・読むパラメーター名（リフレクションで読む）。</summary>
        private static IEnumerable<string> DriverParameterNames(StateMachineBehaviour b)
        {
            if (b == null || b.GetType().Name != "VRCAvatarParameterDriver") yield break;
            var list = b.GetType().GetField("parameters", BindingFlags.Public | BindingFlags.Instance)?.GetValue(b) as IEnumerable;
            if (list == null) yield break;
            foreach (var p in list)
            {
                if (p == null) continue;
                var t = p.GetType();
                if (t.GetField("name")?.GetValue(p) is string n) yield return n;
                var type = t.GetField("type")?.GetValue(p)?.ToString();
                if (type == "Copy" && t.GetField("source")?.GetValue(p) is string src) yield return src;
            }
        }
    }
}

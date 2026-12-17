using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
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

            CheckContacts(ctx);
            if (ctx.Report.Platform != AvatarPlatform.Quest) return;
            foreach (var group in ctx.Copy.GetComponentsInChildren<Component>(true)
                .Where(c => (c is Light || c is AudioSource || c is Cloth || c is Camera) && !AvatarPaths.EditorOnly(c.transform))
                .GroupBy(c => c.GetType().Name))
                ctx.AddOnCopy(CheckSeverity.Info, Cat,
                    Tr($"Quest では {group.Key} が無効になります。", $"{group.Key} is disabled on Quest."),
                    AvatarPaths.Summarize(group.Select(c => ctx.Display(c.transform))), group.First().transform);

            var illegalShaders = VRC.SDK3.Validation.AvatarValidation.FindIllegalShaders(ctx.Copy)
                .Where(s => s != null).Select(s => s.name).Distinct().ToList();
            if (illegalShaders.Count > 0)
            {
                ctx.Report.Add(CheckSeverity.Info, Cat,
                    Tr("SDK の許可リスト外のシェーダーを使っています: ", "Shaders outside the SDK allowlist — ") + AvatarPaths.Summarize(illegalShaders, 4),
                    Tr("許可リストは主に Quest 向けです。Quest 版を作るときは VRChat/Mobile 系のシェーダーに置き換えてください。", "Use VRChat/Mobile shaders for the Quest version."));
            }
        }

        // Access VRC Dynamics via reflection like PhysBoneChecks so SDK assembly layout changes do not break builds.
        private static void CheckContacts(CheckContext ctx)
        {
            var all = ctx.Copy.GetComponentsInChildren<Component>(true)
                .Where(c => c != null && !AvatarPaths.EditorOnly(c.transform)).ToList();
            var receivers = all.Where(c => IsType(c, "VRCContactReceiver") || IsType(c, "ContactReceiver")).ToList();
            if (receivers.Count == 0) return;
            var d = ctx.CopyDescriptor;
            var controllers = (d.baseAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0])
                .Concat(d.specialAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0])
                .Where(l => !l.isDefault && l.animatorController)
                .Select(l => l.animatorController).Distinct().ToList();
            var parameters = controllers.SelectMany(runtime =>
            {
                while (runtime is AnimatorOverrideController oc) runtime = oc.runtimeAnimatorController;
                return runtime is UnityEditor.Animations.AnimatorController ac ? ac.parameters : new AnimatorControllerParameter[0];
            }).ToLookup(p => p.name);
            var senders = all.Where(c => IsType(c, "VRCContactSender") || IsType(c, "ContactSender"))
                .SelectMany(Tags).Distinct().ToArray();
            foreach (var r in receivers)
            {
                var path = ctx.Display(r.transform);
                void Issue(CheckSeverity severity, string message, string hint) =>
                    ctx.AddOnCopy(severity, Cat, $"Contact Receiver「{path}」 {message}", hint, r.transform);
                bool allowSelf = GetField<bool>(r, "allowSelf");
                bool allowOthers = GetField<bool>(r, "allowOthers");
                if (!allowSelf && !allowOthers)
                    Issue(CheckSeverity.Warn, Tr("Allow Self と Allow Others が両方オフです。", "Both Allow Self and Allow Others are off."),
                        Tr("接触させたい相手を許可してください。", "Enable the intended source of contacts."));
                var tags = Tags(r).ToList();
                if (tags.Count == 0)
                    Issue(CheckSeverity.Warn, Tr("Collision Tags が空です。", "No collision tags."),
                        Tr("Sender と共通のタグを設定してください。", "Set a tag shared with the sender."));
                else if (allowSelf)
                {
                    foreach (var tag in tags.Distinct().Where(t => !senders.Contains(t)))
                    {
                        var match = senders.FirstOrDefault(t => string.Equals(t, tag, System.StringComparison.OrdinalIgnoreCase));
                        if (match != null)
                            Issue(CheckSeverity.Info, Tr($"タグの大文字小文字が異なります（{tag} / {match}）。", $"Tag case differs ({tag} / {match})."),
                                Tr("同じ接触に使う場合だけ表記をそろえてください。", "Match case if these should interact."));
                    }
                }
                var parameter = GetField<string>(r, "parameter");
                if (GetField<object>(r, "receiverType")?.ToString() == "Proximity" && !string.IsNullOrEmpty(parameter) &&
                    parameters[parameter].Any(p => p.type != AnimatorControllerParameterType.Float))
                    Issue(CheckSeverity.Warn, Tr($"Proximity の出力「{parameter}」に Float 以外の型があります。", $"Proximity output {parameter} has a non-Float consumer."),
                        Tr("距離に応じた値を受け取る Animator パラメーターを Float にしてください。", "Use a Float Animator parameter for proximity."));
            }
        }

        private static IEnumerable<string> Tags(Component contact) =>
            (GetField<IEnumerable>(contact, "collisionTags") ?? new string[0])
                .OfType<string>().Where(t => !string.IsNullOrWhiteSpace(t));

        private static bool IsType(Component c, string baseName)
        {
            for (var t = c.GetType(); t != null; t = t.BaseType)
                if (t.Name == baseName) return true;
            return false;
        }

        private static T GetField<T>(object obj, string name)
        {
            var f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
            return f?.GetValue(obj) is T v ? v : default;
        }
    }
}

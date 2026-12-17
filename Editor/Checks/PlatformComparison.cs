using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using static VrcAvatarChecker.CheckerPreferences;
using Param = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters.Parameter;

namespace VrcAvatarChecker
{
    // Keep only values so that two NDMF workspaces never share temporary assets.
    internal sealed class PlatformComparison
    {
        private readonly (string name, string type)[] parameters;
        private readonly Dictionary<HumanBodyBones, string> paths = new Dictionary<HumanBodyBones, string>();
        private readonly Quaternion rotation;
        private readonly Vector3 scale;

        internal PlatformComparison(VRCAvatarDescriptor d)
        {
            var list = d.customExpressions && d.expressionParameters ? d.expressionParameters.parameters : null;
            // Sync slots are assigned in order among synced parameters only, so local-only
            // parameters must not shift the comparison.
            parameters = (list ?? new Param[0]).Where(p => p != null && p.networkSynced)
                .Select(p => (p.name, p.valueType.ToString())).ToArray();
            var a = d.GetComponent<Animator>();
            if (!a || !a.avatar || !a.avatar.isValid || !a.isHuman) return;
            foreach (var bone in new[] { HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
                HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.Hips })
                paths[bone] = AvatarPaths.RelativePath(d.transform, a.GetBoneTransform(bone));
            var root = a.GetBoneTransform(HumanBodyBones.Hips);
            if (!root) return;
            while (root.parent && root.parent != d.transform) root = root.parent;
            rotation = root.localRotation;
            scale = root.localScale;
        }

        internal void Compare(GameObject root, CheckOptions options, AvatarCheckReport report)
        {
            var other = AvatarChecker.FindAvatarRoot(options.ComparisonAvatar);
            if (!other || root == other)
            {
                report.Add(CheckSeverity.Info, CheckCategory.Basic,
                    Tr("PC / Quest 比較先に別のアバターを指定してください。", "Select a different avatar to compare PC and Quest."), null);
                return;
            }
            using var ws = AvatarWorkspace.Create(other, options.ApplyNdmf);
            if (ws.NdmfError != null)
            {
                report.Add(CheckSeverity.Warn, CheckCategory.Environment,
                    Tr("比較先の NDMF 処理に失敗したため比較を省略しました。", "Skipped comparison because NDMF failed on the other avatar."), ws.NdmfError);
                return;
            }
            var next = new PlatformComparison(ws.Copy.GetComponent<VRCAvatarDescriptor>());
            report.AddMetric(Tr("PC / Quest 比較先", "PC / Quest comparison"), other.name + " / " + ws.NdmfStatus);
            var mismatches = new List<string>();
            var names = new List<string>();
            string Slot((string name, string type) p) =>
                string.IsNullOrEmpty(p.type) ? Tr("(なし)", "(none)") : $"{p.name} ({p.type})";
            for (int i = 0; i < Mathf.Max(parameters.Length, next.parameters.Length); i++)
            {
                var a = i < parameters.Length ? parameters[i] : default;
                var b = i < next.parameters.Length ? next.parameters[i] : default;
                if (a.type != b.type)
                    mismatches.Add($"#{i + 1} {Slot(a)} / {Slot(b)}");
                else if (a.name != b.name) names.Add($"#{i + 1} {a.name} / {b.name}");
            }
            if (mismatches.Count > 0)
                report.Add(CheckSeverity.Warn, CheckCategory.Expression,
                    Tr($"PC / Quest で同期位置または型が違います。{AvatarPaths.Summarize(mismatches)}",
                        $"PC / Quest sync slot or type mismatch. {AvatarPaths.Summarize(mismatches)}"),
                    Tr("処理後の Expression Parameters の並び・型・Synced をそろえてください。", "Align the final parameter order, types and Synced flags."));
            if (names.Count > 0)
                report.Add(CheckSeverity.Info, CheckCategory.Expression,
                    Tr($"同じ同期位置で名前が違います。{AvatarPaths.Summarize(names)}", $"Names differ at the same sync slots. {AvatarPaths.Summarize(names)}"),
                    Tr("名前が違っても同じ用途なら問題ありません。順番を確認してください。", "Check for swapped slots. Different names for the same purpose are fine."));
            if (paths.Count == 0 || next.paths.Count == 0)
                report.AddMetric("PC / Quest Humanoid", Tr("比較できません", "Unavailable"));
            else
            {
                foreach (var pair in paths)
                    if (pair.Value != next.paths[pair.Key])
                        report.Add(CheckSeverity.Warn, CheckCategory.Basic,
                            Tr($"PC / Quest で {pair.Key} の階層が異なります。", $"Different {pair.Key} paths on PC and Quest."),
                            $"{pair.Value} / {next.paths[pair.Key]}");
                if (Quaternion.Angle(rotation, next.rotation) > 0.1f || Vector3.Distance(scale, next.scale) > 0.001f)
                    report.Add(CheckSeverity.Warn, CheckCategory.Basic,
                        Tr("PC / Quest でルートボーンの回転またはスケールが異なります。", "Root bone rotation or scale differs on PC and Quest."),
                        $"{rotation.eulerAngles} / {next.rotation.eulerAngles}   {scale} / {next.scale}");
            }
        }
    }
}

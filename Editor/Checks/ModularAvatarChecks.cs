using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    // MA is optional. Resolve through its public AvatarObjectReference API so renamed
    // and duplicated objects use the same lookup rules as the installed package.
    internal static class ModularAvatarChecks
    {
        private const string Namespace = "nadena.dev.modular_avatar.core.";
        private const string Cat = CheckCategory.Component;

        private static object Field(object o, string name) => o?.GetType().GetField(name)?.GetValue(o);

        internal static void Run(CheckContext ctx)
        {
            var links = new List<(Component sync, GameObject source, string shape)>();
            var outputs = new HashSet<(GameObject, string)>();
            foreach (var c in ctx.Original.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (!c || AvatarPaths.EditorOnly(c.transform)) continue;
                string type = c.GetType().FullName;
                if (type == Namespace + "ModularAvatarMergeArmature")
                {
                    var property = c.GetType().GetProperty("mergeTargetObject");
                    if (property == null) continue;
                    var target = property.GetValue(c) as GameObject;
                    if (!target || target.transform.IsChildOf(c.transform) || !target.transform.IsChildOf(ctx.Original.transform))
                        ctx.AddOnOriginal(CheckSeverity.Warn, Cat,
                            Tr($"「{ctx.Display(c.transform)}」の MA Merge Armature の統合先が未設定、範囲外、または自分の階層内です。",
                                $"MA Merge Armature on {ctx.Display(c.transform)} has a missing, external or self-referencing target."),
                            Tr("統合先にアバター本体の対応するボーンを指定してください。", "Choose the corresponding bone on the base avatar."), c.transform);
                }
                if (type != Namespace + "ModularAvatarBlendshapeSync" || !(Field(c, "Bindings") is IEnumerable bindings)) continue;
                var localRenderer = c.GetComponent<SkinnedMeshRenderer>();
                var local = localRenderer ? localRenderer.sharedMesh : null;
                foreach (var binding in bindings)
                {
                    var reference = Field(binding, "ReferenceMesh");
                    var get = reference?.GetType().GetMethod("Get", new[] { typeof(Component) });
                    if (reference != null && get == null) continue;
                    var source = get?.Invoke(reference, new object[] { c }) as GameObject;
                    // Unity returns a fake null in the editor, so avoid ?. on components.
                    var remoteRenderer = source ? source.GetComponent<SkinnedMeshRenderer>() : null;
                    var remote = remoteRenderer ? remoteRenderer.sharedMesh : null;
                    var shape = Field(binding, "Blendshape") as string;
                    var dest = Field(binding, "LocalBlendshape") as string;
                    if (string.IsNullOrWhiteSpace(dest)) dest = shape;
                    if (!remote || !local || string.IsNullOrEmpty(shape) || remote.GetBlendShapeIndex(shape) < 0 || local.GetBlendShapeIndex(dest) < 0)
                    {
                        ctx.AddOnOriginal(CheckSeverity.Warn, Cat,
                            Tr($"「{ctx.Display(c.transform)}」の MA Blendshape Sync に存在しないメッシュまたはシェイプキーがあります。",
                                $"MA Blendshape Sync on {ctx.Display(c.transform)} references a missing mesh or blend shape."),
                            Tr($"同期元 {source?.name} / {shape} → 同期先 {c.name} / {dest} を確認してください。",
                                $"Check source {source?.name} / {shape} → target {c.name} / {dest}."), c.transform);
                        continue;
                    }
                    outputs.Add((c.gameObject, dest));
                    links.Add((c, source, shape));
                }
            }
            foreach (var link in links)
                if (outputs.Contains((link.source, link.shape)))
                    ctx.AddOnOriginal(CheckSeverity.Warn, Cat,
                        Tr($"MA Blendshape Sync が多段になっています（{link.source.name} / {link.shape} → {link.sync.name}）。",
                            $"Chained MA Blendshape Sync via {link.source.name} / {link.shape} to {link.sync.name}."),
                        Tr("最初の同期元を直接参照してください。", "Reference the original source directly."), link.sync.transform);
        }
    }
}

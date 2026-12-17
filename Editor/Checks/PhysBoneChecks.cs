using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>
    /// PhysBone の設定ミスを確認する（直す場所である元のアバターを見る）。
    /// SDK の型にはリフレクションで触る（DLL の構成が変わってもコンパイルが通るように）。
    /// </summary>
    public static class PhysBoneChecks
    {
        private const string Cat = CheckCategory.PhysBone;

        private class PhysBoneInfo
        {
            public Component Component;
            public Transform Root;
            public HashSet<Transform> Affected;
            public List<Component> Colliders;
            public int NullColliders;
        }

        public static void Run(CheckContext ctx)
        {
            var avatar = ctx.Original.transform;
            var all = ctx.Original.GetComponentsInChildren<Component>(true).Where(c => c != null).ToList();
            var physBones = all.Where(c => IsType(c, "VRCPhysBoneBase")).ToList();
            var colliders = all.Where(c => IsType(c, "VRCPhysBoneColliderBase")).ToList();
            ctx.Report.AddMetric(Tr("PhysBone / コライダー（ビルド前）", "PhysBones / colliders (before build)"), $"{physBones.Count} / {colliders.Count}");
            if (physBones.Count == 0 && colliders.Count == 0) return;

            var infos = new List<PhysBoneInfo>();
            foreach (var pb in physBones)
            {
                var root = GetField<Transform>(pb, "rootTransform") ?? pb.transform;
                if (!AvatarPaths.IsUnder(root, avatar))
                {
                    ctx.AddOnOriginal(CheckSeverity.Error, Cat,
                        Tr($"PhysBone「{ctx.Display(pb.transform)}」の Root Transform がアバターの外（{root.name}）を指しています。", $"PhysBone {ctx.Display(pb.transform)} points to an external root ({root.name})."),
                        Tr("アップロード後は揺れません。Root Transform にアバター内のボーンを指定し直してください。", "Choose a root bone within the avatar."), pb.transform);
                    continue;
                }
                var ignores = (GetField<IList>(pb, "ignoreTransforms") ?? new List<Transform>()).OfType<Transform>().Where(t => t != null).ToList();
                var affected = new HashSet<Transform>(Affected(root, ignores));

                var info = new PhysBoneInfo { Component = pb, Root = root, Affected = affected, Colliders = new List<Component>() };
                var list = GetField<IList>(pb, "colliders");
                if (list != null)
                {
                    foreach (var c in list)
                    {
                        if (c is Component cc && cc != null) info.Colliders.Add(cc);
                        else info.NullColliders++;
                    }
                }
                infos.Add(info);

                if (affected.Count <= 1 && GetField<Vector3>(pb, "endpointPosition") == Vector3.zero)
                {
                    ctx.AddOnOriginal(CheckSeverity.Info, Cat,
                        Tr($"PhysBone「{ctx.Display(pb.transform)}」の対象が 1 本だけで、Endpoint Position も 0 のため揺れません。", $"PhysBone {ctx.Display(pb.transform)} has a single bone and a zero endpoint."),
                        Tr("末端のボーンだけを揺らしたい場合は Endpoint Position を設定してください。", "Set Endpoint Position to animate a single end bone."), pb.transform);
                }
                if (info.NullColliders > 0)
                {
                    ctx.AddOnOriginal(CheckSeverity.Warn, Cat,
                        Tr($"PhysBone「{ctx.Display(pb.transform)}」のコライダー一覧に空の枠（Missing）が {info.NullColliders} 個あります。", $"PhysBone {ctx.Display(pb.transform)} has {info.NullColliders} missing colliders."),
                        Tr("削除されたコライダーを指しています。Colliders の空の枠を削除してください。", "Remove empty collider entries."), pb.transform);
                }
                foreach (var c in info.Colliders.Where(c => !AvatarPaths.IsUnder(c.transform, avatar)))
                {
                    ctx.AddOnOriginal(CheckSeverity.Warn, Cat,
                        Tr($"PhysBone「{ctx.Display(pb.transform)}」が、アバターの外のコライダー（{c.name}）を使っています。", $"PhysBone {ctx.Display(pb.transform)} uses an external collider ({c.name})."),
                        Tr("アップロード後は効きません。アバター内のコライダーを指定してください。", "Choose a collider within the avatar."), pb.transform);
                }
            }

            // 同じボーンを複数の PhysBone が動かしている（二重設定）
            var reported = new HashSet<(Component, Component)>();
            for (int i = 0; i < infos.Count; i++)
            {
                for (int j = i + 1; j < infos.Count; j++)
                {
                    var overlap = infos[i].Affected.Intersect(infos[j].Affected).ToList();
                    if (overlap.Count == 0 || !reported.Add((infos[i].Component, infos[j].Component))) continue;
                    ctx.AddOnOriginal(CheckSeverity.Warn, Cat,
                        Tr($"PhysBone「{ctx.Display(infos[i].Component.transform)}」と「{ctx.Display(infos[j].Component.transform)}」が同じボーンを動かしています（{overlap.Count} 本、例: {overlap[0].name}）。", $"PhysBones {ctx.Display(infos[i].Component.transform)} and {ctx.Display(infos[j].Component.transform)} share {overlap.Count} bones including {overlap[0].name}."),
                        Tr("二重に揺れてガタついたり暴れたりします。片方を削除するか、Ignore Transforms で重なりをなくしてください。", "Remove one component or exclude shared bones using Ignore Transforms."),
                        infos[j].Component.transform);
                }
            }

            // コライダー側の問題
            var used = new HashSet<Component>(infos.SelectMany(i => i.Colliders));
            var unused = colliders.Where(c => !used.Contains(c) && !IsGlobal(c)).ToList();
            if (unused.Count > 0)
            {
                ctx.AddOnOriginal(CheckSeverity.Info, Cat,
                    Tr($"どの PhysBone からも使われていないコライダーが {unused.Count} 個あります: {AvatarPaths.Summarize(unused.Select(c => c.name), 4)}", $"{unused.Count} unused colliders including {AvatarPaths.Summarize(unused.Select(c => c.name), 4)}."),
                    Tr("数がパフォーマンスに数えられます。不要なら削除するか、必要な PhysBone の Colliders に追加してください。", "Remove them if unnecessary or assign them to the intended PhysBone."),
                    unused[0].transform);
            }
            foreach (var c in colliders)
            {
                var root = GetField<Transform>(c, "rootTransform");
                if (root != null && !AvatarPaths.IsUnder(root, avatar))
                {
                    ctx.AddOnOriginal(CheckSeverity.Warn, Cat,
                        Tr($"コライダー「{ctx.Display(c.transform)}」の Root Transform がアバターの外（{root.name}）を指しています。", $"Collider {ctx.Display(c.transform)} points to an external root ({root.name})."),
                        Tr("アップロード後は位置がずれます。アバター内のボーンを指定してください。", "Choose a bone within the avatar to preserve the collider position."), c.transform);
                }
                if (GetField<float>(c, "radius") <= 0f && GetField<object>(c, "shapeType")?.ToString() != "Plane")
                {
                    ctx.AddOnOriginal(CheckSeverity.Info, Cat, Tr($"コライダー「{ctx.Display(c.transform)}」の Radius が 0 です。", $"Collider {ctx.Display(c.transform)} has zero radius."),
                        Tr("当たり判定がないのと同じです。Radius を設定してください。", "Set a positive radius for collisions."), c.transform);
                }
            }
        }

        /// <summary>PhysBone が動かす Transform（Ignore Transforms 以下を除く）。</summary>
        private static IEnumerable<Transform> Affected(Transform root, List<Transform> ignores)
        {
            var stack = new Stack<Transform>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var t = stack.Pop();
                if (ignores.Contains(t)) continue;
                yield return t;
                for (int i = 0; i < t.childCount; i++) stack.Push(t.GetChild(i));
            }
        }

        private static bool IsGlobal(Component collider)
        {
            var p = collider.GetType().GetProperty("isGlobalCollider", BindingFlags.Public | BindingFlags.Instance);
            return p != null && p.GetValue(collider) is bool b && b;
        }

        private static bool IsType(Component c, string baseName)
        {
            for (var t = c.GetType(); t != null; t = t.BaseType)
            {
                if (t.Name == baseName) return true;
            }
            return false;
        }

        private static T GetField<T>(object obj, string name)
        {
            var f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
            var v = f?.GetValue(obj);
            // 破棄済み・未設定の Unity オブジェクトは見かけ上 null なので先に弾く
            if (v is Object uo && uo == null) return default;
            return v is T t ? t : default;
        }
    }
}

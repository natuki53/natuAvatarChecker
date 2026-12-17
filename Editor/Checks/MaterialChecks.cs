using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>マテリアル・メッシュ・ボーン参照・テクスチャ設定を確認する（NDMF 適用後のコピーを見る）。</summary>
    public static class MaterialChecks
    {
        private const string Cat = CheckCategory.Material;

        public static void Run(CheckContext ctx)
        {
            var materials = new HashSet<Material>();
            var pinkReported = new HashSet<Material>();
            var unweightedBroken = new List<SkinnedMeshRenderer>();

            foreach (var r in ctx.Copy.GetComponentsInChildren<Renderer>(true))
            {
                if (AvatarPaths.EditorOnly(r.transform)) continue;
                foreach (var material in r.sharedMaterials)
                    if (material) materials.Add(material);
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
                else if (r is MeshRenderer)
                {
                    // Unity returns a fake null in the editor, so avoid ?. on components.
                    var filter = r.GetComponent<MeshFilter>();
                    mesh = filter ? filter.sharedMesh : null;
                }
                else continue; // パーティクルなどは対象外

                if (mesh == null)
                {
                    ctx.AddOnCopy(CheckSeverity.Warn, Cat, Tr($"メッシュが設定されていないレンダラーがあります: {ctx.Display(r.transform)}", $"No mesh assigned at {ctx.Display(r.transform)}."),
                        Tr("何も表示されません。メッシュを設定するか、不要ならオブジェクトごと削除してください。", "Assign a mesh or remove the unused object."), r.transform);
                    continue;
                }

                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null)
                    {
                        ctx.AddOnCopy(CheckSeverity.Error, Cat, Tr($"マテリアルが空のスロットがあります（Missing Material）: {ctx.Display(r.transform)} の {i + 1} 番目", $"Missing material at {ctx.Display(r.transform)} in slot {i + 1}."),
                            Tr("VRChat ではピンク色で表示されます。正しいマテリアルを割り当ててください。", "Assign a material to prevent pink rendering."), r.transform);
                        continue;
                    }
                    if (IsPink(m) && pinkReported.Add(m))
                    {
                        var shaderName = m.shader != null ? m.shader.name : Tr("シェーダーなし", "Missing shader");
                        ctx.AddAsset(CheckSeverity.Error, Cat, Tr($"マテリアル「{m.name}」がピンク表示になります（{shaderName}）。", $"Material {m.name} renders pink ({shaderName})."),
                            Tr("シェーダーが見つからないかエラーです。lilToon・Poiyomi などのシェーダーを導入し直し、マテリアルのシェーダーを選び直してください。", "Install the missing shader and select it on the material."), m);
                    }
                }

                if (mats.Length > mesh.subMeshCount)
                {
                    ctx.AddOnCopy(CheckSeverity.Warn, Cat,
                        Tr($"「{ctx.Display(r.transform)}」はサブメッシュ {mesh.subMeshCount} 個に対してマテリアルスロットが {mats.Length} 個あります。", $"{ctx.Display(r.transform)} has {mesh.subMeshCount} submeshes and {mats.Length} material slots."),
                        Tr("余ったスロットは最後のサブメッシュを重ねて描くため、負荷だけが増えます。スロット数をサブメッシュ数に合わせてください。", "Match the material and submesh counts to avoid repeated draws."), r.transform);
                }

                if (r is SkinnedMeshRenderer skinned)
                {
                    CheckBones(ctx, skinned, mesh, unweightedBroken);
                    CheckBounds(ctx, skinned);
                }
            }

            if (unweightedBroken.Count > 0)
            {
                ctx.AddOnCopy(CheckSeverity.Info, Cat,
                    Tr($"ウェイトのないボーンへの参照切れがあるメッシュが {unweightedBroken.Count} 個あります（見た目には影響しません）: ", $"{unweightedBroken.Count} meshes have missing references to unweighted bones — ")
                    + AvatarPaths.Summarize(unweightedBroken.Select(s => s.name)),
                    Tr("そのままで問題ありません。最適化ツールや着せ替えの過程で使われていないボーンが消えた跡です。", "No action needed. These unused bones can be removed during outfit setup or optimization."), unweightedBroken[0].transform);
            }

            ctx.Report.AddMetric(Tr("使用マテリアル数（ユニーク）", "Unique materials"), materials.Count.ToString());
            CheckTextures(ctx, materials);
        }

        public static bool IsPink(Material m)
        {
            var s = m.shader;
            if (s == null) return true;
            if (s.name == "Hidden/InternalErrorShader") return true;
            return ShaderUtil.ShaderHasError(s);
        }

        private static void CheckBones(CheckContext ctx, SkinnedMeshRenderer smr, Mesh mesh, List<SkinnedMeshRenderer> unweightedBroken)
        {
            var bones = smr.bones;
            if (mesh.bindposes.Length > 0 && bones.Length != mesh.bindposes.Length)
            {
                ctx.AddOnCopy(CheckSeverity.Error, Cat,
                    Tr($"「{ctx.Display(smr.transform)}」のボーン数（{bones.Length}）がメッシュの想定（{mesh.bindposes.Length}）と合いません。", $"{ctx.Display(smr.transform)} has {bones.Length} bones but the mesh expects {mesh.bindposes.Length}."),
                    Tr("メッシュが崩れて表示されます。衣装の着せ替え手順（Modular Avatar の Setup Outfit など）をやり直してください。", "Repeat the outfit setup to prevent deformation."), smr.transform);
                return;
            }
            int nullBones = bones.Count(b => b == null);
            if (nullBones > 0)
            {
                // ウェイトが乗っていないボーンの参照切れは見た目に影響しない（最適化ツールが
                // 使われていないボーンを消した結果のことが多い）。ウェイトがあるものだけをエラーにする。
                var weighted = WeightedBoneIndices(mesh);
                int brokenWeighted = weighted == null
                    ? nullBones
                    : Enumerable.Range(0, bones.Length).Count(i => bones[i] == null && weighted.Contains(i));
                if (brokenWeighted > 0)
                {
                    ctx.AddOnCopy(CheckSeverity.Error, Cat,
                        Tr($"「{ctx.Display(smr.transform)}」のボーン参照が {brokenWeighted} 本切れています（ウェイトのあるボーン）。", $"{ctx.Display(smr.transform)} is missing {brokenWeighted} weighted bone references."),
                        Tr("参照先のボーンが削除されたため、メッシュが崩れたり原点に飛んだりします。元のプレハブから置き直してください。", "Restore the missing bones from the original prefab."), smr.transform);
                }
                else
                {
                    unweightedBroken.Add(smr);
                }
            }
            if (smr.rootBone == null && bones.Length > 0)
            {
                ctx.AddOnCopy(CheckSeverity.Info, Cat, Tr($"「{ctx.Display(smr.transform)}」の Root Bone が未設定です。", $"{ctx.Display(smr.transform)} has no Root Bone."),
                    Tr("見えている範囲（Bounds）の計算がずれて、カメラの端で消えることがあります。Hips などを指定してください。", "Use a bone such as Hips to keep the mesh visible near the edge of the screen."), smr.transform);
            }
        }

        /// <summary>ウェイトが 0 より大きい頂点を持つボーンの番号。読めないときは null。</summary>
        private static HashSet<int> WeightedBoneIndices(Mesh mesh)
        {
            try
            {
                var set = new HashSet<int>();
                var weights = mesh.GetAllBoneWeights();
                foreach (var w in weights)
                    if (w.weight > 0f) set.Add(w.boneIndex);
                return weights.Length > 0 ? set : null;
            }
            catch
            {
                return null;
            }
        }

        private static void CheckBounds(CheckContext ctx, SkinnedMeshRenderer smr)
        {
            if (!smr.enabled || !smr.gameObject.activeInHierarchy || smr.updateWhenOffscreen ||
                smr.forceRenderingOff || smr.sharedMesh.vertexCount == 0 || smr.bones.Any(t => !t)) return;
            var bounds = smr.localBounds;
            // BakeMesh(true) yields vertices in renderer local space; false would include the
            // renderer scale again. The culling bounds are relative to the root bone when present.
            var worldToBounds = (smr.rootBone ? smr.rootBone : smr.transform).worldToLocalMatrix;
            var toBounds = worldToBounds * smr.transform.localToWorldMatrix;
            // Each matrix row gives the local units per world metre along a face normal.
            // Expand adds to the full size, so 1 cm keeps a 5 mm tolerance on each side.
            float Units(int axis) => ((Vector3)worldToBounds.GetRow(axis)).magnitude;
            bounds.Expand(new Vector3(Units(0), Units(1), Units(2)) * 0.01f);
            var baked = new Mesh();
            try
            {
                smr.BakeMesh(baked, true);
                int outside = 0;
                foreach (var v in baked.vertices)
                    if (!bounds.Contains(toBounds.MultiplyPoint3x4(v))) outside++;
                if (outside > 0)
                    ctx.AddOnCopy(CheckSeverity.Info, Cat,
                        Tr($"「{ctx.Display(smr.transform)}」で初期姿勢の頂点 {outside} 個が Bounds の外にあります。",
                            $"{ctx.Display(smr.transform)} has {outside} vertices outside its bounds in the initial pose."),
                        Tr("近づくと衣装が消える場合は、Root Bone と MA Mesh Settings の Bounds を確認してください。",
                            "If the outfit disappears up close, check Root Bone and MA Mesh Settings bounds."), smr.transform);
            }
            finally { Object.DestroyImmediate(baked); }
        }

        private static void CheckTextures(CheckContext ctx, HashSet<Material> materials)
        {
            var uncompressed = new List<Texture>();
            var noMip = new List<Texture>();
            var readable = new List<Texture>();
            var huge = new List<Texture>();
            var notNormal = new List<Texture>();
            var seen = new HashSet<Texture>();

            foreach (var m in materials)
            {
                foreach (var prop in m.GetTexturePropertyNames())
                {
                    if (!(m.GetTexture(prop) is Texture2D tex) || !seen.Add(tex)) continue;
                    var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex)) as TextureImporter;
                    if (importer == null) continue;

                    if (importer.mipmapEnabled && !importer.streamingMipmaps)
                        ctx.AddAsset(CheckSeverity.Error, Cat,
                            Tr($"「{tex.name}」は Mip Map が有効ですが Streaming Mip Maps がオフです。",
                                $"{tex.name} has mipmaps but Streaming Mip Maps is off."),
                            Tr("SDK の検証でエラーになります。画像の Import Settings で Streaming Mip Maps を有効にして Apply を押してください。",
                                "The SDK rejects this setting. Enable Streaming Mip Maps in Import Settings and apply."), tex);

                    int size = Mathf.Max(tex.width, tex.height);
                    if (importer.textureCompression == TextureImporterCompression.Uncompressed && size >= 512) uncompressed.Add(tex);
                    if (!importer.mipmapEnabled && importer.textureType != TextureImporterType.GUI) noMip.Add(tex);
                    if (importer.isReadable) readable.Add(tex);
                    if (importer.maxTextureSize > 2048 && size > 2048) huge.Add(tex);
                    bool isNormalSlot = prop.IndexOf("Bump", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        prop.IndexOf("Normal", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isNormalSlot && importer.textureType != TextureImporterType.NormalMap) notNormal.Add(tex);
                }
            }

            ctx.Report.AddMetric(Tr("テクスチャ数（ユニーク）", "Unique textures"), seen.Count.ToString());
            Report(ctx, notNormal, CheckSeverity.Warn, Tr("ノーマルマップの枠に、Texture Type が Normal map でないテクスチャが入っています", "Normal map slots contain regular textures"),
                Tr("陰影がおかしくなります。テクスチャの Texture Type を Normal map にしてください。", "Set Texture Type to Normal map."));
            Report(ctx, uncompressed, CheckSeverity.Warn, Tr("圧縮されていないテクスチャがあります", "Uncompressed textures found"),
                Tr("テクスチャメモリを大きく使います。Compression を Normal Quality 以上の圧縮にしてください。", "Use Normal Quality compression or higher."));
            Report(ctx, huge, CheckSeverity.Info, Tr("2048px を超えるテクスチャがあります", "Textures larger than 2048 px"),
                Tr("見た目に差が出ない範囲で Max Size を 2048 以下にすると、テクスチャメモリを節約できます。", "Consider Max Size 2048 where quality permits."));
            Report(ctx, noMip, CheckSeverity.Info, Tr("Mip Map が無効なテクスチャがあります", "Mip maps are disabled"),
                Tr("遠くから見たときにちらつきます。Generate Mip Maps を有効にしてください。", "Enable Generate Mip Maps to reduce flicker at a distance."));
            Report(ctx, readable, CheckSeverity.Info, Tr("Read/Write が有効なテクスチャがあります", "Read/Write is enabled"),
                Tr("メモリを余分に使います。スクリプトで読む必要がなければ Read/Write をオフにしてください。", "Turn it off unless a script reads the texture."));
        }

        private static void Report(CheckContext ctx, List<Texture> list, CheckSeverity severity, string message, string hint)
        {
            if (list.Count == 0) return;
            ctx.AddAsset(severity, Cat, Tr($"{message}（{list.Count} 枚）: {AvatarPaths.Summarize(list.Select(t => t.name), 4)}", $"{message} ({list.Count}) — {AvatarPaths.Summarize(list.Select(t => t.name), 4)}"), hint, list[0]);
        }
    }
}

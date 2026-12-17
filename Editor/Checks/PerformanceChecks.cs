using System;
using UnityEngine;
using VRC.SDKBase.Validation;
using VRC.SDKBase.Validation.Performance;
using VRC.SDKBase.Validation.Performance.Stats;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>
    /// VRChat SDK の公式ロジックで PC / Quest のパフォーマンスランクを計算する。
    /// 上限値は SDK が持つ公式の値（GetStatLevelForRating）をそのまま表示し、ツール側では持たない。
    /// NDMF を適用したコピーで数えるため、Modular Avatar などの結果を反映した値になる。
    /// </summary>
    public static class PerformanceChecks
    {
        private const string Cat = CheckCategory.Performance;

        private class Row
        {
            public AvatarPerformanceCategory Category;
            public string Label;
            public Func<AvatarPerformanceStats, string> Value;
            public Func<AvatarPerformanceStatsLevel, string> Limit;
            public string Hint;
        }

        private static string N(int? v) => v.HasValue ? v.Value.ToString("N0") : "-";
        private static string B(bool? v) => v.HasValue ? (v.Value ? Tr("あり", "Yes") : Tr("なし", "No")) : "-";
        private static string Size(Bounds b) => $"{b.size.x:0.#}×{b.size.y:0.#}×{b.size.z:0.#} m";

        private static Row[] Rows => new[]
        {
            new Row { Category = AvatarPerformanceCategory.PolyCount, Label = Tr("ポリゴン数", "Polygons"), Value = s => N(s.polyCount), Limit = l => l.polyCount.ToString("N0"),
                Hint = Tr("Avatar Optimizer などで見えない部分を削るか、ポリゴン数の少ない衣装・髪に替えてください。", "Remove hidden geometry or try less detailed clothing or hair.") },
            new Row { Category = AvatarPerformanceCategory.AABB, Label = Tr("大きさ（Bounds）", "Bounds"), Value = s => s.aabb.HasValue ? Size(s.aabb.Value) : "-", Limit = l => Size(l.aabb),
                Hint = Tr("遠くに置いたオブジェクトやパーティクルが範囲を広げていないか確認してください。", "Check for distant objects or particles expanding the bounds.") },
            new Row { Category = AvatarPerformanceCategory.TextureMegabytes, Label = Tr("テクスチャメモリ", "Texture memory"), Value = s => s.textureMegabytes.HasValue ? $"{s.textureMegabytes.Value:0.0} MB" : "-", Limit = l => $"{l.textureMegabytes:0} MB",
                Hint = Tr("テクスチャの Max Size を下げるか、圧縮を有効にしてください。", "Reduce texture Max Size or enable compression.") },
            new Row { Category = AvatarPerformanceCategory.SkinnedMeshCount, Label = "Skinned Mesh", Value = s => N(s.skinnedMeshCount), Limit = l => l.skinnedMeshCount.ToString(),
                Hint = Tr("Avatar Optimizer の Merge Skinned Mesh などでメッシュをまとめてください。", "Combine meshes with Merge Skinned Mesh in Avatar Optimizer.") },
            new Row { Category = AvatarPerformanceCategory.MeshCount, Label = "Mesh", Value = s => N(s.meshCount), Limit = l => l.meshCount.ToString(),
                Hint = Tr("動かないメッシュはまとめるか、Skinned Mesh に統合してください。", "Combine static meshes or merge them into a skinned mesh.") },
            new Row { Category = AvatarPerformanceCategory.MaterialCount, Label = Tr("マテリアルスロット", "Material slots"), Value = s => N(s.materialCount), Limit = l => l.materialCount.ToString(),
                Hint = Tr("テクスチャをアトラス化してマテリアルをまとめると減らせます。", "Use a texture atlas to combine materials.") },
            new Row { Category = AvatarPerformanceCategory.PhysBoneComponentCount, Label = "PhysBone", Value = s => s.physBone.HasValue ? s.physBone.Value.componentCount.ToString() : "-", Limit = l => l.physBone.componentCount.ToString(),
                Hint = Tr("同じ髪の束などは 1 つの PhysBone にまとめてください（Multi Child Type を活用）。", "Group related hair strands under one PhysBone with Multi Child Type.") },
            new Row { Category = AvatarPerformanceCategory.PhysBoneTransformCount, Label = Tr("PhysBone 影響 Transform", "Affected transforms"), Value = s => s.physBone.HasValue ? s.physBone.Value.transformCount.ToString() : "-", Limit = l => l.physBone.transformCount.ToString(),
                Hint = Tr("揺らす必要のないボーンを Ignore Transforms に入れてください。", "Add non-moving bones to Ignore Transforms.") },
            new Row { Category = AvatarPerformanceCategory.PhysBoneColliderCount, Label = "PhysBone Collider", Value = s => s.physBone.HasValue ? s.physBone.Value.colliderCount.ToString() : "-", Limit = l => l.physBone.colliderCount.ToString(),
                Hint = Tr("使われていないコライダーを削除してください。", "Remove unused colliders.") },
            new Row { Category = AvatarPerformanceCategory.PhysBoneCollisionCheckCount, Label = Tr("PhysBone 衝突判定数", "PhysBone collisions"), Value = s => s.physBone.HasValue ? s.physBone.Value.collisionCheckCount.ToString() : "-", Limit = l => l.physBone.collisionCheckCount.ToString(),
                Hint = Tr("各 PhysBone に登録するコライダーを必要なものだけにしてください。", "Keep only the colliders each PhysBone needs.") },
            new Row { Category = AvatarPerformanceCategory.ContactCount, Label = "Contact", Value = s => N(s.contactCount), Limit = l => l.contactCount.ToString(),
                Hint = Tr("自分だけが使う Receiver は Local Only にすると数に入りません。", "Use Local Only for receivers that only affect you.") },
            new Row { Category = AvatarPerformanceCategory.ConstraintsCount, Label = "Constraint", Value = s => N(s.constraintsCount), Limit = l => l.constraintsCount.ToString(),
                Hint = Tr("不要な Constraint を削除してください。", "Remove unused constraints.") },
            new Row { Category = AvatarPerformanceCategory.ConstraintDepth, Label = Tr("Constraint の深さ", "Constraint depth"), Value = s => N(s.constraintDepth), Limit = l => l.constraintDepth.ToString(),
                Hint = Tr("Constraint 同士の依存の連鎖を短くしてください。", "Shorten constraint dependency chains.") },
            new Row { Category = AvatarPerformanceCategory.AnimatorCount, Label = "Animator", Value = s => N(s.animatorCount), Limit = l => l.animatorCount.ToString(),
                Hint = Tr("ルート以外の Animator を減らしてください。", "Reduce Animators outside the root.") },
            new Row { Category = AvatarPerformanceCategory.BoneCount, Label = Tr("ボーン", "Bones"), Value = s => N(s.boneCount), Limit = l => l.boneCount.ToString(),
                Hint = Tr("Avatar Optimizer などで使われていないボーンを削除してください。", "Remove unused bones with Avatar Optimizer.") },
            new Row { Category = AvatarPerformanceCategory.LightCount, Label = "Light", Value = s => N(s.lightCount), Limit = l => l.lightCount.ToString(),
                Hint = Tr("アバターに付いた Light は負荷が大きく、PC で 2 個以上は Very Poor です。不要なら削除してください。", "Remove unnecessary avatar lights.") },
            new Row { Category = AvatarPerformanceCategory.ParticleSystemCount, Label = "Particle System", Value = s => N(s.particleSystemCount), Limit = l => l.particleSystemCount.ToString(),
                Hint = Tr("使っていないパーティクルを削除してください。", "Remove unused particle systems.") },
            new Row { Category = AvatarPerformanceCategory.ParticleTotalCount, Label = Tr("パーティクル最大数", "Max particles"), Value = s => N(s.particleTotalCount), Limit = l => l.particleTotalCount.ToString("N0"),
                Hint = Tr("各 Particle System の Max Particles を下げてください。", "Lower Max Particles in each system.") },
            new Row { Category = AvatarPerformanceCategory.ParticleMaxMeshPolyCount, Label = Tr("メッシュパーティクルのポリゴン", "Particle polygons"), Value = s => N(s.particleMaxMeshPolyCount), Limit = l => l.particleMaxMeshPolyCount.ToString("N0"),
                Hint = Tr("パーティクルに使うメッシュを軽くするか、Max Particles を下げてください。", "Use lighter particle meshes or lower Max Particles.") },
            new Row { Category = AvatarPerformanceCategory.ParticleTrailsEnabled, Label = Tr("パーティクルの Trails", "Particle trails"), Value = s => B(s.particleTrailsEnabled), Limit = l => l.particleTrailsEnabled ? Tr("可", "Allowed") : Tr("不可", "Blocked"),
                Hint = Tr("Particle System の Trails モジュールをオフにしてください。", "Disable the Trails module.") },
            new Row { Category = AvatarPerformanceCategory.ParticleCollisionEnabled, Label = Tr("パーティクルの Collision", "Particle collisions"), Value = s => B(s.particleCollisionEnabled), Limit = l => l.particleCollisionEnabled ? Tr("可", "Allowed") : Tr("不可", "Blocked"),
                Hint = Tr("Particle System の Collision モジュールをオフにしてください。", "Disable the Collision module.") },
            new Row { Category = AvatarPerformanceCategory.TrailRendererCount, Label = "Trail Renderer", Value = s => N(s.trailRendererCount), Limit = l => l.trailRendererCount.ToString(),
                Hint = Tr("不要な Trail Renderer を削除してください。", "Remove unused Trail Renderers.") },
            new Row { Category = AvatarPerformanceCategory.LineRendererCount, Label = "Line Renderer", Value = s => N(s.lineRendererCount), Limit = l => l.lineRendererCount.ToString(),
                Hint = Tr("不要な Line Renderer を削除してください。", "Remove unused Line Renderers.") },
            new Row { Category = AvatarPerformanceCategory.ClothCount, Label = "Cloth", Value = s => N(s.clothCount), Limit = l => l.clothCount.ToString(),
                Hint = Tr("Cloth の代わりに PhysBone を使ってください。", "Try PhysBones for cloth motion.") },
            new Row { Category = AvatarPerformanceCategory.ClothMaxVertices, Label = Tr("Cloth の頂点数", "Cloth vertices"), Value = s => N(s.clothMaxVertices), Limit = l => l.clothMaxVertices.ToString(),
                Hint = Tr("Cloth に使うメッシュの頂点を減らしてください。", "Reduce the vertex count of the cloth mesh.") },
            new Row { Category = AvatarPerformanceCategory.PhysicsColliderCount, Label = "Physics Collider", Value = s => N(s.physicsColliderCount), Limit = l => l.physicsColliderCount.ToString(),
                Hint = Tr("Rigidbody 用の Collider を減らしてください。", "Reduce Rigidbody colliders.") },
            new Row { Category = AvatarPerformanceCategory.PhysicsRigidbodyCount, Label = "Rigidbody", Value = s => N(s.physicsRigidbodyCount), Limit = l => l.physicsRigidbodyCount.ToString(),
                Hint = Tr("不要な Rigidbody を削除してください。", "Remove unused Rigidbodies.") },
            new Row { Category = AvatarPerformanceCategory.AudioSourceCount, Label = "Audio Source", Value = s => N(s.audioSourceCount), Limit = l => l.audioSourceCount.ToString(),
                Hint = Tr("不要な Audio Source を削除してください。", "Remove unused Audio Sources.") },
            new Row { Category = AvatarPerformanceCategory.RaycastCount, Label = "VRC Raycast", Value = s => N(s.raycastCount), Limit = l => l.raycastCount.ToString(),
                Hint = Tr("不要な VRC Raycast を削除してください。", "Remove unused VRC Raycasts.") },
        };

        public static readonly string[] RatingNames = { "-", "Excellent", "Good", "Medium", "Poor", "Very Poor" };

        public static string RatingName(PerformanceRating r) => RatingNames[Mathf.Clamp((int)r, 0, RatingNames.Length - 1)];

        public static void Run(CheckContext ctx)
        {
            var name = ctx.OriginalDescriptor.Name ?? ctx.Original.name;
            bool mobile = ctx.Report.Platform == AvatarPlatform.Quest;
            var rating = Evaluate(ctx, name, mobile);
            if (mobile) ctx.Report.QuestRating = rating;
            else ctx.Report.PcRating = rating;
            ctx.Report.AddMetric(Tr("パフォーマンス（SDK 判定）", "Performance (SDK)"), ctx.Report.RatingSummary);
        }

        private static string Evaluate(CheckContext ctx, string avatarName, bool mobile)
        {
            string platform = mobile ? "Quest" : "PC";
            AvatarPerformanceStats stats;
            try
            {
                // The command-line entry point can run before the SDK's first editor update.
                if (Application.isBatchMode) AvatarPerformanceStats.Initialize();
                stats = new AvatarPerformanceStats(mobile);
                AvatarPerformance.CalculatePerformanceStats(avatarName, ctx.Copy, stats, mobile);
            }
            catch (Exception e)
            {
                ctx.Report.Add(CheckSeverity.Warn, Cat, Tr($"{platform} のパフォーマンス計算で SDK が例外を出しました: {e.Message}", $"The SDK could not rate {platform} performance. {e.Message}"),
                    Tr("SDK を最新版に更新してから再度検査してください。", "Update the SDK and try again."));
                return "-";
            }

            var overall = stats.GetPerformanceRatingForCategory(AvatarPerformanceCategory.Overall);
            var levels = new AvatarPerformanceStatsLevel[4];
            for (int i = 0; i < 4; i++)
            {
                levels[i] = AvatarPerformanceStats.GetStatLevelForRating((PerformanceRating)(i + 1), mobile);
            }

            foreach (var row in Rows)
            {
                var rating = stats.GetPerformanceRatingForCategory(row.Category);
                if (rating == PerformanceRating.None) continue;
                // モバイルで無効な項目（常に 0）は省く
                if (mobile && IsDisabledOnMobile(row.Category)) continue;

                ctx.Report.Performance.Add(new PerfRow
                {
                    platform = platform,
                    category = row.Category.ToString(),
                    label = row.Label,
                    value = row.Value(stats),
                    rating = RatingName(rating),
                    hint = rating == PerformanceRating.VeryPoor ? row.Hint : null,
                    excellent = levels[0] != null ? row.Limit(levels[0]) : "-",
                    good = levels[1] != null ? row.Limit(levels[1]) : "-",
                    medium = levels[2] != null ? row.Limit(levels[2]) : "-",
                    poor = levels[3] != null ? row.Limit(levels[3]) : "-",
                });
            }

            string overallName = RatingName(overall);
            if (overall == PerformanceRating.VeryPoor)
            {
                ctx.Report.Add(CheckSeverity.Warn, Cat,
                    mobile
                        ? Tr("[Quest] 総合ランクが Very Poor です。Quest ではほかの人から既定で表示されません（フォールバックアバターになります）。", "[Quest] Very Poor. Others may see a fallback avatar by default.")
                        : Tr("[PC] 総合ランクが Very Poor です。表示設定によってはほかの人から非表示にされます。", "[PC] Very Poor. Other users' settings may hide this avatar."),
                    null);
            }

            CheckHardLimits(ctx, stats);
            return overallName;
        }

        private static bool IsDisabledOnMobile(AvatarPerformanceCategory c)
        {
            return c == AvatarPerformanceCategory.LightCount || c == AvatarPerformanceCategory.ClothCount ||
                   c == AvatarPerformanceCategory.ClothMaxVertices || c == AvatarPerformanceCategory.PhysicsColliderCount ||
                   c == AvatarPerformanceCategory.PhysicsRigidbodyCount || c == AvatarPerformanceCategory.AudioSourceCount;
        }

        /// <summary>ランクとは別の、SDK が持つ超えられない上限。</summary>
        private static void CheckHardLimits(CheckContext ctx, AvatarPerformanceStats s)
        {
            void Check(int? value, int limit, string label)
            {
                if (value.HasValue && value.Value > limit)
                {
                    ctx.Report.Add(CheckSeverity.Error, Cat, Tr($"{label}が {value.Value} 個あり、VRChat の上限 {limit} 個を超えています。", $"{label} count {value.Value} exceeds the limit of {limit}."),
                        Tr("上限を超えた分は動作しません。数を減らしてください。", "Reduce the count to keep the remaining components working."));
                }
            }
            Check(s.physBone?.componentCount, AvatarValidation.MAX_AVD_PHYSBONES_PER_AVATAR, "PhysBone ");
            Check(s.physBone?.colliderCount, AvatarValidation.MAX_AVD_COLLIDERS_PER_AVATAR, "PhysBone Collider ");
            Check(s.contactCompleteCount, AvatarValidation.MAX_AVD_CONTACTS_PER_AVATAR, "Contact ");
            Check(s.constraintsCount, AvatarValidation.MAX_AVD_CONSTRAINTS_PER_AVATAR, "Constraint ");
            Check(s.raycastCount, AvatarValidation.MAX_RAYCAST_COMPONENTS_PER_AVATAR, "VRC Raycast ");
        }
    }
}

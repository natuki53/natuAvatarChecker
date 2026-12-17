using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>Descriptor・リグ・視点・Viseme・Eye Look・EditorOnly など、元のアバターの基本設定を確認する。</summary>
    public static class BasicChecks
    {
        private const string Cat = CheckCategory.Basic;

        public static void Run(CheckContext ctx)
        {
            var root = ctx.Original;
            var descriptor = ctx.OriginalDescriptor;

            CheckDescriptor(ctx, root, descriptor);
            CheckRootPlacement(ctx, root);
            var animator = CheckRig(ctx, root);
            CheckViewPosition(ctx, root, descriptor, animator);
            CheckViseme(ctx, descriptor);
            CheckEyeLook(ctx, descriptor, animator);
            CheckEditorOnly(ctx, root, descriptor);
        }

        private static void CheckDescriptor(CheckContext ctx, GameObject root, VRCAvatarDescriptor descriptor)
        {
            var all = root.GetComponentsInChildren<VRCAvatarDescriptor>(true);
            if (all.Length > 1)
            {
                foreach (var d in all.Where(d => d != descriptor))
                {
                    ctx.AddOnOriginal(CheckSeverity.Error, Cat, Tr($"アバターの中に VRCAvatarDescriptor がもう 1 つあります: {ctx.Display(d.transform)}", $"Extra VRCAvatarDescriptor found at {ctx.Display(d.transform)}."),
                        Tr("アバター 1 体につき Descriptor は 1 つだけにしてください。子オブジェクト側を削除します。", "Keep one descriptor on the avatar root and remove the nested descriptor."), d.transform);
                }
            }
            if (string.IsNullOrWhiteSpace(descriptor.Name))
            {
                ctx.Report.Add(CheckSeverity.Info, Cat, Tr("Descriptor のアバター名（Name）が未入力です。", "The descriptor name is empty."),
                    Tr("アップロード画面での名前とは別ですが、入れておくとツール上で見分けやすくなります。", "A name helps identify the avatar in tools and can differ from the upload name."), "");
            }
        }

        private static void CheckRootPlacement(CheckContext ctx, GameObject root)
        {
            var t = root.transform;
            if (t.parent != null)
            {
                ctx.AddOnOriginal(CheckSeverity.Warn, Cat, Tr($"アバターのルートが「{t.parent.name}」の子になっています。", $"The avatar is parented to {t.parent.name}."),
                    Tr("親の位置・回転・スケールがアップロード後の見た目に反映されません。アバターはシーンの最上位に置いてください。", "Move the avatar to the scene root. Parent transforms do not carry over to upload."), t);
            }
            if (Quaternion.Angle(t.localRotation, Quaternion.identity) > 0.5f)
            {
                var issue = ctx.AddOnOriginal(CheckSeverity.Warn, Cat, Tr($"アバターのルートが回転しています {t.localEulerAngles}。", $"Avatar root rotation is {t.localEulerAngles}."),
                    Tr("視点や当たり判定の向きがずれる原因になります。ルートの Rotation を (0, 0, 0) にしてください。", "Set root Rotation to (0, 0, 0) to align the viewpoint and collisions."), t);
                issue.fix = RootFix.Rotation;
            }
            var s = t.localScale;
            if (Mathf.Abs(s.x - s.y) > 1e-3f || Mathf.Abs(s.y - s.z) > 1e-3f)
            {
                ctx.AddOnOriginal(CheckSeverity.Warn, Cat, Tr($"アバターのルートのスケールが縦横で異なります（{s}）。", $"The root has non-uniform scale ({s})."),
                    Tr("揺れものや当たり判定が歪みます。X・Y・Z を同じ値にしてください。", "Use the same X, Y and Z scale to avoid distortion."), t);
            }
        }

        private static Animator CheckRig(CheckContext ctx, GameObject root)
        {
            var animator = root.GetComponent<Animator>();
            bool hasAvatar = animator != null && animator.avatar != null;
            bool isHuman = hasAvatar && animator.avatar.isHuman;

            if (!hasAvatar)
            {
                ctx.AddOnOriginal(CheckSeverity.Error, Cat, Tr("ルートに Animator（Avatar 設定あり）がありません。", "The root needs an Animator with an Avatar."),
                    Tr("ルートに Animator を追加し、モデルの Avatar を設定してください。", "Add an Animator to the root and assign the model's Avatar."), root.transform);
            }
            else if (!isHuman)
            {
                ctx.AddOnOriginal(CheckSeverity.Error, Cat, Tr("Avatar が Humanoid ではありません。", "The rig is not Humanoid."),
                    Tr("モデル（FBX）の Rig タブで Animation Type を Humanoid にしてください。", "Set Animation Type to Humanoid in the model's Rig tab."), root.transform);
            }
            else if (!animator.avatar.isValid)
            {
                ctx.AddOnOriginal(CheckSeverity.Error, Cat, Tr("Humanoid の Avatar が無効です。", "The Humanoid Avatar is invalid."),
                    Tr("モデルの Rig > Configure で必須ボーンの割り当てを確認してください。", "Check required bone mappings under Rig > Configure."), root.transform);
            }
            ctx.Report.AddMetric(Tr("リグ", "Rig"), isHuman ? $"Humanoid（{animator.avatar.name}）" : hasAvatar ? "Generic" : Tr("なし", "None"));
            return isHuman ? animator : null;
        }

        private static void CheckViewPosition(CheckContext ctx, GameObject root, VRCAvatarDescriptor descriptor, Animator animator)
        {
            var view = descriptor.ViewPosition;
            ctx.Report.AddMetric("ViewPosition", $"({view.x:0.###}, {view.y:0.###}, {view.z:0.###})");
            if (view == Vector3.zero)
            {
                ctx.AddOnOriginal(CheckSeverity.Warn, Cat, Tr("ViewPosition が初期値 (0, 0, 0) のままです。", "ViewPosition is still (0, 0, 0)."),
                    Tr("Descriptor の View > Edit で、両目の間の少し前に合わせてください。", "Use View > Edit in the descriptor to position it just in front of the eyes."), root.transform);
                return;
            }
            if (animator == null) return;

            var left = animator.GetBoneTransform(HumanBodyBones.LeftEye);
            var right = animator.GetBoneTransform(HumanBodyBones.RightEye);
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            Vector3? eyes = null;
            string basis;
            if (left != null && right != null)
            {
                eyes = root.transform.InverseTransformPoint((left.position + right.position) * 0.5f);
                basis = Tr("両目の中間", "midpoint between eyes");
            }
            else if (head != null)
            {
                basis = Tr("Head ボーン", "Head bone");
                var h = root.transform.InverseTransformPoint(head.position);
                if (Mathf.Abs(view.y - h.y) > 0.25f)
                {
                    ctx.AddOnOriginal(CheckSeverity.Warn, Cat, Tr($"ViewPosition の高さ {view.y:0.###} が {basis}（{h.y:0.###}）から大きく離れています。", $"ViewPosition height {view.y:0.###} is far from the {basis} ({h.y:0.###})."),
                        Tr("Descriptor の View > Edit で目の高さに合わせてください。", "Set ViewPosition to eye level using View > Edit."), root.transform);
                }
                return;
            }
            else
            {
                return;
            }

            var e = eyes.Value;
            float dist = Vector3.Distance(view, e);
            ctx.Report.AddMetric(Tr("ViewPosition と目の距離", "Eye distance to ViewPosition"), $"{dist * 100f:0.0} cm（{basis}）");
            if (dist > 0.06f)
            {
                ctx.AddOnOriginal(CheckSeverity.Warn, Cat, Tr($"ViewPosition が{basis}から {dist * 100f:0.0} cm 離れています。", $"Distance from the {basis} to ViewPosition is {dist * 100f:0.0} cm."),
                    Tr("視点がずれると、鏡で自分の目線が合わなかったり手の位置が狂ったりします。View > Edit で目の間に合わせてください。", "Use View > Edit to align the viewpoint between the eyes."), root.transform);
            }
            else if (view.z < e.z - 0.01f)
            {
                ctx.AddOnOriginal(CheckSeverity.Warn, Cat, Tr("ViewPosition が目より後ろにあります。", "ViewPosition is behind the eyes."),
                    Tr("顔の内側が視界に映り込むことがあります。目の位置か、少し前に出してください。", "Move the viewpoint slightly forward to keep the face out of view."), root.transform);
            }
        }

        private static readonly string[] VisemeNames =
        {
            "sil", "PP", "FF", "TH", "DD", "kk", "CH", "SS", "nn", "RR", "aa", "E", "ih", "oh", "ou",
        };

        private static void CheckViseme(CheckContext ctx, VRCAvatarDescriptor d)
        {
            ctx.Report.AddMetric(Tr("リップシンク", "Lip sync"), d.lipSync.ToString());
            switch (d.lipSync)
            {
                case VRC_AvatarDescriptor.LipSyncStyle.Default:
                    ctx.Report.Add(CheckSeverity.Info, Cat, Tr("リップシンクが Default（自動検出）のままです。", "Lip sync is set to Default (auto detect)."),
                        Tr("口が動かない場合は Descriptor の LipSync を Viseme Blend Shape にして、口のメッシュを指定してください。", "If the mouth stays still, select Viseme Blend Shape and assign the face mesh."), "");
                    break;
                case VRC_AvatarDescriptor.LipSyncStyle.VisemeBlendShape:
                {
                    var smr = d.VisemeSkinnedMesh;
                    if (smr == null || smr.sharedMesh == null)
                    {
                        ctx.Report.Add(CheckSeverity.Error, Cat, Tr("リップシンクが Viseme Blend Shape ですが、Face Mesh が設定されていません。", "Viseme Blend Shape has no Face Mesh."),
                            Tr("Descriptor の LipSync > Face Mesh に顔（Body など）のメッシュを指定してください。", "Assign the face mesh under LipSync > Face Mesh."), "");
                        return;
                    }
                    var names = d.VisemeBlendShapes ?? new string[0];
                    var missing = new List<string>();
                    for (int i = 0; i < VisemeNames.Length; i++)
                    {
                        var shape = i < names.Length ? names[i] : null;
                        if (string.IsNullOrEmpty(shape) || smr.sharedMesh.GetBlendShapeIndex(shape) < 0)
                        {
                            missing.Add($"{VisemeNames[i]}{(string.IsNullOrEmpty(shape) ? "" : $"（{shape}）")}");
                        }
                    }
                    if (missing.Count > 0)
                    {
                        ctx.AddOnOriginal(CheckSeverity.Warn, Cat,
                            Tr($"Viseme のうち {missing.Count} 個が未設定か、メッシュにないシェイプキーです: {AvatarPaths.Summarize(missing, 6)}", $"{missing.Count} missing or unassigned visemes including {AvatarPaths.Summarize(missing, 6)}."),
                            Tr("Descriptor の LipSync で Auto Detect を押すか、各 Viseme にシェイプキーを割り当ててください。", "Choose Auto Detect or assign each viseme manually."), smr.transform);
                    }
                    break;
                }
                case VRC_AvatarDescriptor.LipSyncStyle.JawFlapBone:
                    if (d.lipSyncJawBone == null)
                    {
                        ctx.Report.Add(CheckSeverity.Error, Cat, Tr("リップシンクが Jaw Flap Bone ですが、Jaw Bone が設定されていません。", "Jaw Flap Bone has no Jaw Bone."),
                            Tr("顎のボーンを指定するか、Viseme Blend Shape に切り替えてください。", "Assign the jaw bone or select Viseme Blend Shape."), "");
                    }
                    break;
                case VRC_AvatarDescriptor.LipSyncStyle.JawFlapBlendShape:
                    if (d.VisemeSkinnedMesh == null || string.IsNullOrEmpty(d.MouthOpenBlendShapeName) ||
                        d.VisemeSkinnedMesh.sharedMesh == null ||
                        d.VisemeSkinnedMesh.sharedMesh.GetBlendShapeIndex(d.MouthOpenBlendShapeName) < 0)
                    {
                        ctx.Report.Add(CheckSeverity.Error, Cat, Tr("リップシンクが Jaw Flap Blend Shape ですが、口を開くシェイプキーが見つかりません。", "Jaw Flap Blend Shape cannot find the mouth shape."),
                            Tr("Face Mesh と Jaw Flap Blend Shape の名前を確認してください。", "Check the Face Mesh and Jaw Flap Blend Shape name."), "");
                    }
                    break;
            }
        }

        private static void CheckEyeLook(CheckContext ctx, VRCAvatarDescriptor d, Animator animator)
        {
            var so = new SerializedObject(d);
            bool enabled = so.FindProperty("enableEyeLook")?.boolValue ?? false;
            if (!enabled)
            {
                bool hasEyes = animator != null &&
                               animator.GetBoneTransform(HumanBodyBones.LeftEye) != null &&
                               animator.GetBoneTransform(HumanBodyBones.RightEye) != null;
                ctx.Report.AddMetric("Eye Look", Tr("オフ", "Off"));
                if (hasEyes)
                {
                    ctx.Report.Add(CheckSeverity.Info, Cat, Tr("Eye Look がオフです（目ボーンはあります）。", "Eye bones exist but Eye Look is off."),
                        Tr("視線の動きやまばたきを VRChat に任せたい場合は、Descriptor の Eye Look を有効にしてください。", "Enable Eye Look for automatic gaze and blinking."), "");
                }
                return;
            }
            ctx.Report.AddMetric("Eye Look", Tr("オン", "On"));

            var left = so.FindProperty("customEyeLookSettings.leftEye")?.objectReferenceValue as Transform;
            var right = so.FindProperty("customEyeLookSettings.rightEye")?.objectReferenceValue as Transform;
            if (left == null || right == null)
            {
                ctx.Report.Add(CheckSeverity.Warn, Cat, Tr("Eye Look が有効ですが、左右の目のボーンが設定されていません。", "Eye Look is enabled but the eye bones are missing."),
                    Tr("Descriptor の Eye Look > Eyes に左右の目のボーンを指定してください。", "Assign both bones under Eye Look > Eyes."), "");
            }

            var eyelidType = so.FindProperty("customEyeLookSettings.eyelidType");
            // 0 = None, 1 = Bones, 2 = Blendshapes
            if (eyelidType != null && eyelidType.enumValueIndex == 2)
            {
                var mesh = so.FindProperty("customEyeLookSettings.eyelidsSkinnedMesh")?.objectReferenceValue as SkinnedMeshRenderer;
                var shapes = so.FindProperty("customEyeLookSettings.eyelidsBlendshapes");
                if (mesh == null || mesh.sharedMesh == null)
                {
                    ctx.Report.Add(CheckSeverity.Warn, Cat, Tr("まぶた（Eyelids）が Blendshapes ですが、メッシュが設定されていません。", "The eyelids use blend shapes but have no mesh."),
                        Tr("Descriptor の Eye Look > Eyelids にまばたき用のメッシュを指定してください。", "Assign the blinking mesh in Eye Look > Eyelids."), "");
                }
                else if (shapes != null)
                {
                    for (int i = 0; i < shapes.arraySize; i++)
                    {
                        int idx = shapes.GetArrayElementAtIndex(i).intValue;
                        if (idx >= mesh.sharedMesh.blendShapeCount)
                        {
                            ctx.AddOnOriginal(CheckSeverity.Warn, Cat, Tr("まぶたのシェイプキーの割り当てが、メッシュにない番号を指しています。", "An eyelid blend shape index is missing from the mesh."),
                                Tr("メッシュを差し替えた後によく起きます。Eyelids の Blink / Looking Up / Looking Down を選び直してください。", "Reselect Blink, Looking Up and Looking Down under Eyelids."), mesh.transform);
                            break;
                        }
                    }
                }
            }
        }

        private static void CheckEditorOnly(CheckContext ctx, GameObject root, VRCAvatarDescriptor d)
        {
            if (root.CompareTag("EditorOnly"))
            {
                ctx.AddOnOriginal(CheckSeverity.Error, Cat, Tr("アバターのルートに EditorOnly タグが付いています。", "The avatar root is tagged EditorOnly."),
                    Tr("アップロード時にアバター全体が取り除かれます。ルートのタグを Untagged に戻してください。", "Set it to Untagged to keep the avatar in the build."), root.transform).fix = RootFix.Tag;
                return;
            }

            var editorOnly = root.GetComponentsInChildren<Transform>(true)
                .Where(t => t != root.transform && t.CompareTag("EditorOnly"))
                .ToList();
            if (editorOnly.Count == 0) return;

            ctx.Report.AddMetric(Tr("EditorOnly オブジェクト", "EditorOnly objects"), editorOnly.Count.ToString());
            bool IsStripped(Transform t) => editorOnly.Any(e => AvatarPaths.IsUnder(t, e));

            // EditorOnly の中にあるボーンを、残るメッシュが使っていないか
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (IsStripped(smr.transform)) continue;
                var stripped = smr.bones.Where(b => b != null && IsStripped(b)).Select(b => b.name).Distinct().ToList();
                if (stripped.Count > 0)
                {
                    ctx.AddOnOriginal(CheckSeverity.Error, Cat,
                        Tr($"メッシュ「{smr.name}」が、EditorOnly で取り除かれるボーンを使っています: {AvatarPaths.Summarize(stripped, 3)}", $"Mesh {smr.name} uses bones stripped by EditorOnly, including {AvatarPaths.Summarize(stripped, 3)}."),
                        Tr("アップロード後にメッシュが崩れます。ボーンの EditorOnly タグを外すか、メッシュ側も EditorOnly にしてください。", "Remove the EditorOnly tag from these bones or also exclude the mesh."), smr.transform);
                }
            }

            if (d.VisemeSkinnedMesh != null && IsStripped(d.VisemeSkinnedMesh.transform))
            {
                ctx.AddOnOriginal(CheckSeverity.Error, Cat, Tr("リップシンクの Face Mesh が EditorOnly で取り除かれます。", "The lip sync mesh is removed by EditorOnly."),
                    Tr("Face Mesh かその親の EditorOnly タグを外してください。", "Check the EditorOnly tag on the face mesh and its parents."), d.VisemeSkinnedMesh.transform);
            }

            ctx.Report.Add(CheckSeverity.Info, Cat,
                Tr($"EditorOnly のオブジェクトが {editorOnly.Count} 個あり、アップロード時に取り除かれます: {AvatarPaths.Summarize(editorOnly.Select(t => t.name), 4)}", $"{editorOnly.Count} EditorOnly objects will be stripped, including {AvatarPaths.Summarize(editorOnly.Select(t => t.name), 4)}."),
                Tr("意図したものなら問題ありません。", "No change needed if intentional."), AvatarPaths.RelativePath(root.transform, editorOnly[0]));
        }
    }
}

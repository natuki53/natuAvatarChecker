using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3A.Editor;
using VRC.SDKBase.Editor;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    // Only the VRChat client resolves SDK proxy clips to its built-in locomotion.
    internal static class LocalAvatarTest
    {
        internal static bool Busy { get; private set; }

        internal static bool CanTest(GameObject target) =>
            target && target.activeInHierarchy && !EditorUtility.IsPersistent(target) &&
            target.scene.isLoaded && !EditorSceneManager.IsPreviewScene(target.scene) &&
            !PrefabStageUtility.GetPrefabStage(target) && target.GetComponent<VRCAvatarDescriptor>() &&
            !LightingLab.IsOpen && !EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling;

        internal static async void Run(GameObject target, AvatarPlatform? measure = null)
        {
            if (Busy || !CanTest(target)) return;
            string title = measure.HasValue ? Tr("ビルド容量", "Bundle size") : "VRChat Build & Test";
            Busy = true;
            try
            {
                if (!VRCSdkControlPanel.window)
                    EditorApplication.ExecuteMenuItem("VRChat SDK/Show Control Panel");
                if (!VRCSdkControlPanel.window ||
                    !VRCSdkControlPanel.TryGetBuilder<IVRCSdkAvatarBuilderApi>(out var builder) ||
                    (!measure.HasValue && !builder.SelectedAvatar))
                {
                    EditorUtility.DisplayDialog(title, Tr("SDK の Builder が未準備です。対象を選択してから再実行してください。",
                        "Select the avatar in the SDK Builder and try again."), "OK");
                    return;
                }
                if (builder.BuildState == SdkBuildState.Building || builder.UploadState == SdkUploadState.Uploading)
                {
                    EditorUtility.DisplayDialog(title, Tr("VRChat SDK が処理中です。", "The VRChat SDK is busy."), "OK");
                    return;
                }
                if (!measure.HasValue && builder.SelectedAvatar != target)
                {
                    builder.SelectAvatar(target);
                    EditorUtility.DisplayDialog(title, Tr("SDK の対象を変更しました。Builder の選択を確認して再実行してください。",
                        "Check the new selection in the SDK Builder and try again."), "OK");
                    return;
                }
                if (measure.HasValue && AvatarBuildSizes.PlatformFor(EditorUserBuildSettings.activeBuildTarget) != measure)
                {
                    EditorUtility.DisplayDialog(title, Tr(
                        $"検査対象は {measure} です。SDK の Builder で対象プラットフォームを確認してください。",
                        $"Select the matching platform for {measure} in the SDK Builder."), "OK");
                    return;
                }
                var platform = EditorUserBuildSettings.activeBuildTarget;
                if (!EditorUtility.DisplayDialog(title, Tr(
                    $"「{target.name}」を {platform} 向けにローカルビルドします。アップロードは行いません。\nSDK が Blueprint ID を割り当てる場合があります。",
                    $"Build {target.name} locally for {platform}? No upload will occur. The SDK may assign a Blueprint ID."),
                    measure.HasValue ? Tr("ビルドして計測", "Build to measure") : "Build & Test", Tr("キャンセル", "Cancel"))) return;
                if (!CanTest(target) || EditorUserBuildSettings.activeBuildTarget != platform ||
                    (!measure.HasValue && builder.SelectedAvatar != target)) return;
                AvatarBuildSizes.Watch(builder);
                if (measure.HasValue)
                {
                    await builder.Build(target);
                    return;
                }
                await builder.BuildAndTest(target);
                EditorUtility.DisplayDialog(title, Tr("ローカルビルドが完了しました。", "Local build completed."), "OK");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog(title, e.GetBaseException().Message, "OK");
            }
            finally { Busy = false; }
        }
    }
}

using UnityEditor;
using UnityEngine;

namespace VrcAvatarChecker
{
    /// <summary>メニューの入口（Tools メニュー・Hierarchy と Project の右クリック）。</summary>
    public static class AvatarCheckerMenu
    {
        private const string Root = "Tools/natuAvatarChecker/";
        public const string WindowMenuPath = Root + "検査ウィンドウを開く";
        public const string LightingLabMenuPath = Root + "Lighting Lab を開く（選択中のアバター）";
        internal const string PlayLabPath = Root + "Lighting Lab で Play（単体）";
        private const string QuickCheckPath = Root + "選択中のアバターをすぐ検査（Console に出力）";
        private const string HierarchyPath = "GameObject/natuAvatarChecker で検査";
        private const string ProjectPath = "Assets/natuAvatarChecker で検査";

        // Hierarchy の右クリック（GameObject メニューの優先度 0〜49 が右クリックにも出る）
        [MenuItem(HierarchyPath, false, 30)]
        private static void CheckFromHierarchy()
        {
            AvatarCheckerWindow.OpenWith(Selection.activeGameObject);
        }

        [MenuItem(HierarchyPath, true)]
        private static bool ValidateCheckFromHierarchy() => SelectedAvatar() != null;

        // Project の右クリック（プレハブ）
        [MenuItem(ProjectPath, false, 1000)]
        private static void CheckFromProject()
        {
            AvatarCheckerWindow.OpenWith(Selection.activeGameObject);
        }

        [MenuItem(ProjectPath, true)]
        private static bool ValidateCheckFromProject() =>
            Selection.activeGameObject != null && EditorUtility.IsPersistent(Selection.activeGameObject) && SelectedAvatar() != null;

        [MenuItem(LightingLabMenuPath, false, 20)]
        private static void OpenLightingLab()
        {
            LightingLab.Open(SelectedAvatar());
        }

        [MenuItem(LightingLabMenuPath, true)]
        private static bool ValidateOpenLightingLab() => SelectedAvatar() != null && !EditorApplication.isPlaying;

        [MenuItem(PlayLabPath, false, 22)]
        private static void OpenPlayLab() => LightingLab.OpenPlay(SelectedAvatar());

        [MenuItem(PlayLabPath, true)]
        private static bool ValidatePlayLab() => !EditorApplication.isPlayingOrWillChangePlaymode &&
            !LightingLab.IsOpen && SelectedAvatar() != null;

        /// <summary>ウィンドウを開かずに検査して、結果を Console とダイアログに出す。</summary>
        [MenuItem(QuickCheckPath, false, 40)]
        private static void QuickCheck()
        {
            var avatar = SelectedAvatar();
            AvatarCheckReport report;
            try
            {
                report = AvatarChecker.Run(avatar, null, new CheckOptions
                {
                    Warnings = CheckerPreferences.instance.warnings,
                    Progress = (label, t) => EditorUtility.DisplayProgressBar(AvatarCheckReport.ToolName, label, t),
                });
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            Debug.Log(report.ToText());
            EditorUtility.DisplayDialog(AvatarCheckReport.ToolName,
                $"判定: {report.Verdict}\nエラー {report.ErrorCount} / 警告 {report.WarnCount}\n{report.RatingSummary}\n\n詳細は Console を確認してください。",
                "OK");
        }

        [MenuItem(QuickCheckPath, true)]
        private static bool ValidateQuickCheck() => SelectedAvatar() != null && !EditorApplication.isPlaying;

        private static GameObject SelectedAvatar() => AvatarChecker.FindAvatarRoot(Selection.activeGameObject);
    }
}

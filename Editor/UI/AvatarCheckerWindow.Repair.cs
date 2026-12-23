using UnityEditor;
using UnityEngine;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    public partial class AvatarCheckerWindow
    {

        private void ReleaseCaptures()
        {
            if (report == null) return;
            foreach (var capture in report.Captures)
            {
                if (capture.texture != null) DestroyImmediate(capture.texture);
                if (capture.detailTexture != null) DestroyImmediate(capture.detailTexture);
            }
            report.Captures.Clear();
        }

        private void OnDisable()
        {
            ReleaseMonitor();
            DetachRadial();
            EditorApplication.delayCall -= RunCheck;
            ResetResults();
        }

        private void ResetResults()
        {
            ReleaseCaptures();
            expandSettings = onlyHeavy = false;
            expandedStat = null;
            checkedRoot = null;
            report = null;
            zoomCapture = null;
            tab = TabOverview;
            scroll = Vector2.zero;
            ResetIssueFilters();
        }

        private void DrawRepair(CheckItem item)
        {
            if (item.fix == RootFix.None) return;
            var root = checkedRoot;
            var preview = RootRepair.Preview(root, item.fix);
            if (preview == null)
            {
                GUILayout.Label(Tr("現在の対象には適用できません。", "Unavailable for this avatar."), UiStyles.Small);
                return;
            }
            GUILayout.Label(preview, UiStyles.BodyBold);
            if (!GUILayout.Button(Tr("変更内容を確認…", "Review changes…"), GUILayout.Height(23))) return;
            var source = report;
            EditorApplication.delayCall += () =>
            {
                if (!this || !root || root != target || report != source || running) return;
                var message = Tr($"シーン「{root.scene.name}」の「{root.name}」を変更します。\n\n{preview}\n\n変更後に再検査します。シーンは保存しません。編集メニューから取り消せます。", $"Update {root.name} in {root.scene.name}?\n\n{preview}\n\nChecks will run again. The scene will stay unsaved. Use Edit > Undo to revert.");
                if (!EditorUtility.DisplayDialog(Tr("アバターの設定を変更", "Change avatar settings"), message, Tr("変更して再検査", "Apply and recheck"), Tr("キャンセル", "Cancel"))) return;
                if (!RootRepair.Apply(root, item.fix, preview))
                {
                    ShowNotification(new GUIContent(Tr("対象が変わりました。再検査してください。", "Target changed. Please check again.")));
                    return;
                }
                RunCheck();
                SelectTab(TabOverview);
            };
        }
    }
}

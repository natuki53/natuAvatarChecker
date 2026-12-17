using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>
    /// 検査ウィンドウ。アバターをドラッグ＆ドロップして「検査する」を押すだけで使えるようにする。
    /// 結果は 概要 / 指摘一覧 / パフォーマンス / ライティング / セーフティ のタブで表示する。
    /// </summary>
    public partial class AvatarCheckerWindow : EditorWindow, IHasCustomMenu
    {
        public void AddItemsToMenu(GenericMenu menu) =>
            menu.AddItem(new GUIContent(CheckerPreferences.Tr("設定…", "Preferences…")), false, CheckerPreferences.Open);

        private static readonly string[] TabNames = { "概要", "指摘一覧", "パフォーマンス", "ライティング", "セーフティ" };
        private static readonly string[] EnglishTabs = { "Overview", "Issues", "Performance", "Lighting", "Safety" };
        public const int TabOverview = 0, TabIssues = 1, TabPerformance = 2, TabLighting = 3, TabFallback = 4;

        [SerializeField] private GameObject target;
        [SerializeField] private GameObject comparisonAvatar;
        [SerializeField] private string previewTargetId;
        [SerializeField] private string previewComparisonId;
        [SerializeField] private int tab;
        [SerializeField] private bool optNdmf = true;
        [SerializeField] private bool optLighting = true;
        [SerializeField] private bool optFallback = true;
        [SerializeField] private bool showError = true, showWarn = true, showInfo = true;
        [SerializeField] private int categoryFilter; // 0 = すべて
        [SerializeField] private string search = "";
        [SerializeField] private AvatarPlatform platformMode;
        private AvatarPlatform detected;
        private string detectionReason;
        [SerializeField] private bool envFoldout;

        [NonSerialized] private AvatarCheckReport report;
        [NonSerialized] private GameObject checkedRoot;
        [NonSerialized] private string zoomCapture;
        [NonSerialized] private bool running;
        private Vector2 scroll;

        public AvatarCheckReport Report => report;

        [MenuItem(AvatarCheckerMenu.WindowMenuPath, false, 0)]
        public static AvatarCheckerWindow Open()
        {
            var w = GetWindow<AvatarCheckerWindow>();
            w.titleContent = new GUIContent(AvatarCheckReport.ToolName, EditorGUIUtility.IconContent("d_Valid").image);
            w.minSize = new Vector2(460, 520);
            w.Show();
            return w;
        }

        public static AvatarCheckerWindow OpenWith(GameObject avatar)
        {
            var w = Open();
            w.SetTarget(avatar);
            return w;
        }

        public void SetTarget(GameObject go)
        {
            previewTargetId = null;
            previewComparisonId = null;
            var root = AvatarChecker.FindAvatarRoot(go);
            var next = root != null ? root : go;
            if (next != target || next == null)
            {
                ResetResults();
                comparisonAvatar = null;
                platformMode = AvatarPlatform.Auto;
            }
            target = next;
            detected = PlatformDetection.Resolve(target, AvatarPlatform.Auto, out detectionReason);
            Repaint();
        }

        // The studio unloads the source scenes. Keep the saved object's identity across Play reloads.
        internal void RememberPreviewTarget()
        {
            previewTargetId = target ? GlobalObjectId.GetGlobalObjectIdSlow(target).ToString() : null;
            previewComparisonId = comparisonAvatar ? GlobalObjectId.GetGlobalObjectIdSlow(comparisonAvatar).ToString() : null;
        }

        internal void RestorePreviewTarget()
        {
            var saved = previewTargetId;
            previewTargetId = null;
            var comparison = previewComparisonId;
            previewComparisonId = null;
            if (!comparisonAvatar && !string.IsNullOrEmpty(comparison) && GlobalObjectId.TryParse(comparison, out var otherId))
                comparisonAvatar = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(otherId) as GameObject;
            if (target || string.IsNullOrEmpty(saved) || !GlobalObjectId.TryParse(saved, out var id)) return;
            var restored = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as GameObject;
            if (!restored) return;
            target = restored;
            detected = PlatformDetection.Resolve(target, AvatarPlatform.Auto, out detectionReason);
            Repaint();
        }

        public void SelectTab(int index)
        {
            tab = Mathf.Clamp(index, 0, TabNames.Length - 1);
            if (tab == TabIssues) ResetIssueFilters();
            scroll = Vector2.zero;
            Repaint();
        }

        private void OnFocus()
        {
            if (!target || running || LightingLab.IsOpen) return;
            detected = PlatformDetection.Resolve(target, AvatarPlatform.Auto, out detectionReason);
            Repaint();
        }

        /// <summary>検査を実行する（OnGUI の外で呼ぶこと）。</summary>
        public void RunCheck()
        {
            if (target == null || running || EditorApplication.isPlayingOrWillChangePlaymode) return;
            running = true;
            try
            {
                var options = new CheckOptions
                {
                    Warnings = CheckerPreferences.instance.warnings,
                    Platform = platformMode,
                    ComparisonAvatar = comparisonAvatar,
                    ApplyNdmf = optNdmf,
                    CaptureLighting = optLighting,
                    CaptureFallback = optFallback,
                    Progress = (label, t) => EditorUtility.DisplayProgressBar(AvatarCheckReport.ToolName, label, t),
                };
                var root = AvatarChecker.FindAvatarRoot(target) ?? target;
                var next = AvatarChecker.Run(root, null, options);
                if (platformMode == AvatarPlatform.Auto)
                    detected = PlatformDetection.Resolve(root, AvatarPlatform.Auto, out detectionReason);
                ReleaseCaptures();
                checkedRoot = root;
                report = next;
                ResetIssueFilters();
                scroll = Vector2.zero;
                zoomCapture = null;
                if (tab != TabIssues) tab = TabOverview;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog(AvatarCheckReport.ToolName, Tr("検査中にエラーが起きました。\n", "Check failed.\n") + e.Message, "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                running = false;
                Repaint();
            }
        }

        private void OnEnable()
        {
            wantsMouseMove = true;
            titleContent = new GUIContent(AvatarCheckReport.ToolName, EditorGUIUtility.IconContent("d_Valid").image);
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.MouseMove) Repaint();
            if (report != null && (!checkedRoot || !target)) ResetResults();
            if (LightingLab.IsOpen)
            {
                DrawLabControls();
                return;
            }
            DrawTargetArea();
            if (report == null) return;
            DrawVerdictBar();
            DrawTabs();
            // 横スクロールは出さず、内容をウィンドウの幅に収める（縦スクロールバーの分を引く）
            scroll = EditorGUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
            EditorGUILayout.BeginVertical(GUILayout.Width(position.width - 16));
            GUILayout.Space(6);
            switch (tab)
            {
                case TabOverview: DrawOverview(); break;
                case TabIssues: DrawIssues(); break;
                case TabPerformance: DrawPerformance(); break;
                case TabLighting: DrawLighting(); break;
                case TabFallback: DrawFallback(); break;
            }
            GUILayout.Space(12);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndScrollView();
        }

        // ---- ヘッダーと対象の指定 ----

        private bool expandSettings;
        private string expandedStat;
        private bool onlyHeavy;

        private void DrawTargetArea()
        {
            GUILayout.Space(5);
            Pad(() =>
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(Tr("アバター", "Avatar"), GUILayout.Width(66));
                    EditorGUI.BeginChangeCheck();
                    var picked = (GameObject)EditorGUILayout.ObjectField(target, typeof(GameObject), true);
                    if (EditorGUI.EndChangeCheck()) SetTarget(picked);
                }
                bool valid = target && AvatarChecker.FindAvatarRoot(target);
                if (target && !valid) EditorGUILayout.HelpBox(Tr("VRC Avatar Descriptor なし", "No VRC Avatar Descriptor"), MessageType.Warning);
                if (valid)
                {
                    if (detected == AvatarPlatform.Auto)
                        detected = PlatformDetection.Resolve(target, AvatarPlatform.Auto, out detectionReason);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(Tr("検査対象", "Platform"), GUILayout.Width(66));
                        var mode = (AvatarPlatform)EditorGUILayout.Popup((int)platformMode,
                            new[] { Tr($"自動  /  {detected}（{detectionReason}）", $"Auto  /  {detected} ({detectionReason})"), "PC", "Quest" });
                        if (mode != platformMode)
                        {
                            platformMode = mode;
                            ResetResults();
                            GUIUtility.ExitGUI();
                        }
                    }
                }
                expandSettings = EditorGUILayout.Foldout(expandSettings, Tr("検査設定", "Check options"), true);
                if (expandSettings)
                {
                    using (new EditorGUI.IndentLevelScope())
                    {
                        optNdmf = EditorGUILayout.ToggleLeft(Tr("NDMF を適用したコピーを検査", "Check a copy processed by NDMF"), optNdmf);
                        optLighting = EditorGUILayout.ToggleLeft(Tr("8 種類の照明で撮影", "Capture 8 lighting presets"), optLighting);
                        optFallback = EditorGUILayout.ToggleLeft(Tr("セーフティを8種類の照明で撮影", "Capture Safety under 8 lighting presets"), optFallback);
                        EditorGUI.BeginChangeCheck();
                        comparisonAvatar = (GameObject)EditorGUILayout.ObjectField(
                            new GUIContent(Tr("PC / Quest 比較先", "PC / Quest counterpart"),
                                Tr("任意。もう一方の版のアバターを指定して再検査します。", "Optional. Assign the other avatar variant and recheck.")),
                            comparisonAvatar, typeof(GameObject), true);
                        if (EditorGUI.EndChangeCheck()) { ResetResults(); expandSettings = true; GUIUtility.ExitGUI(); }
                    }
                }
                using (new EditorGUI.DisabledScope(!valid || running || LocalAvatarTest.Busy || EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    var row = UiStyles.ButtonRow();
                    if (GUI.Button(UiStyles.Cell(row, 0, 3), report == null ? Tr("検査する", "Check") : Tr("再検査", "Recheck")))
                        EditorApplication.delayCall += RunCheck;
                    if (GUI.Button(UiStyles.Cell(row, 1, 3), Tr("Unity プレビュー", "Unity preview"))) StartStage(LightingLab.HasGestureManager);
                    using (new EditorGUI.DisabledScope(!LocalAvatarTest.CanTest(target) || LocalAvatarTest.Busy))
                    {
                        if (GUI.Button(UiStyles.Cell(row, 2, 3), LocalAvatarTest.Busy ? Tr("ビルド中…", "Building…") : "Build & Test"))
                        {
                            var avatar = target;
                            EditorApplication.delayCall += () => { if (this && target == avatar) LocalAvatarTest.Run(avatar); };
                        }
                    }
                }
                if (report != null)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var stale = platformMode == AvatarPlatform.Auto && report.Platform != detected;
                        EditorGUILayout.LabelField(stale ? Tr($"検査対象が変わりました（表示中の結果は {report.Platform}）", $"Platform changed (showing {report.Platform})") :
                            $"{report.CheckedAt:HH:mm:ss}   {report.BuildState}", EditorStyles.wordWrappedMiniLabel);
                        if (GUILayout.Button(Tr("レポートを保存", "Save report"), EditorStyles.miniButton, GUILayout.Width(112)))
                            EditorApplication.delayCall += SaveReport;
                    }
                }
                if (EditorApplication.isPlaying) EditorGUILayout.HelpBox(Tr("Play モード中", "In Play mode"), MessageType.Info);
            });
            GUILayout.Space(4);
        }

        private void StartStage(bool manager)
        {
            var avatar = target;
            EditorApplication.delayCall += () =>
            {
                if (this && avatar && target == avatar) LightingLab.OpenPlay(avatar, manager);
            };
        }

        // ---- 判定の帯とタブ ----

        private void DrawVerdictBar()
        {
            var r = GUILayoutUtility.GetRect(1, 62, GUILayout.ExpandWidth(true));
            r.xMin += 10;
            r.xMax -= 10;
            var verdict = UiStyles.Cell(r, 0, 2);
            EditorGUI.DrawRect(verdict, UiStyles.Card);
            EditorGUI.DrawRect(new Rect(r.x, r.y, 4, r.height), UiStyles.VerdictColor(report.Verdict));
            GUI.Label(new Rect(r.x + 12, r.y + 6, verdict.width - 14, 23),
                report.HasErrors ? Tr("要修正", "Errors") : report.WarnCount > 0 ? Tr("要確認", "Review") : "OK", UiStyles.Result);
            GUI.Label(new Rect(r.x + 12, r.y + 32, verdict.width - 14, 22),
                Tr($"エラー {report.ErrorCount}   警告 {report.WarnCount}", $"Errors {report.ErrorCount}   Warnings {report.WarnCount}"), EditorStyles.miniBoldLabel);
            if (UiStyles.Hit(verdict, Tr("指摘一覧を開く", "View issues")))
                SelectTab(TabIssues);
            DrawPlatform(UiStyles.Cell(r, 1, 2), report.Platform.ToString(), report.Rating);
        }

        private void DrawPlatform(Rect r, string label, string rating)
        {
            bool selected = tab == TabPerformance;
            EditorGUI.DrawRect(r, selected || r.Contains(Event.current.mousePosition) ? UiStyles.CardHover : UiStyles.Card);
            if (selected) GUI.Box(r, GUIContent.none, EditorStyles.helpBox);
            GUI.Label(new Rect(r.x + 10, r.y + 5, r.width - 28, 18), label, EditorStyles.miniBoldLabel);
            GUI.Label(new Rect(r.xMax - 21, r.y + 4, 18, 18), "›", EditorStyles.boldLabel);
            RankDisplay.Draw(new Rect(r.x + 6, r.y + 21, r.width - 9, 35), rating, 30);
            if (UiStyles.Hit(r, label + Tr(" のパフォーマンスの内訳を確認", " performance details")))
            {
                expandedStat = null;
                SelectTab(TabPerformance);
            }
        }

        private static float ChipRight(ref float right, float y, string text, Color color)
        {
            var w = UiStyles.Chip.CalcSize(new GUIContent(text)).x + 8;
            var rect = new Rect(right - w, y, w, 18);
            UiStyles.DrawChip(rect, text, color);
            right = rect.x - 6;
            return right;
        }

        private void DrawTabs()
        {
            GUILayout.Space(4);
            int next = GUILayout.Toolbar(tab, CheckerPreferences.instance.english ? EnglishTabs : TabNames, EditorStyles.toolbarButton);
            if (next != tab) SelectTab(next);
        }

        // ---- 概要 ----

        private void DrawOverview()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(10);
                var standard = report.Captures.FirstOrDefault(c => c.id == "standard");
                var preview = standard?.texture;
                var image = Rect.zero;
                if (preview)
                {
                    // Reserve width only. The category column determines the actual height.
                    float width = Mathf.Clamp(position.width - 310, 150, 192);
                    image = GUILayoutUtility.GetRect(width, 1, GUILayout.Width(width));
                    GUILayout.Space(10);
                }
                using (new EditorGUILayout.VerticalScope())
                {
                    GUILayout.Label(Tr("分類ごとの結果", "Results by category"), UiStyles.H2);
                    foreach (var cat in CheckCategory.All)
                    {
                        var items = report.Items.Where(i => i.category == cat).ToList();
                        int e = items.Count(i => i.severity == "Error"), w = items.Count(i => i.severity == "Warn"), n = items.Count(i => i.severity == "Info");
                        var row = GUILayoutUtility.GetRect(10, 24, GUILayout.ExpandWidth(true));
                        image.yMax = row.yMax;
                        bool hover = row.Contains(Event.current.mousePosition);
                        EditorGUI.DrawRect(row, hover ? UiStyles.CardHover : UiStyles.Card);
                        bool muted = report.HiddenWarnings.Contains(cat);
                        var status = e > 0 ? UiStyles.Error : w > 0 ? UiStyles.Warn : muted ? Color.gray : UiStyles.Ok;
                        EditorGUI.DrawRect(new Rect(row.x, row.y, 4, row.height), status);
                        GUI.Label(new Rect(row.x + 10, row.y + 4, 120, 18), Category(cat), EditorStyles.label);
                        float x = row.xMax - 6;
                        if (n > 0) ChipRight(ref x, row.y + 3, Tr($"情報 {n}", $"Info {n}"), UiStyles.Info);
                        if (w > 0) ChipRight(ref x, row.y + 3, Tr($"警告 {w}", $"Warn {w}"), UiStyles.Warn);
                        if (e > 0) ChipRight(ref x, row.y + 3, Tr($"エラー {e}", $"Error {e}"), UiStyles.Error);
                        if (muted && e == 0) ChipRight(ref x, row.y + 3, Tr("警告オフ", "Muted"), Color.gray);
                        else if (e + w + n == 0) ChipRight(ref x, row.y + 3, Tr("問題なし", "OK"), UiStyles.Ok);
                        if (hover && Event.current.type == EventType.MouseDown)
                        {
                            SelectTab(TabIssues);
                            categoryFilter = Array.IndexOf(CheckCategory.All, cat) + 1;
                            Event.current.Use();
                        }
                        EditorGUIUtility.AddCursorRect(row, MouseCursor.Link);
                        GUILayout.Space(2);
                    }
                }
                if (preview && Event.current.type == EventType.Repaint)
                {
                    EditorGUI.DrawRect(image, preview.isReadable ? preview.GetPixel(0, 0) : UiStyles.Card);
                    GUI.DrawTexture(image, preview, ScaleMode.ScaleToFit);
                }
                GUILayout.Space(10);
            }

            GUILayout.Space(12);
            var top = report.ItemsSorted.Where(i => i.severity != "Info").Take(5).ToList();
            Pad(() =>
            {
                DrawBundleSize();
                GUILayout.Label(top.Count > 0 ? Tr("優先して確認する指摘", "Top issues") : Tr("検査結果", "Results"), UiStyles.H2);
                if (top.Count == 0)
                {
                    GUILayout.Label(Tr("エラー・警告なし", "No errors or warnings"), UiStyles.Body);
                }
                foreach (var item in top) DrawItemCard(item);
                if (report.Items.Count(i => i.severity != "Info") > top.Count)
                {
                    if (GUILayout.Button(Tr("すべての指摘を見る", "View all issues"), GUILayout.Height(22)))
                        SelectTab(TabIssues);
                }

                GUILayout.Space(6);
                envFoldout = EditorGUILayout.Foldout(envFoldout, Tr("環境と指標", "Environment and metrics"), true);
                if (envFoldout)
                {
                    foreach (var env in report.Environment) KeyValue(env.name, env.value, env.severity == "Info" ? (Color?)null : UiStyles.SeverityColor(env.severity));
                    UiStyles.Separator(4);
                    foreach (var m in report.Metrics) KeyValue(m.name, m.value, null);
                }
            });
        }

        private static void KeyValue(string key, string value, Color? mark)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var prev = GUI.contentColor;
                if (mark.HasValue) GUI.contentColor = mark.Value;
                GUILayout.Label(new GUIContent(key, key), UiStyles.MetricLabel, GUILayout.Width(170));
                GUI.contentColor = prev;
                GUILayout.Label(value, UiStyles.Small);
            }
        }

        private static void Pad(Action draw)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(10);
                using (new EditorGUILayout.VerticalScope()) draw();
                GUILayout.Space(10);
            }
        }

        // ---- 指摘一覧 ----

        private void ResetIssueFilters()
        {
            categoryFilter = 0;
            search = "";
            showError = showWarn = showInfo = true;
        }

        private void DrawIssues()
        {
            Pad(() =>
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    showError = SeverityToggle(showError, Tr("エラー", "Errors"), report.ErrorCount, UiStyles.Error);
                    showWarn = SeverityToggle(showWarn, Tr("警告", "Warnings"), report.WarnCount, UiStyles.Warn);
                    showInfo = SeverityToggle(showInfo, Tr("情報", "Info"), report.InfoCount, UiStyles.Info);
                    GUILayout.FlexibleSpace();
                    var cats = new[] { Tr("すべての分類", "All categories") }.Concat(CheckCategory.All.Select(Category)).ToArray();
                    categoryFilter = EditorGUILayout.Popup(categoryFilter, cats, GUILayout.Width(130));
                }
                GUILayout.Space(4);
                search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
                GUILayout.Space(6);

                var items = report.ItemsSorted.Where(Visible).ToList();
                if (items.Count == 0)
                {
                    GUILayout.Label(report.Items.Count == 0 ? Tr("指摘はありません。", "No issues.") : Tr("条件に合う指摘はありません。", "No matching results."), UiStyles.Body);
                }
                foreach (var item in items) DrawItemCard(item);
            });
        }

        private bool Visible(CheckItem i)
        {
            if (i.severity == "Error" && !showError) return false;
            if (i.severity == "Warn" && !showWarn) return false;
            if (i.severity == "Info" && !showInfo) return false;
            if (categoryFilter > 0 && i.category != CheckCategory.All[categoryFilter - 1]) return false;
            if (!string.IsNullOrEmpty(search))
            {
                var s = search.Trim();
                if ((i.message ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (i.hint ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (i.objectPath ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0) return false;
            }
            return true;
        }

        private static bool SeverityToggle(bool on, string label, int count, Color color)
        {
            var prev = GUI.backgroundColor;
            GUI.backgroundColor = on ? color : Color.gray;
            bool next = GUILayout.Toggle(on, $"{label} {count}", EditorStyles.miniButton, GUILayout.Width(72), GUILayout.Height(20));
            GUI.backgroundColor = prev;
            return next;
        }

        private void DrawItemCard(CheckItem item)
        {
            var color = UiStyles.SeverityColor(item.severity);
            using (new EditorGUILayout.VerticalScope(GUIStyle.none))
            {
                var start = GUILayoutUtility.GetRect(0, 0, GUILayout.ExpandWidth(true));
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(12);
                    var icon = GUILayoutUtility.GetRect(18, 18, GUILayout.Width(18), GUILayout.Height(18));
                    icon.y += 4;
                    using (new EditorGUILayout.VerticalScope())
                    {
                        GUILayout.Space(4);
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            UiStyles.ChipLayout(Category(item.category), new Color(color.r * 0.75f, color.g * 0.75f, color.b * 0.75f));
                            GUILayout.Space(4);
                            GUILayout.Label(Tr(AvatarCheckReport.SeverityLabel(item.severity), item.severity), UiStyles.SeverityText, GUILayout.Height(18));
                            GUILayout.FlexibleSpace();
                            if (item.HasTarget && checkedRoot != null)
                            {
                                if (GUILayout.Button(new GUIContent(Tr("対象を選択", "Select"), Tr("Inspector で設定を確認できます", "View in Inspector")), EditorStyles.miniButton, GUILayout.Width(82)))
                                {
                                    SelectTarget(item);
                                }
                            }
                        }
                        GUILayout.Label(item.message, UiStyles.CardTitle);
                        if (!string.IsNullOrEmpty(item.hint))
                        {
                            GUILayout.Label(Tr("確認方法　", "How to check — ") + item.hint, UiStyles.Body);
                        }
                        DrawRepair(item);
                        GUILayout.Space(5);
                    }
                    GUILayout.Space(8);
                    if (Event.current.type == EventType.Repaint) GUI.DrawTexture(icon, UiStyles.SeverityIcon(item.severity).image, ScaleMode.ScaleToFit);
                }
                var end = GUILayoutUtility.GetRect(0, 0, GUILayout.ExpandWidth(true));
                if (Event.current.type == EventType.Repaint)
                {
                    var bg = new Rect(start.x, start.y, start.width, end.y - start.y);
                    // 背景はカードの中身を描いた後に下へ敷けないので、半透明で上から薄く重ねる
                    EditorGUI.DrawRect(new Rect(bg.x, bg.y, 4, bg.height), color);
                    EditorGUI.DrawRect(new Rect(bg.x + 4, bg.yMax - 1, bg.width - 4, 1), UiStyles.Line);
                }
            }
            GUILayout.Space(2);
        }

        private void SelectTarget(CheckItem item)
        {
            if (item.context != null)
            {
                Selection.activeObject = item.context;
                EditorGUIUtility.PingObject(item.context);
                return;
            }
            if (checkedRoot == null || item.objectPath == null) return;
            var t = item.objectPath.Length == 0 ? checkedRoot.transform : checkedRoot.transform.Find(item.objectPath);
            if (t == null)
            {
                ShowNotification(new GUIContent(Tr("対象が見つかりません（名前が変わった可能性があります）", "Target missing or renamed")));
                return;
            }
            if (EditorUtility.IsPersistent(t.gameObject))
            {
                // プレハブの中は Project で選択して見せる
                Selection.activeObject = t.gameObject;
                EditorGUIUtility.PingObject(t.gameObject);
                return;
            }
            Selection.activeGameObject = t.gameObject;
            EditorGUIUtility.PingObject(t.gameObject);
            SceneView.lastActiveSceneView?.FrameSelected();
        }

        // ---- パフォーマンス ----

        internal void OnBuildMeasured(GameObject avatar, AvatarPlatform platform, AvatarBundleSize size)
        {
            if (report == null || checkedRoot != avatar || report.Platform != platform) return;
            report.SetBundleSize(size, CheckerPreferences.instance.warnings);
            Repaint();
        }

        private void DrawBundleSize()
        {
            var size = report.BundleSize;
            if (size == null) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(Tr("ビルド容量", "Bundle size"), EditorStyles.boldLabel);
                    if (size.builtAt != null)
                        GUILayout.Label(Tr("前回 ", "Last ") + size.builtAt, EditorStyles.miniLabel);
                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(!LocalAvatarTest.CanTest(checkedRoot) || LocalAvatarTest.Busy))
                    {
                        if (GUILayout.Button(Tr("ビルドして計測", "Build to measure"), EditorStyles.miniButton, GUILayout.Width(120)))
                        {
                            var root = checkedRoot;
                            var platform = report.Platform;
                            EditorApplication.delayCall += () =>
                            {
                                if (this && root && root == checkedRoot && report?.Platform == platform)
                                    LocalAvatarTest.Run(root, platform);
                            };
                        }
                    }
                }
                foreach (bool download in new[] { true, false })
                {
                    var row = EditorGUILayout.GetControlRect();
                    GUI.Label(new Rect(row.x, row.y, 106, row.height), AvatarBundleSize.Title(download));
                    row.xMin += 110;
                    EditorGUI.ProgressBar(row, Mathf.Clamp01((float)size.Bytes(download) / size.Max(download)), size.Summary(download));
                }
            }
        }

        private void DrawPerformance()
        {
            Pad(() =>
            {
                var platform = report.Platform.ToString();
                var rows = report.Performance.Where(p => p.platform == platform)
                    .OrderByDescending(p => RatingOrder(p.rating)).ToList();
                var heavy = rows.Count(p => RatingOrder(p.rating) >= RatingOrder("Poor"));
                var header = EditorGUILayout.GetControlRect(false, UiStyles.ButtonHeight);
                var filter = new GUIContent(Tr($" Poor・Very Poor のみ（{heavy}）", $" Poor and Very Poor ({heavy})"));
                var toggle = header;
                toggle.xMin = header.xMax - Mathf.Ceil(GUI.skin.toggle.CalcSize(filter).x);
                header.xMax = toggle.xMin - 4;
                GUI.Label(header, Tr($"{platform} のパフォーマンス", $"{platform} performance"), UiStyles.H2);
                onlyHeavy = GUI.Toggle(toggle, onlyHeavy, filter);
                GUILayout.Space(4);
                DrawBundleSize();
                GUILayout.Space(6);
                if (rows.Count == 0)
                {
                    GUILayout.Label(Tr("未計測", "Unavailable"), UiStyles.Body);
                    return;
                }
                if (onlyHeavy && heavy == 0) GUILayout.Label(Tr("Poor・Very Poor の項目はありません。", "No Poor or Very Poor results."), UiStyles.Body);
                foreach (var p in rows)
                {
                    if (onlyHeavy && RatingOrder(p.rating) < RatingOrder("Poor")) continue;
                    var id = platform + "/" + p.category;
                    bool expanded = expandedStat == id;
                    var row = GUILayoutUtility.GetRect(1, 39, GUILayout.ExpandWidth(true));
                    EditorGUI.DrawRect(row, expanded || row.Contains(Event.current.mousePosition) ? UiStyles.CardHover : UiStyles.Card);
                    GUI.Label(new Rect(row.x + 6, row.y, 16, row.height), expanded ? "▾" : "▸", EditorStyles.label);
                    GUI.Label(new Rect(row.x + 23, row.y, row.width - 234, row.height), new GUIContent(p.label, p.label), UiStyles.RowLabel);
                    GUI.Label(new Rect(row.xMax - 205, row.y, 98, row.height), new GUIContent(p.value, p.value), EditorStyles.boldLabel);
                    RankDisplay.Draw(new Rect(row.xMax - 106, row.y, 104, row.height), p.rating, 24);
                    if (UiStyles.Hit(row, Tr($"{p.label}　{p.value}　ランク別の上限を表示", $"{p.label}  {p.value}  View rank thresholds")))
                    {
                        expandedStat = expanded ? null : id;
                        GUIUtility.ExitGUI();
                    }
                    if (expanded)
                    {
                        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                        {
                            GUILayout.Label(Tr("ランク別の上限（VRChat SDK）", "Rank limits (VRChat SDK)"), EditorStyles.miniBoldLabel);
                            var limits = new[] { p.excellent, p.good, p.medium, p.poor };
                            for (int i = 0; i < limits.Length; i++)
                            {
                                var limit = GUILayoutUtility.GetRect(1, 24, GUILayout.ExpandWidth(true));
                                RankDisplay.Draw(new Rect(limit.x + 8, limit.y, 112, 24), PerformanceChecks.RatingNames[i + 1]);
                                GUI.Label(new Rect(limit.x + 128, limit.y, limit.width - 132, 24), limits[i]);
                            }
                            if (!string.IsNullOrEmpty(p.hint)) GUILayout.Label(p.hint, UiStyles.Small);
                        }
                    }
                    GUILayout.Space(2);
                }

            });
        }

        private static int RatingOrder(string r) => Array.IndexOf(PerformanceChecks.RatingNames, r);

        // ---- ライティング ----

        private static readonly string[] Hands = { "Neutral", "Fist", "Open", "Fingerpoint", "Victory", "RockNRoll", "Gun", "ThumbsUp" };
        private Vector2 stageScroll;
        private RenderTexture monitor;
        private PreviewRefresh previewRefresh;
        private bool mirrorPreview;
        private bool parameterFoldout;

        private void ReleaseMonitor()
        {
            if (!monitor) return;
            monitor.Release();
            DestroyImmediate(monitor);
            monitor = null;
        }

        private static readonly string[] FramingNames = { "全身", "上半身", "表情" };
        private static readonly string[] EnglishFraming = { "Full", "Upper", "Face" };

        private void DrawLabControls()
        {
            var e = Event.current;
            if (e.isKey)
            {
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F && !e.alt && !e.control &&
                    !e.command && !EditorGUIUtility.editingTextField)
                {
                    ResetView();
                    e.Use();
                }
                else if (view.Key(e.keyCode, e.type == EventType.KeyDown)) e.Use();
                else LightingLab.HandleKeys();
            }
            var active = LightingPresets.Get(LightingLab.CurrentZone);
            var camera = LightingLab.StageCamera;
            stageScroll = EditorGUILayout.BeginScrollView(stageScroll);
            Pad(() =>
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(Tr("撮影ステージ   /   ", "Studio   /   ") + active.DisplayLabel, UiStyles.H2);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(LightingLab.MotionLabel, UiStyles.H2);
                }
                DrawStagePreview(camera);
                GUILayout.Label(Tr("照明プリセット", "Lighting presets"), UiStyles.H2);
                var lighting = DrawPresets(active);
                if (lighting != active) LightingLab.EnterZone(lighting.Id, false);
                EditorGUI.BeginChangeCheck();
                using (new EditorGUI.DisabledScope(active.Lights.Length == 0))
                {
                    float gain = LightSlider(Tr("ライトの強さ", "Light intensity"), LightingLab.Gain, 0, 2);
                    float ambient = LightSlider(Tr("環境光の強さ", "Ambient intensity"), LightingLab.Ambient, 0, 2);
                    float yaw = LightSlider(Tr("左右の角度", "Yaw"), LightingLab.Yaw, -180, 180);
                    float pitch = LightSlider(Tr("上下の角度", "Pitch"), LightingLab.Pitch, -90, 90);
                    string color = Tr("ライトの色", "Light color");
                    var rect = EditorGUILayout.GetControlRect();
                    bool resetTint = ResetLightField(ref rect, color, LightingLab.Tint != Color.white);
                    Color tint = EditorGUI.ColorField(rect, color, LightingLab.Tint);
                    if (resetTint) tint = Color.white;
                    if (EditorGUI.EndChangeCheck()) LightingLab.Adjust(gain, ambient, yaw, pitch, tint);
                }
                if (GUILayout.Button(Tr("照明をリセット", "Reset lighting"), GUILayout.Height(UiStyles.ButtonHeight))) LightingLab.Adjust(1, 1, 0, 0, Color.white);
                GUILayout.Space(6);
                LightingLab.WalkMode = EditorGUILayout.ToggleLeft(Tr("WASD 移動", "WASD movement"), LightingLab.WalkMode);
                if (LightingLab.PlaySession)
                {
                    var source = LightingLab.BaseName;
                    var motion = LightingLab.BaseClip;
                    EditorGUILayout.LabelField(new GUIContent(source, source), new GUIContent(motion, motion));
                    if (LightingLab.Standalone is StandaloneDriver driver && driver.Ready)
                    {
                        int left = EditorGUILayout.Popup(Tr("左手", "Left hand"), driver.Left, Hands);
                        int right = EditorGUILayout.Popup(Tr("右手", "Right hand"), driver.Right, Hands);
                        if (left != driver.Left || right != driver.Right) driver.SetHands(left, right);
                        if (GUILayout.Button(Tr("両手をニュートラルに戻す", "Reset both hands"))) driver.SetHands(0, 0);
                        DrawParameters(driver);
                    }
                }
                GUILayout.Space(6);
                if (GUILayout.Button(Tr("ステージを終了", "Close studio"), GUILayout.Height(UiStyles.ButtonHeight))) EditorApplication.delayCall += LightingLab.Close;
            });
            EditorGUILayout.EndScrollView();
        }

        private void DrawParameters(StandaloneDriver driver)
        {
            if (driver.Controls.Count == 0) return;
            parameterFoldout = EditorGUILayout.Foldout(parameterFoldout, Tr("ギミックのパラメーター", "Avatar parameters"), true);
            if (!parameterFoldout) return;
            using (new EditorGUI.IndentLevelScope())
            {
                foreach (var p in driver.Controls)
                {
                    var value = driver.Value(p.name);
                    switch (p.valueType)
                    {
                        case VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters.ValueType.Bool:
                            value = EditorGUILayout.Toggle(p.name, value > 0.5f) ? 1 : 0;
                            break;
                        case VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters.ValueType.Int:
                            value = EditorGUILayout.IntSlider(p.name, Mathf.RoundToInt(value), 0, 255);
                            break;
                        default:
                            value = EditorGUILayout.Slider(p.name, value, -1, 1);
                            break;
                    }
                    if (value != driver.Value(p.name)) driver.Change(p.name, value);
                }
                if (GUILayout.Button(Tr("パラメーターを初期値に戻す", "Reset parameters")))
                    foreach (var p in driver.Controls) driver.Change(p.name, p.defaultValue);
            }
        }

        private void Update()
        {
            var now = EditorApplication.timeSinceStartup;
            if (LightingLab.StageCamera) view.Fly((float)(now - lastViewUpdate));
            lastViewUpdate = now;
            if (LightingLab.StageCamera && previewRefresh.Due(now, CheckerPreferences.instance.PreviewFps)) Repaint();
            if (!LightingLab.StageCamera && monitor)
            {
                ReleaseMonitor();
                ResetView();
                mirrorPreview = false;
                stageScroll = Vector2.zero;
            }
            if (!LightingLab.GestureSession) DetachRadial();
        }

        private void DrawLighting()
        {
            Pad(() =>
            {
                // シーンで確かめる（Lighting Lab）
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                GUILayout.Label(Tr("撮影ステージ", "Studio"), UiStyles.H2);
                using (new EditorGUI.DisabledScope(!checkedRoot || EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    var row = UiStyles.ButtonRow();
                    if (GUI.Button(UiStyles.Cell(row, 0, 2), Tr("編集モード", "Edit mode")))
                    {
                        var avatar = checkedRoot;
                        EditorApplication.delayCall += () =>
                        {
                            if (LightingLab.Open(avatar, optNdmf)) SceneView.lastActiveSceneView?.Focus();
                        };
                    }
                    if (GUI.Button(UiStyles.Cell(row, 1, 2), Tr("Play モード", "Play mode"))) StartStage(LightingLab.HasGestureManager);
                }
                EditorGUILayout.EndVertical();
                GUILayout.Space(8);

                var captures = report.Captures.Where(c => c.group == "lighting").ToList();
                if (captures.Count == 0)
                {
                    GUILayout.Label(optLighting ? Tr("撮影結果なし", "No images") : Tr("ライティング撮影オフ", "Lighting capture disabled"), UiStyles.Body);
                }
                else
                {
                    GUILayout.Label(Tr("撮影結果", "Captures"), UiStyles.H2);
                    DrawCaptureGrid(captures);
                }

                var items = report.ItemsSorted.Where(i => i.category == CheckCategory.Lighting).ToList();
                if (items.Count > 0)
                {
                    GUILayout.Space(8);
                    GUILayout.Label(Tr("ライティングの指摘", "Lighting issues"), UiStyles.H2);
                    foreach (var item in items) DrawItemCard(item);
                }
            });
        }

        private bool showDetailLoss;

        private void DrawCaptureGrid(List<CaptureInfo> captures)
        {
            bool marked = captures.Any(c => c.detailTexture);
            using (new EditorGUI.DisabledScope(!marked))
                showDetailLoss = EditorGUILayout.ToggleLeft(Tr("検出箇所を表示（赤＝白飛び、水色＝黒つぶれ）",
                    "Show detail loss (red = highlights, cyan = shadows)"), showDetailLoss);
            GUILayout.Label(Tr("照明の強さだけを変え、模様や陰影が戻る範囲を測定します。", "Measured where detail returns when only the light intensity changes."), UiStyles.Small);
            Texture2D Display(CaptureInfo c) => showDetailLoss && c.detailTexture ? c.detailTexture : c.texture;
            var zoomed = captures.FirstOrDefault(c => c.id == zoomCapture);
            if (zoomed != null)
            {
                float h = Mathf.Min(520, position.height * 0.7f);
                var r = GUILayoutUtility.GetRect(10, h, GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(r, UiStyles.Card);
                GUI.DrawTexture(r, Display(zoomed), ScaleMode.ScaleToFit);
                if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition))
                {
                    zoomCapture = null;
                    Event.current.Use();
                }
                EditorGUIUtility.AddCursorRect(r, MouseCursor.Zoom);
                GUILayout.Label($"{zoomed.label}: {zoomed.description}", UiStyles.Small);
                GUILayout.Space(6);
            }

            // 余白とスクロールバーの分を引いて、横にはみ出さない枚数を並べる
            float avail = position.width - 72;
            int perRow = Mathf.Clamp(Mathf.FloorToInt((avail + 8) / (132 + 8)), 1, 8);
            float cardW = Mathf.Min(180, Mathf.Floor((avail + 8) / perRow) - 8);
            var cellLabel = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true };
            for (int i = 0; i < captures.Count; i += perRow)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    foreach (var c in captures.Skip(i).Take(perRow))
                    {
                        using (new EditorGUILayout.VerticalScope(GUILayout.Width(cardW)))
                        {
                            var img = GUILayoutUtility.GetRect(cardW, cardW * 1.5f, GUILayout.Width(cardW), GUILayout.Height(cardW * 1.5f));
                            EditorGUI.DrawRect(img, UiStyles.Card);
                            if (c.texture != null) GUI.DrawTexture(img, Display(c), ScaleMode.ScaleToFit);
                            var sev = UiStyles.SeverityColor(c.severity);
                            EditorGUI.DrawRect(new Rect(img.x, img.yMax - 3, img.width, 3), c.severity == "Info" ? UiStyles.Ok : sev);
                            if (Event.current.type == EventType.MouseDown && img.Contains(Event.current.mousePosition))
                            {
                                zoomCapture = c.id;
                                Event.current.Use();
                            }
                            EditorGUIUtility.AddCursorRect(img, MouseCursor.Zoom);
                            GUILayout.Label(c.label, EditorStyles.boldLabel, GUILayout.Width(cardW));
                            GUILayout.Label(c.verdict, UiStyles.Small, GUILayout.Width(cardW));
                            string loss = c.detailChecked
                                ? Tr($"白飛び {LightingChecks.Pct(c.whiteRatio)}　黒つぶれ {LightingChecks.Pct(c.blackRatio)}",
                                     $"Highlights {LightingChecks.Pct(c.whiteRatio)} / Shadows {LightingChecks.Pct(c.blackRatio)}")
                                : Tr("光量比較なし", "No light comparison");
                            GUILayout.Label(loss + Tr($"\n輝度 {c.meanLuminance:0.00}", $"\nLuminance {c.meanLuminance:0.00}"), cellLabel, GUILayout.Width(cardW));
                        }
                        GUILayout.Space(8);
                    }
                    GUILayout.FlexibleSpace();
                }
                GUILayout.Space(6);
            }
        }

        // ---- セーフティ ----

        private string safetyPreset = "standard";

        private static void DrawSafetyImage(Rect area, CaptureInfo capture, string label)
        {
            var image = new Rect(area.x, area.y, area.width, area.height - 20);
            EditorGUI.DrawRect(image, UiStyles.Card);
            GUI.DrawTexture(image, capture.texture, ScaleMode.ScaleToFit);
            GUI.Label(new Rect(area.x, image.yMax, area.width, 20), label, EditorStyles.centeredGreyMiniLabel);
        }

        private void DrawFallback()
        {
            Pad(() =>
            {
                GUILayout.Label(Tr("シェーダーブロック時の予測", "Shader fallback preview"), UiStyles.H2);
                GUILayout.Space(6);

                if (report.Captures.Any(c => c.group == "fallback"))
                {
                    var preset = DrawPresets(LightingPresets.Get(safetyPreset));
                    safetyPreset = preset.Id;
                    var normal = report.Captures.FirstOrDefault(c => c.id == preset.Id);
                    var blocked = report.Captures.FirstOrDefault(c => c.id == FallbackChecks.CaptureId(preset.Id));
                    if (blocked?.texture != null)
                    {
                        var both = normal?.texture != null;
                        float height = Mathf.Min(440, (position.width - 54) * 0.75f, position.height * 0.51f);
                        var row = GUILayoutUtility.GetRect(1, height + 20, GUILayout.ExpandWidth(true));
                        if (both) DrawSafetyImage(UiStyles.Cell(row, 0, 2), normal, Tr("通常", "Normal"));
                        DrawSafetyImage(both ? UiStyles.Cell(row, 1, 2) : row, blocked, Tr("セーフティ（予測）", "Safety preview"));
                    }
                    GUILayout.Space(6);
                }

                if (report.Fallback.Count == 0)
                {
                    GUILayout.Label(Tr("マテリアルがありません。", "No materials."), UiStyles.Body);
                    return;
                }

                var items = report.ItemsSorted.Where(i => i.category == CheckCategory.Fallback).ToList();
                if (items.Count > 0)
                {
                    GUILayout.Label(Tr("セーフティの指摘", "Safety issues"), UiStyles.H2);
                    foreach (var item in items) DrawItemCard(item);
                    GUILayout.Space(10);
                }

                bool compact = position.width < 725;
                var header = GUILayoutUtility.GetRect(10, 20, GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(header, UiStyles.Panel);
                var cols = FallbackColumns(header);
                string[] heads = { Tr("マテリアル", "Material"), Tr("シェーダー", "Shader"), "VRCFallback", Tr("置き換え先", "Fallback"), Tr("結果", "Result"), "" };
                if (compact) GUI.Label(header, "  " + heads[0] + "   /   " + heads[1] + " → " + heads[3], EditorStyles.miniBoldLabel);
                else for (int i = 0; i < heads.Length; i++) GUI.Label(cols[i], heads[i], EditorStyles.miniBoldLabel);
                int index = 0;
                foreach (var f in report.Fallback)
                {
                    var row = GUILayoutUtility.GetRect(10, compact ? 42 : 22, GUILayout.ExpandWidth(true));
                    EditorGUI.DrawRect(row, index++ % 2 == 0 ? UiStyles.Card : UiStyles.Panel);
                    var c = FallbackColumns(row);
                    if (compact)
                    {
                        c[5] = new Rect(row.xMax - 50, row.y + 1, 44, 20);
                        c[4] = new Rect(c[5].x - 84, c[5].y, 78, 20);
                        c[0] = new Rect(row.x + 6, row.y + 1, row.width - 146, 20);
                        var detail = $"{f.shader}  →  {f.predicted}    (VRCFallback: {f.fallbackTag})";
                        GUI.Label(new Rect(row.x + 6, row.y + 21, row.width - 12, 19),
                            new GUIContent(detail, detail), EditorStyles.miniLabel);
                    }
                    else
                    {
                        GUI.Label(c[1], new GUIContent(f.shader, f.shader), EditorStyles.miniLabel);
                        GUI.Label(c[2], new GUIContent(f.fallbackTag, f.fallbackTag), EditorStyles.miniLabel);
                        GUI.Label(c[3], new GUIContent(f.predicted, f.predicted), EditorStyles.miniLabel);
                    }
                    GUI.Label(c[0], new GUIContent(f.material, f.material), EditorStyles.label);
                    var color = f.severity == "Warn" ? UiStyles.Warn : f.outcome == "消える" || f.outcome == "Hidden"
                        ? UiStyles.Info : f.outcome == "変化なし" || f.outcome == "Unchanged" ? UiStyles.Ok : new Color(0.45f, 0.55f, 0.65f);
                    UiStyles.DrawChip(new Rect(c[4].x, c[4].y + 2, Mathf.Min(c[4].width - 4, 74), 18), f.outcome, color);
                    if (f.materialRef != null && GUI.Button(new Rect(c[5].x, c[5].y + 2, Mathf.Min(c[5].width, 44), 18), Tr("選択", "Select"), EditorStyles.miniButton))
                    {
                        var m = AssetDatabase.Contains(f.materialRef) ? f.materialRef : FindOriginalMaterial(f.material);
                        if (m != null) { Selection.activeObject = m; EditorGUIUtility.PingObject(m); }
                    }
                }

            });
        }

        private Material FindOriginalMaterial(string name)
        {
            if (checkedRoot == null) return null;
            var clean = name.Replace("(Clone)", "").Trim();
            return checkedRoot.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
                .FirstOrDefault(m => m != null && m.name == clean);
        }

        private static Rect[] FallbackColumns(Rect r)
        {
            float[] weights = { 2.2f, 2.4f, 1.3f, 1.6f, 1.1f, 0.8f };
            float total = weights.Sum();
            var result = new Rect[weights.Length];
            float x = r.x + 6, width = r.width - 12;
            for (int i = 0; i < weights.Length; i++)
            {
                float w = width * weights[i] / total;
                result[i] = new Rect(x, r.y + 1, w, r.height - 2);
                x += w;
            }
            return result;
        }

        // ---- 保存 ----

        private void SaveReport()
        {
            if (report == null) return;
            var defaultFolder = ReportExporter.DefaultFolder(report);
            Directory.CreateDirectory(Path.GetDirectoryName(defaultFolder) ?? ".");
            var parent = EditorUtility.SaveFolderPanel(Tr("レポートの保存先（この中にフォルダを作ります）", "Choose a folder for the report"), Path.GetDirectoryName(defaultFolder), "");
            if (string.IsNullOrEmpty(parent)) return;
            var folder = Path.Combine(parent, Path.GetFileName(defaultFolder));
            var md = ReportExporter.Save(report, folder);
            ShowNotification(new GUIContent(Tr("レポートを保存しました", "Report saved")));
            EditorUtility.RevealInFinder(md);
        }

        /// <summary>保存ダイアログを出さずに保存する（バッチや動作確認用）。</summary>
        public string SaveReportTo(string folder) => report == null ? null : ReportExporter.Save(report, folder);
    }
}

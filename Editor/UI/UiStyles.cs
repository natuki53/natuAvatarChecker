using UnityEditor;
using UnityEngine;

namespace VrcAvatarChecker
{
    /// <summary>ウィンドウで使う色とスタイル。ライト / ダークどちらのエディターテーマでも読めるようにする。</summary>
    internal static class UiStyles
    {
        internal const float ButtonHeight = 24;

        // One layout rect per row keeps button geometry independent of translated labels.
        internal static Rect Cell(Rect row, int column, int count)
        {
            const float gap = 4;
            var width = Mathf.Floor((row.width - gap * (count - 1)) / count);
            return new Rect(row.x + column * (width + gap), row.y, width, row.height);
        }

        internal static Rect ButtonRow() => EditorGUILayout.GetControlRect(false, ButtonHeight);

        public static readonly Color Error = new Color(0.90f, 0.33f, 0.30f);
        public static readonly Color Warn = new Color(0.93f, 0.66f, 0.13f);
        public static readonly Color Info = new Color(0.36f, 0.62f, 0.95f);
        public static readonly Color Ok = new Color(0.24f, 0.71f, 0.38f);
        public static readonly Color Accent = new Color(0.24f, 0.52f, 0.95f);

        public static bool Dark => EditorGUIUtility.isProSkin;
        public static Color Panel => Dark ? new Color(0.19f, 0.19f, 0.2f) : new Color(0.86f, 0.86f, 0.87f);
        public static Color Card => Dark ? new Color(0.21f, 0.21f, 0.21f) : new Color(0.93f, 0.95f, 0.96f);
        public static Color CardHover => Dark ? new Color(0.28f, 0.28f, 0.28f) : new Color(0.81f, 0.92f, 0.93f);
        public static Color Header => new Color(0.08f, 0.13f, 0.18f);
        public static Color SubText => Dark ? new Color(0.68f, 0.7f, 0.73f) : new Color(0.33f, 0.35f, 0.38f);
        public static Color Line => Dark ? new Color(0.3f, 0.3f, 0.32f) : new Color(0.75f, 0.75f, 0.77f);

        public static Color SeverityColor(string severity)
        {
            switch (severity)
            {
                case "Error": return Error;
                case "Warn": return Warn;
                default: return Info;
            }
        }

        public static Color VerdictColor(string verdict) => verdict == "NG" ? Error : verdict == "要確認" ? Warn : Ok;

        private static GUIStyle _overlay;
        public static GUIStyle Overlay => _overlay ?? (_overlay = new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = Color.white } });

        public static bool Hit(Rect rect, string tooltip)
        {
            if (GUI.enabled) EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
            return GUI.Button(rect, new GUIContent("", tooltip), GUIStyle.none);
        }

        private static GUIStyle _h2, _body, _bodyBold, _small, _chip, _verdict, _cardTitle;
        private static GUIStyle _metricLabel;
        public static GUIStyle MetricLabel => _metricLabel ?? (_metricLabel = new GUIStyle(EditorStyles.miniBoldLabel) { wordWrap = true, fixedHeight = 0 });

        public static GUIStyle H2 => _h2 ?? (_h2 = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13, margin = new RectOffset(4, 4, 8, 4) });
        public static GUIStyle Body => _body ?? (_body = new GUIStyle(EditorStyles.wordWrappedLabel) { fontSize = 12, richText = true });
        public static GUIStyle BodyBold => _bodyBold ?? (_bodyBold = new GUIStyle(Body) { fontStyle = FontStyle.Bold });
        public static GUIStyle CardTitle => _cardTitle ?? (_cardTitle = new GUIStyle(EditorStyles.wordWrappedLabel) { fontSize = 12, fontStyle = FontStyle.Bold, richText = true });
        public static GUIStyle Small => _small ?? (_small = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { fontSize = 11, richText = true, normal = { textColor = SubText } });
        public static GUIStyle Chip => _chip ?? (_chip = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white }, padding = new RectOffset(6, 6, 1, 1) });
        public static GUIStyle Result => _verdict ?? (_verdict = new GUIStyle(EditorStyles.boldLabel) { fontSize = 16 });
        private static GUIStyle _severityText, _rowLabel;
        public static GUIStyle RowLabel => _rowLabel ?? (_rowLabel = new GUIStyle(Body) { alignment = TextAnchor.MiddleLeft });
        public static GUIStyle SeverityText => _severityText ?? (_severityText = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleLeft, margin = new RectOffset(2, 2, 0, 0), padding = new RectOffset(0, 0, 1, 1) });

        /// <summary>色付きの小さなラベル（バッジ）を描く。</summary>
        public static void DrawChip(Rect r, string text, Color color)
        {
            EditorGUI.DrawRect(r, color);
            // 明るい色のチップ（半透明の黒は除く）では濃い文字にして読みやすくする
            float lum = 0.2126f * color.r + 0.7152f * color.g + 0.0722f * color.b;
            var prev = Chip.normal.textColor;
            if (color.a > 0.6f && lum > 0.6f) Chip.normal.textColor = new Color(0.15f, 0.15f, 0.18f);
            GUI.Label(r, text, Chip);
            Chip.normal.textColor = prev;
        }

        public static void ChipLayout(string text, Color color, float minWidth = 0)
        {
            var size = Chip.CalcSize(new GUIContent(text));
            var r = GUILayoutUtility.GetRect(Mathf.Max(size.x + 4, minWidth), 18, GUILayout.ExpandWidth(false));
            r.y += 1;
            DrawChip(r, text, color);
        }

        public static void Separator(float space = 6)
        {
            GUILayout.Space(space);
            var r = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, Line);
            GUILayout.Space(space);
        }

        public static GUIContent SeverityIcon(string severity)
        {
            switch (severity)
            {
                case "Error": return EditorGUIUtility.IconContent("console.erroricon.sml");
                case "Warn": return EditorGUIUtility.IconContent("console.warnicon.sml");
                default: return EditorGUIUtility.IconContent("console.infoicon.sml");
            }
        }
    }
}

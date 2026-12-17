using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VrcAvatarChecker
{
    [Serializable]
    internal sealed class WarningSettings
    {
        internal enum Mode { Warning, Info, Hidden }

        [SerializeField] private List<string> info = new List<string>();
        [SerializeField] private List<string> hidden = new List<string>();
        public int standardWhite = 10;
        public int standardBlack = 20;
        public int brightWhite = 25;
        public int darkBlack = 25;
        public int darkRatio = 55;
        // Follow SDK limit changes until the user chooses a value. Zero disables the warning.
        private const float Automatic = -1f;
        public float pcDownload = Automatic, pcUncompressed = Automatic;
        public float questDownload = Automatic, questUncompressed = Automatic;

        internal long SizeWarning(AvatarPlatform platform, bool download)
        {
            float mb = platform == AvatarPlatform.Quest
                ? (download ? questDownload : questUncompressed)
                : (download ? pcDownload : pcUncompressed);
            return mb == Automatic
                ? AvatarBundleSize.Limit(platform, download) * 3 / 4
                : (long)Math.Round((double)mb * AvatarBundleSize.MB);
        }

        internal Mode Get(string category) => hidden.Contains(category) ? Mode.Hidden
            : info.Contains(category) ? Mode.Info : Mode.Warning;

        internal void Set(string category, Mode mode)
        {
            info.Remove(category);
            hidden.Remove(category);
            if (mode == Mode.Info) info.Add(category);
            if (mode == Mode.Hidden) hidden.Add(category);
        }
    }

    [FilePath("UserSettings/natuAvatarChecker.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class CheckerPreferences : ScriptableSingleton<CheckerPreferences>
    {
        private const string Path = "Preferences/natuAvatarChecker";
        [SerializeField] internal bool english;
        [SerializeField] internal WarningSettings warnings = new WarningSettings();
        [SerializeField] internal int samples = 4;
        [SerializeField] internal int resolution = 125;
        internal const int AutoFps = 0;
        [SerializeField] internal int fps = AutoFps;
        internal int PreviewFps => fps == AutoFps && (!EditorApplication.isPlaying || EditorApplication.isPaused) ? 60 : fps;
        internal void SavePreview() => Save(true);
        private int slot;
        private bool expandMotions;
        private bool invalidMotion;

        [MenuItem("Tools/natuAvatarChecker/Preferences…", false, 100)]
        internal static void Open() => SettingsService.OpenUserPreferences(Path);

        [SettingsProvider]
        internal static SettingsProvider CreateProvider() => new SettingsProvider(Path, SettingsScope.User)
        {
            label = "natuAvatarChecker",
            keywords = new HashSet<string> { "Language", "言語", "警告", "Warnings", "Lighting", "Motion", "モーション" },
            guiHandler = _ => instance.Draw()
        };

        private void Draw()
        {
            EditorGUI.BeginChangeCheck();
            english = EditorGUILayout.Popup("言語 / Language", english ? 1 : 0, new[] { "日本語", "English" }) == 1;
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(Tr("警告の扱い", "Warnings"), EditorStyles.boldLabel);
            var choices = english ? new[] { "Warning", "Info", "Hide" } : new[] { "警告", "情報", "非表示" };
            foreach (var category in CheckCategory.All)
            {
                var mode = warnings.Get(category);
                var next = (WarningSettings.Mode)EditorGUILayout.Popup(Category(category), (int)mode, choices);
                if (mode != next) warnings.Set(category, next);
            }
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(Tr("照明の警告しきい値（%）", "Lighting thresholds (%)"), EditorStyles.boldLabel);
            EditorGUILayout.LabelField(Tr("光量を変えると模様や陰影が戻る部分の面積で判定します。", "Measured area where changing light intensity restores detail."), EditorStyles.wordWrappedMiniLabel);
            warnings.standardWhite = EditorGUILayout.IntSlider(Tr("標準の白飛び", "Standard highlights"), warnings.standardWhite, 0, 100);
            warnings.standardBlack = EditorGUILayout.IntSlider(Tr("標準の黒つぶれ", "Standard shadows"), warnings.standardBlack, 0, 100);
            warnings.brightWhite = EditorGUILayout.IntSlider(Tr("明るすぎの白飛び", "Bright highlights"), warnings.brightWhite, 0, 100);
            warnings.darkBlack = EditorGUILayout.IntSlider(Tr("暗い場所の黒つぶれ", "Dark shadows"), warnings.darkBlack, 0, 100);
            warnings.darkRatio = EditorGUILayout.IntSlider(Tr("暗所の明るさ（標準比）", "Dark vs. standard"), warnings.darkRatio, 0, 100);
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(Tr("容量の警告値（MB、0 でオフ）", "Size warnings (MB, 0 disables)"), EditorStyles.boldLabel);
            void Size(AvatarPlatform platform, bool download, ref float setting)
            {
                float current = warnings.SizeWarning(platform, download) / (float)AvatarBundleSize.MB;
                float max = AvatarBundleSize.Limit(platform, download) / (float)AvatarBundleSize.MB;
                EditorGUI.BeginChangeCheck();
                float next = EditorGUILayout.Slider(platform + "  /  " + AvatarBundleSize.Title(download), current, 0, max);
                if (EditorGUI.EndChangeCheck()) setting = Mathf.Round(next * 10f) / 10f;
            }
            Size(AvatarPlatform.PC, true, ref warnings.pcDownload);
            Size(AvatarPlatform.PC, false, ref warnings.pcUncompressed);
            Size(AvatarPlatform.Quest, true, ref warnings.questDownload);
            Size(AvatarPlatform.Quest, false, ref warnings.questUncompressed);
            bool reset = GUILayout.Button(Tr("警告の設定を初期値に戻す", "Reset warning settings"));
            if (reset) warnings = new WarningSettings();
            if (EditorGUI.EndChangeCheck() || reset)
            {
                Save(true);
                foreach (var window in Resources.FindObjectsOfTypeAll<AvatarCheckerWindow>()) window.Repaint();
            }
            EditorGUILayout.Space(8);
            expandMotions = EditorGUILayout.Foldout(expandMotions, Tr("プレビュー用モーション", "Preview motions"), true);
            if (!expandMotions) return;
            var settings = PreviewMotionSettings.instance;
            bool enabled = EditorGUILayout.Toggle(Tr("代替モーションを使用", "Replace static proxies"), settings.Enabled);
            if (enabled != settings.Enabled) settings.Enabled = enabled;
            using (new EditorGUI.DisabledScope(!enabled))
            {
                var slots = PreviewMotion.Slots.ToArray();
                int selected = EditorGUILayout.Popup(Tr("動作", "Motion"), slot,
                    slots.Select(p => english ? ObjectNames.NicifyVariableName(p.Key) : p.Value).ToArray());
                if (slot != selected) invalidMotion = false;
                slot = selected;
                var key = slots[slot].Key;
                var clip = settings.Get(key);
                EditorGUI.BeginChangeCheck();
                var next = (AnimationClip)EditorGUILayout.ObjectField(Tr("クリップ", "Clip"), clip, typeof(AnimationClip), false);
                if (EditorGUI.EndChangeCheck())
                {
                    invalidMotion = next && !PreviewMotionSettings.Usable(next);
                    if (!invalidMotion) settings.Set(key, next);
                }
                if (invalidMotion) EditorGUILayout.HelpBox(Tr("Humanoid のクリップを指定してください。", "Select a Humanoid animation clip."), MessageType.Warning);
            }
        }

        internal static string Tr(string ja, string en) => instance.english ? en : ja;
        internal static string Category(string category)
        {
            if (!instance.english) return category;
            switch (category)
            {
                case CheckCategory.Environment: return "Environment";
                case CheckCategory.Basic: return "Basics";
                case CheckCategory.Component: return "Components";
                case CheckCategory.Material: return "Materials";
                case CheckCategory.Performance: return "Performance";
                case CheckCategory.Lighting: return "Lighting";
                case CheckCategory.Fallback: return "Safety";
                case CheckCategory.Animator: return "Animator";
                default: return category;
            }
        }
    }
}

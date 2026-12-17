using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using VRC.SDK3A.Editor;
using VRC.SDKBase.Editor;
using VRC.SDKBase.Editor.Validation;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    [Serializable]
    public sealed class AvatarBundleSize
    {
        public string builtAt;
        public long downloadBytes = -1;
        public long uncompressedBytes = -1;
        public long downloadLimitBytes;
        public long uncompressedLimitBytes;
        internal const int MB = 1024 * 1024;

        internal static long Limit(AvatarPlatform platform, bool download) =>
            VRC.ValidationHelpers.GetAssetBundleSizeLimit(VRC.ContentType.Avatar, platform == AvatarPlatform.Quest, download);

        internal static string Format(long bytes) => bytes < 0 ? Tr("未計測", "Not measured")
            : $"{bytes / (double)MB:0.##} MB";

        internal static string Title(bool download) => download ? Tr("ダウンロード", "Download") : Tr("展開後", "Uncompressed");
        internal long Bytes(bool download) => download ? downloadBytes : uncompressedBytes;
        internal long Max(bool download) => download ? downloadLimitBytes : uncompressedLimitBytes;
        internal string Summary(bool download) => $"{Format(Bytes(download))} / {Format(Max(download))}";

        internal static AvatarBundleSize Empty(AvatarPlatform platform) => new AvatarBundleSize
        {
            downloadLimitBytes = Limit(platform, true),
            uncompressedLimitBytes = Limit(platform, false)
        };
    }

    // The SDK's uncompressed-size API has no path argument. Only read it synchronously
    // inside the matching successful avatar build, never during a later inspection.
    [InitializeOnLoad]
    internal static class AvatarBuildSizes
    {
        private static IVRCSdkAvatarBuilderApi builder;
        private static GameObject building;
        private static BuildTarget buildTarget;

        static AvatarBuildSizes()
        {
            VRCSdkControlPanel.OnSdkPanelStateChange += (_, state) =>
            {
                if (state == SdkPanelState.Building) Connect();
            };
            VRCSdkControlPanel.OnSdkPanelDisable += (_, __) => Watch(null);
            EditorApplication.delayCall += Connect;
        }

        private static void Connect()
        {
            if (VRCSdkControlPanel.window && VRCSdkControlPanel.TryGetBuilder<IVRCSdkAvatarBuilderApi>(out var api))
                Watch(api);
        }

        internal static void Watch(IVRCSdkAvatarBuilderApi api)
        {
            if (ReferenceEquals(builder, api)) return;
            if (builder != null)
            {
                builder.OnSdkBuildStart -= Begin;
                builder.OnSdkBuildSuccess -= Complete;
                builder.OnSdkBuildError -= Clear;
                builder.OnSdkBuildFinish -= Clear;
            }
            building = null;
            builder = api;
            if (builder == null) return;
            builder.OnSdkBuildStart += Begin;
            builder.OnSdkBuildSuccess += Complete;
            builder.OnSdkBuildError += Clear;
            builder.OnSdkBuildFinish += Clear;
        }

        internal static AvatarPlatform PlatformFor(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64: return AvatarPlatform.PC;
                case BuildTarget.Android: return AvatarPlatform.Quest;
                default: return AvatarPlatform.Auto;
            }
        }

        private static void Begin(object sender, object target)
        {
            building = target as GameObject;
            buildTarget = EditorUserBuildSettings.activeBuildTarget;
        }

        private static void Clear(object sender, string message) => building = null;

        private static string Key(GameObject avatar, AvatarPlatform platform)
        {
            var global = GlobalObjectId.GetGlobalObjectIdSlow(avatar);
            string id = global.targetObjectId == 0 || (avatar.scene.IsValid() && string.IsNullOrEmpty(avatar.scene.path))
                ? "session-" + avatar.GetInstanceID()
                : global.ToString();
            return "natuAvatarChecker.BuildSize." + platform + "." + id;
        }

        internal static AvatarBundleSize Last(GameObject avatar, AvatarPlatform platform)
        {
            var data = SessionState.GetString(Key(avatar, platform), "");
            return string.IsNullOrEmpty(data) ? AvatarBundleSize.Empty(platform) : JsonUtility.FromJson<AvatarBundleSize>(data);
        }

        internal static void Record(GameObject avatar, AvatarPlatform platform, AvatarBundleSize size)
        {
            SessionState.SetString(Key(avatar, platform), JsonUtility.ToJson(size));
            foreach (var window in Resources.FindObjectsOfTypeAll<AvatarCheckerWindow>())
                window.OnBuildMeasured(avatar, platform, size);
        }

        private static void Complete(object sender, string path)
        {
            var avatar = building;
            building = null;
            var platform = PlatformFor(buildTarget);
            if (!avatar || platform == AvatarPlatform.Auto || EditorUserBuildSettings.activeBuildTarget != buildTarget ||
                string.IsNullOrEmpty(path)) return;
            try
            {
                if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) path = new Uri(path).LocalPath;
                if (!File.Exists(path)) return;
                var size = AvatarBundleSize.Empty(platform);
                size.builtAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                size.downloadBytes = new FileInfo(path).Length;
                ValidationEditorHelpers.CheckIfUncompressedAssetBundleFileTooLarge(
                    VRC.ContentType.Avatar, out int unpacked, platform == AvatarPlatform.Quest);
                if (unpacked > 0) size.uncompressedBytes = unpacked;
                Record(avatar, platform, size);
            }
            catch (Exception e)
            {
                // An optional report must never fail the SDK's build or upload.
                Debug.LogWarning("[natuAvatarChecker] " + e.Message);
            }
        }
    }
}

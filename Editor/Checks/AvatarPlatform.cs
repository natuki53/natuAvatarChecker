using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3A.Editor;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    public enum AvatarPlatform { Auto, PC, Quest }

    internal static class PlatformDetection
    {
        private static readonly Regex MobileName = Token("quest[23]?s?|android");
        private static readonly Regex PcName = Token("pc|windows|standalonewindows64");
        private static Regex Token(string terms) => new Regex(
            @"(?<![a-z0-9])(?:" + terms + @")(?![a-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static AvatarPlatform Guess(string name, BuildTarget target, out string reason)
        {
            bool mobile = MobileName.IsMatch(name ?? "");
            bool pc = PcName.IsMatch(name ?? "");
            if (mobile != pc)
            {
                reason = Tr("アバター名", "avatar name");
                return mobile ? AvatarPlatform.Quest : AvatarPlatform.PC;
            }
            reason = "Unity " + target;
            return target == BuildTarget.Android || target == BuildTarget.iOS ? AvatarPlatform.Quest : AvatarPlatform.PC;
        }

        private static bool IsPC(BuildTarget target) => target == BuildTarget.StandaloneWindows64 ||
            target == BuildTarget.StandaloneWindows;

        internal static AvatarPlatform FromSelection(string name, IEnumerable<BuildTarget> targets,
            BuildTarget active, out string reason)
        {
            bool pc = false, quest = false;
            foreach (var target in targets)
            {
                pc |= IsPC(target);
                quest |= target == BuildTarget.Android;
            }
            if (pc != quest)
            {
                reason = pc ? "SDK Windows" : "SDK Android";
                return pc ? AvatarPlatform.PC : AvatarPlatform.Quest;
            }
            var fallback = Guess(name, active, out reason);
            if (pc && quest) reason = Tr("SDK 複数・", "multiple SDK targets, ") + reason;
            return fallback;
        }

        internal static AvatarPlatform Resolve(GameObject root, AvatarPlatform requested, out string reason)
        {
            if (requested != AvatarPlatform.Auto)
            {
                reason = Tr("手動", "manual");
                return requested;
            }

            // Overrides identify the dragged variant even when the Builder targets both platforms.
            bool mobile = false, pc = false;
            if (root && root.scene.isLoaded)
            {
                foreach (var sceneRoot in root.scene.GetRootGameObjects())
                foreach (var owner in sceneRoot.GetComponentsInChildren<VRCAvatarDescriptor>(true))
                {
                    var overrides = PerPlatformOverrides.GetPlatformOverrides(owner.gameObject);
                    if (overrides == null) continue;
                    foreach (var entry in overrides)
                    {
                        if (!entry.avatar || entry.avatar.gameObject != root) continue;
                        mobile |= entry.platform == BuildTarget.Android;
                        pc |= IsPC(entry.platform);
                    }
                }
            }
            if (mobile != pc)
            {
                reason = "SDK Platform Override";
                return mobile ? AvatarPlatform.Quest : AvatarPlatform.PC;
            }

            var active = EditorUserBuildSettings.activeBuildTarget;
            string name = root ? root.name : "";
            try
            {
                return FromSelection(name, AvatarBuilderSessionState.AvatarPlatforms, active, out reason);
            }
            catch (FormatException) { return Guess(name, active, out reason); }
            catch (OverflowException) { return Guess(name, active, out reason); }
        }
    }
}

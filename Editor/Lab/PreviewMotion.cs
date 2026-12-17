using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace VrcAvatarChecker
{
    // In-place Humanoid clips derived from CC0 animations. See THIRD_PARTY_NOTICES.md.
    internal static class PreviewMotion
    {
        internal static readonly Dictionary<string, string> Slots = new Dictionary<string, string>
        {
            { "walk_forward", "歩行・前" }, { "walk_backward", "歩行・後" },
            { "strafe_right", "歩行・横" }, { "strafe_right_45", "歩行・斜め前" },
            { "strafe_right_135", "歩行・斜め後" },
            { "run_forward", "走行・前" }, { "run_backward", "走行・後" },
            { "run_strafe_right", "走行・横" }, { "run_strafe_right_45", "走行・斜め前" },
            { "run_strafe_right_135", "走行・斜め後" }, { "sprint_forward", "ダッシュ" },
            { "crouch_walk_forward", "しゃがみ・前" }, { "crouch_walk_right", "しゃがみ・横" },
            { "crouch_walk_right_45", "しゃがみ・斜め前" }, { "crouch_walk_right_135", "しゃがみ・斜め後" },
            { "low_crawl_forward", "伏せ・前" }, { "low_crawl_right", "伏せ・横" },
            { "fall_short", "ジャンプ" }, { "fall_long", "落下" }, { "land_quick", "着地" },
            { "stand_still", "立ち" }, { "crouch_still", "しゃがみ" }, { "low_crawl_still", "伏せ" }
        };

        internal static string Slot(AnimationClip clip)
        {
            if (!clip || clip.length > 0 || !BaseMotionInfo.IsProxy(clip.name)) return null;
            const string sdk = "Packages/com.vrchat.avatars/Samples/AV3 Demo Assets/Animation/ProxyAnim/";
            if (!AssetDatabase.GetAssetPath(clip).StartsWith(sdk, StringComparison.Ordinal)) return null;
            string key = clip.name.Substring("proxy_".Length);
            return Slots.ContainsKey(key) ? key : null;
        }

        internal static AnimationClip BuiltIn(string slot)
        {
            if (!Slots.ContainsKey(slot)) return null;
            const string folder = "Packages/com.natuki.natuavatarchecker/Editor/Lab/Motions/";
            return AssetDatabase.LoadAssetAtPath<AnimationClip>(folder + "Studio_" + slot + ".anim");
        }
    }
}

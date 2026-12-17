using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace VrcAvatarChecker
{
    [FilePath("UserSettings/natuAvatarChecker-Motions.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class PreviewMotionSettings : ScriptableSingleton<PreviewMotionSettings>
    {
        [Serializable]
        private struct Entry
        {
            public string slot;
            public AnimationClip clip;
        }

        [SerializeField] private bool useReplacements = true;
        [SerializeField] private List<Entry> entries = new List<Entry>();

        internal bool Enabled
        {
            get => useReplacements;
            set { useReplacements = value; Save(true); }
        }

        internal static bool Usable(AnimationClip clip) =>
            clip && !clip.legacy && clip.humanMotion && clip.length > 0 && EditorUtility.IsPersistent(clip);

        internal AnimationClip Get(string slot) => entries.Find(e => e.slot == slot).clip;

        internal void Set(string slot, AnimationClip clip)
        {
            if (clip && !Usable(clip)) throw new ArgumentException("Humanoid のアニメーションクリップを指定してください。");
            entries.RemoveAll(e => e.slot == slot);
            if (clip) entries.Add(new Entry { slot = slot, clip = clip });
            Save(true);
        }
    }
}

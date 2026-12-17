using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using VRC.SDK3.Avatars.Components;

namespace VrcAvatarChecker
{
    // Read back the actual clip selected by the preview graph.
    internal sealed class BaseMotionInfo
    {
        private readonly AnimatorControllerPlayable controller;
        private readonly List<AnimatorClipInfo> clips = new List<AnimatorClipInfo>();

        internal BaseMotionInfo(AnimatorControllerPlayable controller) => this.controller = controller;

        internal static BaseMotionInfo FromManager(object module)
        {
            // Gesture Manager exposes no public Base layer getter. Missing metadata is harmless.
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var layers = module?.GetType().GetField("_layers", flags)?.GetValue(module) as IDictionary;
            var layer = layers?[VRCAvatarDescriptor.AnimLayerType.Base];
            return layer?.GetType().GetField("Playable", flags)?.GetValue(layer) is AnimatorControllerPlayable playable
                ? new BaseMotionInfo(playable) : null;
        }

        internal static bool IsProxy(string name) =>
            name != null && name.StartsWith("proxy_", StringComparison.Ordinal);

        internal AnimationClip CurrentClip
        {
            get
            {
                if (!controller.IsValid() || controller.GetLayerCount() == 0) return null;
                controller.GetCurrentAnimatorClipInfo(0, clips);
                float highest = 0;
                AnimationClip current = null;
                foreach (var sample in clips)
                {
                    if (!sample.clip || sample.weight <= highest) continue;
                    current = sample.clip;
                    highest = sample.weight;
                }
                return current;
            }
        }
    }
}

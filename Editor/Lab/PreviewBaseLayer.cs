using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using Object = UnityEngine.Object;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    // Gesture Manager wraps the Base controller itself. A nested AnimatorOverrideController
    // drops the first set of overrides, so remap a temporary copy of the controller graph.
    internal sealed class PreviewBaseLayer : IDisposable
    {
        private readonly Dictionary<Object, Object> copies = new Dictionary<Object, Object>();
        private readonly List<Object> owned = new List<Object>();
        private readonly Dictionary<AnimationClip, string> labels = new Dictionary<AnimationClip, string>();
        private readonly Dictionary<AnimationClip, AnimationClip> overrides = new Dictionary<AnimationClip, AnimationClip>();
        private readonly Func<string, AnimationClip> registered;
        private VRCAvatarDescriptor descriptor;
        private VRCAvatarDescriptor.CustomAnimLayer original;
        private int index;
        private RuntimeAnimatorController installed;
        internal bool Installed => descriptor && installed;
        internal string BaseName { get; private set; } = "Base";

        internal PreviewBaseLayer(Func<string, AnimationClip> registered) => this.registered = registered;

        internal string Label(AnimationClip clip)
        {
            if (!clip) return "—";
            if (labels.TryGetValue(clip, out var source)) return source + "  /  " + clip.name;
            if (PreviewMotion.Slot(clip) != null) return Tr("SDK プロキシ  /  ", "SDK proxy  /  ") + clip.name;
            return Tr("実クリップ  /  ", "Original  /  ") + clip.name;
        }

        internal void Install(GameObject copy, bool replace)
        {
            var d = copy.GetComponent<VRCAvatarDescriptor>();
            if (!d || d.baseAnimationLayers == null) return;
            index = Array.FindIndex(d.baseAnimationLayers, x => x.type == VRCAvatarDescriptor.AnimLayerType.Base);
            if (index < 0) return;
            var layer = d.baseAnimationLayers[index];
            original = layer;
            bool standard = layer.isDefault || !d.customizeAnimationLayers;
            var controller = standard ? StandaloneDriver.DefaultController(layer.type) : layer.animatorController;
            if (controller) BaseName = standard ? "Base  /  SDK" : "Base  /  " + controller.name;
            if (!replace) return;
            installed = CreateController(controller);
            if (!installed || installed == controller) return;
            descriptor = d;
            layer.animatorController = installed;
            layer.isDefault = false;
            d.baseAnimationLayers[index] = layer;
        }

        internal RuntimeAnimatorController CreateController(RuntimeAnimatorController source)
        {
            var controller = source;
            if (source is AnimatorOverrideController existing)
            {
                controller = existing.runtimeAnimatorController;
                var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
                existing.GetOverrides(pairs);
                foreach (var pair in pairs)
                    if (pair.Value) overrides[pair.Key] = pair.Value;
            }
            if (!(controller is AnimatorController graph)) return source;
            bool changed = false;
            foreach (var key in graph.animationClips.Distinct())
            {
                if (!key) continue;
                var clip = overrides.TryGetValue(key, out var custom) ? custom : key;
                var slot = PreviewMotion.Slot(clip);
                if (slot == null) continue;
                var replacement = registered(slot);
                bool user = PreviewMotionSettings.Usable(replacement);
                if (!user)
                {
                    replacement = PreviewMotion.BuiltIn(slot);
                    if (!PreviewMotionSettings.Usable(replacement)) continue;
                }
                overrides[key] = replacement;
                labels[replacement] = user ? Tr("代替・登録", "Custom preview") : Tr("代替・内蔵", "Built-in preview");
                changed = true;
            }
            if (!changed) return source;
            var root = CloneNode(graph);
            // Transitions can reference other states cyclically. Visit each copy once.
            while (pending.Count != 0) RemapReferences(pending.Dequeue());
            return (AnimatorController)root;
        }

        private readonly Queue<Object> pending = new Queue<Object>();

        private Object CloneNode(Object node)
        {
            if (!node) return null;
            if (node is AnimationClip clip) return overrides.TryGetValue(clip, out var replacement) ? replacement : clip;
            if (!(node is AnimatorController || node is AnimatorStateMachine || node is AnimatorState ||
                node is AnimatorTransitionBase || node is BlendTree)) return node;
            if (copies.TryGetValue(node, out var existing)) return existing;

            // Instantiate can duplicate the linked states too, breaking the source-to-copy map.
            var clone = (Object)Activator.CreateInstance(node.GetType());
            EditorUtility.CopySerialized(node, clone);
            clone.hideFlags = HideFlags.HideAndDontSave;
            copies.Add(node, clone);
            pending.Enqueue(node);
            owned.Add(clone);
            return clone;
        }

        private void RemapReferences(Object source)
        {
            using (var originalData = new SerializedObject(source))
            using (var data = new SerializedObject(copies[source]))
            {
                var item = originalData.GetIterator();
                bool enter = true;
                while (item.Next(enter))
                {
                    enter = item.propertyType == SerializedPropertyType.Generic;
                    if (item.propertyType != SerializedPropertyType.ObjectReference) continue;
                    var before = item.objectReferenceValue;
                    var after = CloneNode(before);
                    if (before != after) data.FindProperty(item.propertyPath).objectReferenceValue = after;
                }
                data.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        public void Dispose()
        {
            if (descriptor && descriptor.baseAnimationLayers.Length > index &&
                descriptor.baseAnimationLayers[index].animatorController == installed)
                descriptor.baseAnimationLayers[index] = original;
            foreach (var obj in owned)
                if (obj && !EditorUtility.IsPersistent(obj)) Object.DestroyImmediate(obj);
            owned.Clear();
            pending.Clear();
            copies.Clear();
            labels.Clear();
            overrides.Clear();
        }
    }
}

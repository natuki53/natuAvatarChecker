using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Layer = VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.AnimLayerType;

namespace VrcAvatarChecker
{
    internal interface ILabDriver : IDisposable
    {
        bool Ready { get; }
        bool Locked { get; }
        BaseMotionInfo BaseMotion { get; }
        void Send(LabMotion motion);
    }

    // A small local graph for the Lab copy only. No Gesture Manager assembly or EX menu required.
    internal sealed class StandaloneDriver : ILabDriver
    {
        private const string Samples = "Packages/com.vrchat.avatars/Samples/AV3 Demo Assets/Animation/";
        private readonly Dictionary<string, Action<float>> parameters = new Dictionary<string, Action<float>>();
        private PlayableGraph graph;
        public BaseMotionInfo BaseMotion { get; private set; }
        public bool Ready => graph.IsValid();
        public bool Locked => false;
        public int Left { get; private set; }
        public int Right { get; private set; }
        internal readonly List<VRCExpressionParameters.Parameter> Controls = new List<VRCExpressionParameters.Parameter>();
        private readonly Dictionary<string, float> values = new Dictionary<string, float>();

        public StandaloneDriver(GameObject copy, bool previewInstalled = false)
        {
            var animator = copy.GetComponent<Animator>();
            var descriptor = copy.GetComponent<VRCAvatarDescriptor>();
            if (!animator || !descriptor) return;
            graph = PlayableGraph.Create("natuAvatarChecker Studio");
            try
            {
                animator.runtimeAnimatorController = null;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var mixer = AnimationLayerMixerPlayable.Create(graph, 5);
                AnimationPlayableOutput.Create(graph, "Studio", animator).SetSourcePlayable(mixer);
                var layers = new[] { Layer.Base, Layer.Additive, Layer.Gesture, Layer.FX };
                for (int i = 0; i < layers.Length; i++)
                {
                    var kind = layers[i];
                    var config = descriptor.baseAnimationLayers.FirstOrDefault(x => x.type == kind);
                    bool standard = !descriptor.customizeAnimationLayers || config.isDefault;
                    if (kind == Layer.Base && previewInstalled) standard = false;
                    var controller = standard ? DefaultController(kind) : config.animatorController;
                    if (!controller) continue;
                    var playable = AnimatorControllerPlayable.Create(graph, controller);
                    int port = i + 1;
                    mixer.ConnectInput(port, playable, 0, 1);
                    if (kind == Layer.Base) BaseMotion = new BaseMotionInfo(playable);
                    if (kind == Layer.Additive) mixer.SetLayerAdditive((uint)port, true);
                    var mask = standard ? null : config.mask;
                    if (!mask && kind == Layer.FX) mask = Mask("vrc_FXNoMusclesIkTransforms");
                    if (!mask && standard && kind == Layer.Gesture) mask = Mask("vrc_HandsOnly");
                    if (mask) mixer.SetLayerMaskFromAvatarMask((uint)port, mask);
                    CacheParameters(playable);
                }
                if (descriptor.expressionParameters && descriptor.expressionParameters.parameters != null)
                    foreach (var p in descriptor.expressionParameters.parameters)
                    {
                        if (p == null || string.IsNullOrEmpty(p.name) || !parameters.ContainsKey(p.name) ||
                            values.ContainsKey(p.name)) continue;
                        Controls.Add(p);
                        values[p.name] = p.defaultValue;
                        Set(p.name, p.defaultValue);
                    }
                Set("IsLocal", 1);
                Set("TrackingType", 3);
                Set("AvatarVersion", 3);
                Set("Grounded", 1);
                Set("Upright", 1);
                Set("ScaleFactor", 1);
                Set("ScaleFactorInverse", 1);
                Set("IsAnimatorEnabled", 1);
                Set("VRMode", 0);
                Set("AFK", 0);
                Set("Seated", 0);
                SetHands(0, 0);
                graph.Play();
                graph.Evaluate(0);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private static AvatarMask Mask(string name) =>
            AssetDatabase.LoadAssetAtPath<AvatarMask>(Samples + "Masks/" + name + ".mask");

        internal static RuntimeAnimatorController DefaultController(Layer kind)
        {
            if (kind == Layer.FX) return null;
            string name = kind == Layer.Base ? "LocomotionLayer" : kind == Layer.Gesture ? "HandsLayer2" : "IdleLayer";
            return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Samples + "Controllers/vrc_AvatarV3" + name + ".controller");
        }

        private void CacheParameters(AnimatorControllerPlayable playable)
        {
            for (int i = 0; i < playable.GetParameterCount(); i++)
            {
                var p = playable.GetParameter(i);
                int hash = p.nameHash;
                if (playable.IsParameterControlledByCurve(hash)) continue;
                Action<float> setter;
                switch (p.type)
                {
                    case AnimatorControllerParameterType.Float: setter = v => playable.SetFloat(hash, v); break;
                    case AnimatorControllerParameterType.Int: setter = v => playable.SetInteger(hash, Mathf.RoundToInt(v)); break;
                    case AnimatorControllerParameterType.Bool: setter = v => playable.SetBool(hash, v > 0.5f); break;
                    default: continue;
                }
                parameters.TryGetValue(p.name, out var other);
                parameters[p.name] = other + setter;
            }
        }

        private void Set(string name, float value)
        {
            if (parameters.TryGetValue(name, out var write)) write(value);
        }

        internal float Value(string name) => values[name];

        internal void Change(string name, float value)
        {
            if (!Ready || !values.ContainsKey(name)) return;
            values[name] = value;
            Set(name, value);
        }

        public void SetHands(int left, int right)
        {
            Left = left;
            Right = right;
            Set("GestureLeft", left);
            Set("GestureRight", right);
            Set("GestureLeftWeight", left == 0 ? 0 : 1);
            Set("GestureRightWeight", right == 0 ? 0 : 1);
        }

        public void Send(LabMotion motion)
        {
            if (!Ready) return;
            var v = motion.Velocity;
            Set("VelocityX", v.x);
            Set("VelocityY", v.y);
            Set("VelocityZ", v.z);
            Set("VelocityMagnitude", v.magnitude);
            Set("Grounded", motion.Grounded ? 1 : 0);
            Set("AngularY", motion.AngularY);
            Set("Upright", motion.Upright);
        }

        public void Dispose()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}

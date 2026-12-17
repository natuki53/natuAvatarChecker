using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;
using VRC.SDKBase;
using Menu = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu;
using Parameters = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters;

namespace VrcAvatarChecker.Tests
{
    public class ModificationTests
    {
        private readonly List<Object> owned = new();
        private GameObject root;
        private VRCAvatarDescriptor avatar;
        private Menu menu;
        private Parameters parameters;

        private T Own<T>(T obj) where T : Object { owned.Add(obj); return obj; }

        private GameObject Child(string name, GameObject parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent((parent ? parent : root).transform, false);
            return go;
        }

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Avatar");
            avatar = root.AddComponent<VRCAvatarDescriptor>();
            avatar.customExpressions = true;
            avatar.expressionsMenu = menu = Own(ScriptableObject.CreateInstance<Menu>());
            menu.controls = new List<Menu.Control>();
            avatar.expressionParameters = parameters = Own(ScriptableObject.CreateInstance<Parameters>());
            parameters.parameters = new[] { new Parameters.Parameter { name = "Hat", networkSynced = true, valueType = Parameters.ValueType.Bool } };
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            foreach (var obj in owned) if (obj) Object.DestroyImmediate(obj);
            owned.Clear();
        }

        private AvatarCheckReport Run(System.Action<CheckContext> inspect)
        {
            using var ws = AvatarWorkspace.Create(root, false);
            var ctx = new CheckContext
            {
                Report = new AvatarCheckReport("Test", "Test"), Workspace = ws, OriginalDescriptor = avatar,
                CopyDescriptor = ws.Copy.GetComponent<VRCAvatarDescriptor>(),
                Options = new CheckOptions { ApplyNdmf = false, CaptureLighting = false, CaptureFallback = false }
            };
            inspect(ctx);
            return ctx.Report;
        }

        [Test]
        public void DeepSharedMenuIsValidButCycleAndNineControlsAreNot()
        {
            var page = menu;
            for (var i = 0; i < 10; i++)
            {
                var next = Own(ScriptableObject.CreateInstance<Menu>());
                next.controls = new List<Menu.Control>();
                page.controls.Add(new Menu.Control { type = Menu.Control.ControlType.SubMenu, subMenu = next });
                page = next;
            }
            menu.controls.Add(new Menu.Control { type = Menu.Control.ControlType.SubMenu, subMenu = page });
            Assert.IsEmpty(Run(ExpressionChecks.Run).Items);
            page.controls.Add(new Menu.Control { type = Menu.Control.ControlType.SubMenu, subMenu = menu });
            for (int i = 0; i < 8; i++) page.controls.Add(new Menu.Control { type = Menu.Control.ControlType.Button });
            Assert.AreEqual(2, Run(ExpressionChecks.Run).ErrorCount);
        }

        [Test]
        public void CheckMenuAxesAndAllowOptionalParameter()
        {
            var radial = new Menu.Control { name = "Size", type = Menu.Control.ControlType.RadialPuppet,
                subParameters = new[] { new Menu.Control.Parameter { name = "Hat" } } };
            menu.controls.Add(radial);
            Assert.AreEqual(1, Run(ExpressionChecks.Run).ErrorCount);
            parameters.parameters[0].valueType = Parameters.ValueType.Float;
            Assert.IsEmpty(Run(ExpressionChecks.Run).Items);
            radial.parameter = new Menu.Control.Parameter { name = "OldHat" };
            var report = Run(ExpressionChecks.Run);
            Assert.AreEqual(1, report.ErrorCount);
            StringAssert.Contains("OldHat", report.Items.Single().message);
            Assert.IsTrue(report.Metrics.Any(m => m.value.Contains("Synced ON")));
        }

        [Test]
        public void UndefinedHiddenSubParametersAreSdkErrors()
        {
            parameters.parameters[0].valueType = Parameters.ValueType.Float;
            // Changed from a puppet: the stale entries remain serialized but are not shown.
            menu.controls.Add(new Menu.Control { name = "Toggle", type = Menu.Control.ControlType.Toggle,
                subParameters = new[] { new Menu.Control.Parameter { name = "OldAxis" } } });
            menu.controls.Add(new Menu.Control { name = "Stick", type = Menu.Control.ControlType.TwoAxisPuppet,
                subParameters = new[] { new Menu.Control.Parameter { name = "Hat" }, new Menu.Control.Parameter { name = "Hat" },
                    new Menu.Control.Parameter { name = "OldUp" }, new Menu.Control.Parameter { name = "OldDown" } } });
            var report = Run(ExpressionChecks.Run);
            Assert.AreEqual(3, report.ErrorCount);
            foreach (var name in new[] { "OldAxis", "OldUp", "OldDown" })
                Assert.IsTrue(report.Items.Any(i => i.message.Contains(name) && i.hint.Contains("SDK")));
        }

        [Test]
        public void HiddenBoolIsNotAnAxisAndDoesNotAppearInMetrics()
        {
            var control = new Menu.Control { name = "Switch", type = Menu.Control.ControlType.Toggle,
                subParameters = new[] { new Menu.Control.Parameter { name = "Hat" }, new Menu.Control.Parameter { name = "" } } };
            menu.controls.Add(control);
            var report = Run(ExpressionChecks.Run);
            Assert.IsEmpty(report.Items);
            Assert.IsFalse(report.Metrics.Any(m => m.value.Contains("Synced ON")));
            control.type = Menu.Control.ControlType.RadialPuppet;
            Assert.AreEqual(1, Run(ExpressionChecks.Run).ErrorCount);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AnchorOverrideUsesProcessedValues(bool unified)
        {
            Child("A").AddComponent<MeshRenderer>().probeAnchor = root.transform;
            var b = Child("B").AddComponent<MeshRenderer>();
            b.probeAnchor = unified ? b.transform : root.transform;
            var report = Run(ctx =>
            {
                var copy = ctx.Copy.transform.Find("B");
                copy.GetComponent<MeshRenderer>().probeAnchor = unified ? ctx.Copy.transform : copy;
                LightingChecks.Run(ctx);
            });
            Assert.AreEqual(unified ? 0 : 1, report.WarnCount);
        }

        [Test]
        public void ContactAllowsExternalSenderAndReportsInvalidConfiguration()
        {
            var r = Child("Touch").AddComponent<VRCContactReceiver>();
            r.allowOthers = true;
            r.allowSelf = false;
            r.collisionTags = new List<string> { "SomeExternalSender" };
            Assert.IsEmpty(Run(ComponentChecks.Run).Items);
            r.collisionTags.Clear();
            r.allowOthers = false;
            Assert.AreEqual(2, Run(ComponentChecks.Run).WarnCount);
        }

        [Test]
        public void PhysBoneLeafBranchesNeedEndpointsButIgnoredBranchesDoNotCount()
        {
            var pb = Child("Hair").AddComponent<VRCPhysBone>();
            Child("A", pb.gameObject);
            var b = Child("B", pb.gameObject);
            pb.endpointPosition = Vector3.zero;
            Assert.AreEqual(1, Run(PhysBoneChecks.Run).WarnCount);
            pb.endpointPosition = Vector3.up;
            Assert.IsEmpty(Run(PhysBoneChecks.Run).Items);
            pb.endpointPosition = Vector3.zero;
            pb.ignoreTransforms = new List<Transform> { b.transform };
            Assert.IsEmpty(Run(PhysBoneChecks.Run).Items);
            pb.ignoreTransforms.Clear();
            Child("End", b);
            Assert.IsEmpty(Run(PhysBoneChecks.Run).Items);
        }

        [Test]
        public void OverlapExcludesTerminalBonesAndDisabledComponents()
        {
            var hair = Child("Hair");
            var end = Child("End", hair);
            Child("A").AddComponent<VRCPhysBone>().rootTransform = hair.transform;
            var second = Child("B").AddComponent<VRCPhysBone>();
            second.rootTransform = end.transform;
            second.endpointPosition = Vector3.up;
            Assert.IsEmpty(Run(PhysBoneChecks.Run).Items);
            second.rootTransform = hair.transform;
            Assert.AreEqual(1, Run(PhysBoneChecks.Run).WarnCount);
            second.enabled = false;
            Assert.IsEmpty(Run(PhysBoneChecks.Run).Items);
        }

        [Test]
        public void ExcludeSdkMaAndDummyMarkersButKeepRealMissingPaths()
        {
            var clip = Own(new AnimationClip());
            foreach (var path in new[] { "__vrc_internal_empty", "__MA/ShapeChanger/PrepassPlaceholder", "dummy", "Dummy", "__MyHat" })
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(GameObject), "m_IsActive"), AnimationCurve.Constant(0, 1, 1));
            var report = Run(ctx =>
            {
                ctx.Animations.Motion(ctx, VRCAvatarDescriptor.AnimLayerType.FX, null, "Show", clip, new());
                ctx.Animations.Report(ctx);
            });
            StringAssert.Contains("__MyHat", report.Metrics.Single().value);
        }

        [Test]
        public void AnimationChecksBothCurveTypesAndRespectsOverrides()
        {
            var clip = Own(new AnimationClip { name = "HatToggle" });
            var replacement = Own(new AnimationClip { name = "Repaired" });
            var material = Own(new Material(Shader.Find("Standard")));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("OldHat", typeof(GameObject), "m_IsActive"), AnimationCurve.Constant(0, 1, 1));
            AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("OldHat", typeof(MeshRenderer), "m_Materials.Array.data[0]"),
                new[] { new ObjectReferenceKeyframe { time = 0, value = material } });
            var overrides = new Dictionary<AnimationClip, AnimationClip>();
            void Inspect(CheckContext ctx)
            {
                ctx.Animations.Motion(ctx, VRCAvatarDescriptor.AnimLayerType.FX, null, "Show", clip, overrides);
                ctx.Animations.Report(ctx);
            }
            var report = Run(Inspect);
            Assert.AreEqual(2, report.Metrics.Count(m => m.value.Contains("OldHat")));
            Assert.AreEqual(0, report.WarnCount);
            overrides[clip] = replacement;
            Assert.IsEmpty(Run(Inspect).Items);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TrackingRestoreIsCheckedAcrossStates(bool restore)
        {
            var off = Own(ScriptableObject.CreateInstance<VRCAnimatorTrackingControl>());
            var on = Own(ScriptableObject.CreateInstance<VRCAnimatorTrackingControl>());
            off.trackingMouth = VRC_AnimatorTrackingControl.TrackingType.Animation;
            on.trackingMouth = VRC_AnimatorTrackingControl.TrackingType.Tracking;
            var report = Run(ctx =>
            {
                ctx.Animations.Behaviour(ctx, off, "Smile");
                if (restore) ctx.Animations.Behaviour(ctx, on, "Reset");
                ctx.Animations.Report(ctx);
            });
            Assert.AreEqual(restore ? 0 : 1, report.InfoCount);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RandomDriverOnSyncedValueChecksLocalOnly(bool local)
        {
            var driver = Own(ScriptableObject.CreateInstance<VRCAvatarParameterDriver>());
            driver.localOnly = local;
            driver.parameters = new() { new() { name = "Hat", type = VRC_AvatarParameterDriver.ChangeType.Random } };
            var report = Run(ctx =>
            {
                ctx.Animations.Behaviour(ctx, driver, "Random");
                ctx.Animations.Report(ctx);
            });
            Assert.AreEqual(local ? 0 : 1, report.InfoCount);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GestureTransformAndAnimatedPhysBone(bool blocked)
        {
            var hair = Child("Hair");
            Child("End", hair);
            var pb = hair.AddComponent<VRCPhysBone>();
            pb.isAnimated = !blocked;
            var mask = Own(new AvatarMask { transformCount = 1 });
            mask.SetTransformPath(0, "Hair");
            mask.SetTransformActive(0, blocked);
            var clip = Own(new AnimationClip());
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Hair", typeof(Transform), "m_LocalPosition.x"), AnimationCurve.Linear(0, 0, 1, 1));
            var report = Run(ctx =>
            {
                ctx.Animations.AddFxMask(mask);
                ctx.Animations.Motion(ctx, VRCAvatarDescriptor.AnimLayerType.Gesture, null, "Move", clip, new());
                ctx.Animations.Report(ctx);
                PhysBoneChecks.Run(ctx);
            });
            Assert.AreEqual(blocked ? 2 : 0, report.InfoCount);
        }

        [TestCase(false, true, false, false)]
        [TestCase(true, false, false, false)]
        [TestCase(true, true, false, true)]
        [TestCase(false, true, true, false)]
        [TestCase(true, true, true, true)]
        public void FxPhysBoneNeedsBothFirstAndCurrentLayerMasks(bool first, bool current, bool useTree, bool expected)
        {
            var hair = Child("Hair");
            Child("End", hair);
            hair.AddComponent<VRCPhysBone>().isAnimated = false;
            AvatarMask Mask(bool enabled)
            {
                var mask = Own(new AvatarMask { transformCount = 1 });
                mask.SetTransformPath(0, "Hair");
                mask.SetTransformActive(0, enabled);
                return mask;
            }

            var controller = Own(new AnimatorController());
            controller.AddLayer("Base");
            controller.AddLayer("Move");
            var layers = controller.layers;
            foreach (var layer in layers) Own(layer.stateMachine);
            layers[0].avatarMask = Mask(first);
            layers[1].avatarMask = Mask(current);
            layers[1].defaultWeight = 1;
            var clip = Own(new AnimationClip());
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Hair", typeof(Transform), "m_LocalPosition.x"),
                AnimationCurve.Linear(0, 0, 1, 1));
            var state = Own(layers[1].stateMachine.AddState("Move"));
            if (useTree)
            {
                var tree = Own(new BlendTree());
                tree.AddChild(clip);
                state.motion = tree;
            }
            else state.motion = clip;
            controller.layers = layers;
            avatar.customizeAnimationLayers = true;
            avatar.baseAnimationLayers = new[] { new VRCAvatarDescriptor.CustomAnimLayer {
                type = VRCAvatarDescriptor.AnimLayerType.FX, isDefault = false, animatorController = controller } };
            var report = Run(ctx => { AnimatorChecks.Run(ctx); PhysBoneChecks.Run(ctx); });
            Assert.AreEqual(expected, report.Items.Any(i => i.message.Contains("Is Animated")));
        }

        [Test]
        public void AvatarMaskBlocksAddedChildBonesWithoutOwnEntry()
        {
            // Unity 2022.3 does not animate a transform missing from a non-empty mask,
            // even when its parent entry is enabled.
            var mask = Own(new AvatarMask { transformCount = 2 });
            mask.SetTransformPath(0, "Armature");
            mask.SetTransformActive(0, false);
            mask.SetTransformPath(1, "Armature/LeftHand");
            mask.SetTransformActive(1, true);
            Assert.IsTrue(AnimationUsage.Allows(mask, "Armature/LeftHand"));
            Assert.IsFalse(AnimationUsage.Allows(mask, "Armature"));
            Assert.IsFalse(AnimationUsage.Allows(mask, "Armature/LeftHand/AddedRing"));
            Assert.IsFalse(AnimationUsage.Allows(mask, "UnlistedProp"));
            Assert.IsTrue(AnimationUsage.Allows(Own(new AvatarMask()), "Armature/LeftHand/AddedRing"));
        }

        [Test]
        public void ContactTagCaseIsOnlyAdvice()
        {
            var receiver = Child("Touch").AddComponent<VRCContactReceiver>();
            receiver.allowSelf = true;
            receiver.collisionTags = new List<string> { "TouchHat" };
            var sender = Child("Sender").AddComponent<VRCContactSender>();
            sender.collisionTags = new List<string> { "touchhat" };
            Assert.AreEqual(1, Run(ComponentChecks.Run).InfoCount);
            sender.collisionTags.Add("TouchHat");
            Assert.IsEmpty(Run(ComponentChecks.Run).Items);
        }

        [Test]
        public void QuestListsUnsupportedComponentsWithoutChangingPcResult()
        {
            Child("Light").AddComponent<Light>();
            var report = Run(ctx => { ctx.Report.Platform = AvatarPlatform.Quest; ComponentChecks.Run(ctx); });
            Assert.IsTrue(report.Items.Any(i => i.message.Contains("Quest") && i.message.Contains("Light")));
            Assert.IsFalse(Run(ComponentChecks.Run).Items.Any(i => i.message.Contains("Quest")));
        }

        [Test]
        public void StreamingRequiredOnlyForIncludedMipmappedTextures()
        {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/CheckerStreamingTest.png");
            var image = Own(new Texture2D(32, 32));
            var mesh = Child("Cube");
            var renderer = mesh.AddComponent<MeshRenderer>();
            mesh.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var mat = Own(new Material(Shader.Find("Standard")));
            renderer.sharedMaterial = mat;
            try
            {
                System.IO.File.WriteAllBytes(path, image.EncodeToPNG());
                AssetDatabase.ImportAsset(path);
                int Check(bool mip, bool streaming)
                {
                    var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                    importer.mipmapEnabled = mip;
                    importer.streamingMipmaps = streaming;
                    importer.SaveAndReimport();
                    mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    return Run(MaterialChecks.Run).Items.Count(i => i.message.Contains("Streaming Mip Maps"));
                }
                Assert.AreEqual(0, Check(false, false));
                Assert.AreEqual(0, Check(true, true));
                Assert.AreEqual(1, Check(true, false));
                mesh.tag = "EditorOnly";
                Assert.AreEqual(0, Check(true, false));
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        [TestCase(true, 1f)]
        [TestCase(false, 1f)]
        // FBX imports often leave a 100x scale on the renderer.
        [TestCase(true, 100f)]
        [TestCase(false, 100f)]
        public void BoundsCheckUsesDeformedVertices(bool tooSmall, float scale)
        {
            var go = Child("Sleeve");
            go.transform.localScale = Vector3.one * scale;
            var bone = Child("Shoulder");
            bone.transform.localPosition = Vector3.up;
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            var mesh = Own(new Mesh());
            mesh.vertices = new[] { Vector3.up, Vector3.up + Vector3.right, Vector3.up + Vector3.forward }
                .Select(v => v / scale).ToArray();
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.bindposes = new[] { bone.transform.worldToLocalMatrix * go.transform.localToWorldMatrix };
            mesh.boneWeights = Enumerable.Repeat(new BoneWeight { boneIndex0 = 0, weight0 = 1 }, 3).ToArray();
            smr.sharedMesh = mesh;
            smr.bones = new[] { bone.transform };
            smr.rootBone = bone.transform;
            smr.localBounds = new Bounds(new Vector3(0.5f, 0, 0.5f), tooSmall ? Vector3.one * 0.1f : Vector3.one * 1.1f);
            var report = Run(MaterialChecks.Run);
            Assert.AreEqual(tooSmall, report.Items.Any(i => i.message.Contains("Bounds") || i.message.Contains("bounds")));
        }

        [TestCase(1f, 0.1f, true)]
        [TestCase(100f, 0.1f, true)]
        [TestCase(0.01f, 0.003f, false)]
        [TestCase(1f, 0.003f, false)]
        public void BoundsToleranceUsesWorldUnits(float rootScale, float excess, bool expected)
        {
            var smr = Child("Sleeve").AddComponent<SkinnedMeshRenderer>();
            var bone = Child("Shoulder").transform;
            bone.localScale = new Vector3(rootScale, 1, 1);
            var mesh = Own(new Mesh());
            mesh.vertices = new[] { Vector3.zero, Vector3.right * (0.1f + excess), Vector3.up * 0.05f };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.bindposes = new[] { bone.worldToLocalMatrix * smr.transform.localToWorldMatrix };
            mesh.boneWeights = Enumerable.Repeat(new BoneWeight { boneIndex0 = 0, weight0 = 1 }, 3).ToArray();
            smr.sharedMesh = mesh;
            smr.bones = new[] { bone };
            smr.rootBone = bone;
            smr.localBounds = new Bounds(Vector3.zero, new Vector3(0.2f / rootScale, 0.2f, 0.2f));
            Assert.AreEqual(expected, Run(MaterialChecks.Run).Items.Any(i => i.message.Contains("Bounds") || i.message.Contains("bounds")));
        }

        [Test]
        public void BlendshapeSyncHonorsRenamingAndDetectsBrokenReferences()
        {
            var type = System.Type.GetType("nadena.dev.modular_avatar.core.ModularAvatarBlendshapeSync, nadena.dev.modular-avatar.core");
            if (type == null) Assert.Ignore("Requires Modular Avatar");
            GameObject Shape(string name)
            {
                var go = Child(name);
                var mesh = Own(new Mesh { vertices = new[] { Vector3.zero } });
                mesh.AddBlendShapeFrame(name, 100, new[] { Vector3.one }, null, null);
                go.AddComponent<SkinnedMeshRenderer>().sharedMesh = mesh;
                return go;
            }
            Component Link(GameObject from, GameObject to, string key)
            {
                var c = to.AddComponent(type);
                using var so = new SerializedObject(c);
                var list = so.FindProperty("Bindings");
                list.arraySize = 1;
                var binding = list.GetArrayElementAtIndex(0);
                binding.FindPropertyRelative("ReferenceMesh.referencePath").stringValue = from.name;
                binding.FindPropertyRelative("Blendshape").stringValue = key;
                binding.FindPropertyRelative("LocalBlendshape").stringValue = to.name;
                so.ApplyModifiedPropertiesWithoutUndo();
                return c;
            }
            var body = Shape("Body");
            var dress = Shape("Dress");
            Link(body, dress, body.name);
            Assert.IsEmpty(Run(ModularAvatarChecks.Run).Items);
            Link(dress, Shape("Tie"), dress.name);
            Assert.AreEqual(1, Run(ModularAvatarChecks.Run).WarnCount);
            Link(body, Shape("Ribbon"), "Nonexistent");
            Assert.AreEqual(2, Run(ModularAvatarChecks.Run).WarnCount);
            // A source without a SkinnedMeshRenderer is reported, not thrown.
            Link(Child("Bone"), Shape("Bow"), "Bow");
            Assert.AreEqual(3, Run(ModularAvatarChecks.Run).WarnCount);
        }

        [Test]
        public void MeshRendererWithoutFilterIsReportedWithoutStoppingChecks()
        {
            Child("Broken").AddComponent<MeshRenderer>();
            var report = Run(MaterialChecks.Run);
            Assert.IsTrue(report.Items.Any(i => i.message.Contains("Broken")));
        }

        [Test]
        public void MergeArmatureRejectsSelfAndAcceptsBaseArmature()
        {
            var type = System.Type.GetType("nadena.dev.modular_avatar.core.ModularAvatarMergeArmature, nadena.dev.modular-avatar.core");
            if (type == null) Assert.Ignore("Requires Modular Avatar");
            Child("BaseRig");
            var c = Child("OutfitRig").AddComponent(type);
            using var so = new SerializedObject(c);
            var path = so.FindProperty("mergeTarget.referencePath");
            path.stringValue = "OutfitRig";
            so.ApplyModifiedPropertiesWithoutUndo();
            Assert.AreEqual(1, Run(ModularAvatarChecks.Run).WarnCount);
            path.stringValue = "BaseRig";
            so.ApplyModifiedPropertiesWithoutUndo();
            Assert.IsEmpty(Run(ModularAvatarChecks.Run).Items);
        }

        [Test]
        public void ConstraintReferenceCurveIsNotAWeightCurve()
        {
            var go = Child("Item");
            go.AddComponent<UnityEngine.Animations.ParentConstraint>();
            var clip = Own(new AnimationClip());
            var type = typeof(UnityEngine.Animations.ParentConstraint);
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Item", type, "m_Weight"), AnimationCurve.Linear(0, 0, 1, 1));
            void Inspect(CheckContext ctx)
            {
                ctx.Animations.Motion(ctx, VRCAvatarDescriptor.AnimLayerType.FX, null, "PickUp", clip, new());
                ctx.Animations.Report(ctx);
            }
            Assert.IsEmpty(Run(Inspect).Items);
            AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("Item", type, "m_Sources.Array.data[0].sourceTransform"),
                new[] { new ObjectReferenceKeyframe { time = 0, value = root.transform } });
            Assert.AreEqual(1, Run(Inspect).InfoCount);
        }

        [Test]
        public void CrossPlatformNamesAloneAreNotWarnings()
        {
            var other = Own(new GameObject("Other")).AddComponent<VRCAvatarDescriptor>();
            var p = Own(ScriptableObject.CreateInstance<Parameters>());
            other.customExpressions = true;
            other.expressionParameters = p;
            p.parameters = new[] { new Parameters.Parameter { name = "Cap", valueType = Parameters.ValueType.Bool, networkSynced = true } };
            var snapshot = new PlatformComparison(avatar);
            var options = new CheckOptions { ApplyNdmf = false, ComparisonAvatar = other.gameObject };
            var report = new AvatarCheckReport("Test", "Test");
            snapshot.Compare(root, options, report);
            Assert.AreEqual(0, report.WarnCount);
            Assert.AreEqual(1, report.InfoCount);
            p.parameters[0].valueType = Parameters.ValueType.Float;
            snapshot.Compare(root, options, report);
            Assert.AreEqual(1, report.WarnCount);
        }

        [Test]
        public void CrossPlatformSlotsSkipLocalOnlyParameters()
        {
            parameters.parameters = new[]
            {
                new Parameters.Parameter { name = "Hat", networkSynced = true, valueType = Parameters.ValueType.Bool },
                new Parameters.Parameter { name = "Local", networkSynced = false, valueType = Parameters.ValueType.Int },
                new Parameters.Parameter { name = "Size", networkSynced = true, valueType = Parameters.ValueType.Float },
            };
            var other = Own(new GameObject("Other")).AddComponent<VRCAvatarDescriptor>();
            var p = Own(ScriptableObject.CreateInstance<Parameters>());
            other.customExpressions = true;
            other.expressionParameters = p;
            p.parameters = new[]
            {
                new Parameters.Parameter { name = "Hat", networkSynced = true, valueType = Parameters.ValueType.Bool },
                new Parameters.Parameter { name = "Size", networkSynced = true, valueType = Parameters.ValueType.Float },
            };
            var options = new CheckOptions { ApplyNdmf = false, ComparisonAvatar = other.gameObject };
            var report = new AvatarCheckReport("Test", "Test");
            new PlatformComparison(avatar).Compare(root, options, report);
            Assert.AreEqual(0, report.WarnCount);
            Assert.AreEqual(0, report.InfoCount);

            // Swapping the synced order still moves values to different slots.
            p.parameters = new[] { p.parameters[1], p.parameters[0] };
            report = new AvatarCheckReport("Test", "Test");
            new PlatformComparison(avatar).Compare(root, options, report);
            Assert.AreEqual(1, report.WarnCount);

            // Missing trailing slots format cleanly without blank placeholders.
            p.parameters = new[] { p.parameters[1] };
            report = new AvatarCheckReport("Test", "Test");
            new PlatformComparison(avatar).Compare(root, options, report);
            Assert.AreEqual(1, report.WarnCount);
            StringAssert.Contains("#2 Size (Float) /", report.Items.Single().message);
        }
    }
}

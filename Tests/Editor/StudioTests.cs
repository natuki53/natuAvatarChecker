using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace VrcAvatarChecker.Tests
{
    public class StudioTests
    {
        [Test]
        public void PreviewRestoresLostReferenceButRespectsExplicitClear()
        {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/PreviewTargetTest.prefab");
            var root = new GameObject("Avatar", typeof(VRCAvatarDescriptor));
            var window = ScriptableObject.CreateInstance<AvatarCheckerWindow>();
            try
            {
                var avatar = PrefabUtility.SaveAsPrefabAsset(root, path);
                Assert.IsNotNull(avatar);
                window.SetTarget(avatar);
                window.RememberPreviewTarget();
                // Simulate the lost scene reference without closing the test runner's scene.
                using var state = new SerializedObject(window);
                var target = state.FindProperty("target");
                target.objectReferenceValue = null;
                state.ApplyModifiedPropertiesWithoutUndo();
                window.RestorePreviewTarget();
                state.Update();
                Assert.AreEqual(avatar, target.objectReferenceValue);
                window.RememberPreviewTarget();
                window.SetTarget(null);
                window.RestorePreviewTarget();
                state.Update();
                Assert.IsNull(target.objectReferenceValue);
            }
            finally
            {
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(root);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void OpeningIssuesDirectlyShowsAllCategories()
        {
            var window = ScriptableObject.CreateInstance<AvatarCheckerWindow>();
            try
            {
                using var state = new SerializedObject(window);
                var category = state.FindProperty("categoryFilter");
                Assert.AreEqual(0, category.intValue);
                category.intValue = 3;
                state.ApplyModifiedPropertiesWithoutUndo();
                window.SelectTab(AvatarCheckerWindow.TabIssues);
                state.Update();
                Assert.AreEqual(0, category.intValue);
            }
            finally { Object.DestroyImmediate(window); }
        }

        [Test]
        public void AutomaticPreviewRendersOncePerPlayFrame()
        {
            var refresh = new PreviewRefresh();
            for (int frame = 0; frame < 144; frame++)
            {
                double now = frame / 144.0;
                Assert.IsTrue(refresh.Begin(now, CheckerPreferences.AutoFps, frame));
                Assert.IsFalse(refresh.Begin(now + 0.001, CheckerPreferences.AutoFps, frame));
            }
        }

        [TestCase(15)]
        [TestCase(24)]
        [TestCase(30)]
        [TestCase(60)]
        public void FixedPreviewKeepsCadenceAcrossUnevenRenderTimes(int fps)
        {
            var refresh = new PreviewRefresh();
            int rendered = 0;
            for (int frame = 0; frame < 720; frame++)
            {
                double now = frame / 144.0 + (frame % 2) * 0.001;
                if (refresh.Begin(now, fps, frame)) rendered++;
            }
            Assert.AreEqual(5 * fps, rendered);
            Assert.IsTrue(refresh.Begin(12.003, fps, 720));
            Assert.IsFalse(refresh.Due(12.004, fps));
            Assert.IsTrue(refresh.Begin(12.004, CheckerPreferences.AutoFps, 721));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void VerticalDragsMatchSceneViewWithOrWithoutMirroring(bool mirror)
        {
            var view = new StudioView();
            var down = new Vector2(0, 40); // IMGUI coordinates
            view.Begin(StudioView.Drag.Look);
            view.Move(down, 35, 400, mirror);
            Assert.Less((view.Rotation * Vector3.forward).y, 0);
            Assert.That(view.Offset.magnitude, Is.LessThan(0.001f));
            view.Reset();
            view.Begin(StudioView.Drag.Orbit);
            view.Move(down, 35, 400, mirror);
            Assert.Greater(view.Offset.y, 0);
            Assert.AreEqual(Vector3.zero, view.Pivot);
            view.Reset();
            view.Begin(StudioView.Drag.Zoom);
            view.Move(down, 35, 400, mirror);
            Assert.Greater(view.Zoom, 1);
            view.Begin(StudioView.Drag.Pan);
            view.Move(down, 35, 400, mirror);
            Assert.Greater(view.Pivot.y, 0);
        }

        [TestCase(0, 1, false, 0, 2)]
        [TestCase(0, 1, true, 0, 4)]
        [TestCase(1, 0, false, 2, 0)]
        [TestCase(-1, 0, true, -2, 0)]
        public void StandingSpeedUsesPlayerForces(int x, int z, bool run, int vx, int vz)
        {
            var motion = new LabMotion();
            var position = Vector3.zero;
            for (int i = 0; i < 25; i++)
                position = motion.Advance(position, 0, new Vector2(x, z), run, 0, 0.02f);
            Assert.AreEqual(vx, motion.Velocity.x, 0.001f);
            Assert.AreEqual(vz, motion.Velocity.z, 0.001f);
            Assert.AreEqual(run && z != 0, motion.Running);
        }

        [Test]
        public void CameraOrbitsSubjectButLooksAroundInPlace()
        {
            var view = new StudioView();
            view.Begin(StudioView.Drag.Orbit);
            view.Move(new Vector2(360, 0), 35, 400, false);
            Assert.AreEqual(Vector3.zero, view.Pivot);
            Assert.That(Vector3.Distance(view.Offset, Vector3.forward - Vector3.right), Is.LessThan(0.001f));
            var origin = view.Offset;
            view.Begin(StudioView.Drag.Look);
            view.Move(new Vector2(40, 60), 35, 400, false);
            Assert.That(Vector3.Distance(view.Offset, origin), Is.LessThan(0.001f));
            Assert.IsTrue(view.Key(KeyCode.W, true));
            view.Fly(0.1f);
            Assert.AreNotEqual(origin, view.Offset);
            view.Reset();
            Assert.AreEqual(Vector3.zero, view.Offset);
            Assert.IsFalse(view.Key(KeyCode.W, true));
        }

        [Test]
        public void PanRespectsMirroringAndZoomIsBounded()
        {
            var view = new StudioView();
            view.Wheel(-999);
            Assert.AreEqual(6f, view.Zoom);
            view.Begin(StudioView.Drag.Pan);
            view.Move(Vector2.right * 80, 35, 400, false);
            Assert.Less(view.Pivot.x, 0);
            view.Move(Vector2.right * 80, 35, 400, true);
            Assert.AreEqual(0, view.Pivot.x, 0.001f);
            view.Wheel(999);
            Assert.AreEqual(0.35f, view.Zoom);
            view.Reset();
            Assert.AreEqual(1f, view.Zoom);
        }

        [TestCase(145)]
        [TestCase(308)]
        [TestCase(720)]
        public void RadialFitsMonitor(float height)
        {
            var scale = AvatarCheckerWindow.RadialScale(height);
            Assert.Greater(scale, 0);
            Assert.LessOrEqual(scale * 300, height);
            Assert.LessOrEqual(scale, 1);
        }

        [Test]
        public void CustomWarningsNeverHideErrorsOrOtherCategories()
        {
            var report = new AvatarCheckReport("Test", "Test");
            report.Add(CheckSeverity.Error, CheckCategory.Basic, "error");
            report.Add(CheckSeverity.Warn, CheckCategory.Basic, "hidden");
            report.Add(CheckSeverity.Warn, CheckCategory.Lighting, "info");
            report.Add(CheckSeverity.Warn, CheckCategory.Material, "warning");
            var settings = new WarningSettings();
            settings.Set(CheckCategory.Basic, WarningSettings.Mode.Hidden);
            settings.Set(CheckCategory.Lighting, WarningSettings.Mode.Info);
            report.ApplyWarnings(settings);
            Assert.AreEqual(1, report.ErrorCount);
            Assert.AreEqual(1, report.WarnCount);
            Assert.AreEqual(1, report.InfoCount);
            Assert.IsTrue(report.HiddenWarnings.Contains(CheckCategory.Basic));
            Assert.AreEqual("NG", report.Verdict);
            Assert.IsFalse(report.ToDto().items.Any(i => i.message == "hidden"));
        }

        [Test]
        public void SafetyImagesUseDistinctNamesAndMatchNormalPresets()
        {
            var report = new AvatarCheckReport("Test", "Test");
            Assert.AreEqual("fallback", FallbackChecks.CaptureId("standard"));
            foreach (var p in LightingPresets.All)
            {
                report.Captures.Add(new CaptureInfo { id = p.Id, group = "lighting", fileName = "normal_" + p.Id + ".png" });
                report.Captures.Add(new CaptureInfo { id = FallbackChecks.CaptureId(p.Id), group = "fallback", fileName = "fallback_" + p.Id + ".png" });
            }
            Assert.AreEqual(16, report.Captures.Select(c => c.id).Distinct().Count());
            report.Fallback.Add(new FallbackRow());
            var output = ReportExporter.ToMarkdown(report);
            foreach (var p in LightingPresets.All)
            {
                var row = output.Split('\n').Single(line => line.Contains("fallback_" + p.Id + ".png"));
                StringAssert.Contains("normal_" + p.Id + ".png", row);
            }
        }

        [TestCase("walk_forward")]
        [TestCase("walk_backward")]
        [TestCase("run_forward")]
        [TestCase("strafe_right")]
        [TestCase("strafe_right_45")]
        [TestCase("run_strafe_right_135")]
        public void UprightStepsAlternateWithoutExaggeratedBodySway(string slot)
        {
            var clip = PreviewMotion.BuiltIn(slot);
            Assert.IsTrue(clip && clip.humanMotion);
            AnimationCurve Read(string name) => AnimationUtility.GetEditorCurve(clip,
                EditorCurveBinding.FloatCurve("", typeof(Animator), name));
            float Span(string name)
            {
                var curve = Read(name);
                Assert.NotNull(curve, name);
                var values = Enumerable.Range(0, 61).Select(i => curve.Evaluate(clip.length * i / 60)).ToArray();
                Assert.AreEqual(values[0], values[60], 0.0001f, name);
                return values.Max() - values.Min();
            }
            // Humanoid root translations are normalized by the avatar's human scale.
            Assert.Less(Span("RootT.x"), 0.016f);
            Assert.Less(Span("RootT.y"), slot.StartsWith("run_") ? 0.05f : 0.03f);
            Assert.Greater(Span("Left Upper Leg Front-Back"), 0.3f);
            var left = Read("Left Lower Leg Stretch");
            var right = Read("Right Lower Leg Stretch");
            var difference = Enumerable.Range(0, 30).Select(i =>
                left.Evaluate(clip.length * i / 30) - right.Evaluate(clip.length * i / 30)).ToArray();
            Assert.Greater(difference.Max(), 0.1f);
            Assert.Less(difference.Min(), -0.1f);
            if (slot.Contains("strafe"))
            {
                float direction = slot.EndsWith("_135") ? -1 : 1;
                Assert.Greater(Read("RootQ.y").Evaluate(clip.length / 4) * direction, 0.1f);
                Assert.Less(Read("Head Turn Left-Right").Evaluate(clip.length / 4) * direction, 0);
            }
        }

        [Test]
        public void OnlyRecognizedSdkAssetsAreReplaced()
        {
            var clip = new AnimationClip { name = "proxy_walk_forward" };
            try
            {
                Assert.IsNull(PreviewMotion.Slot(clip));
                Assert.IsFalse(PreviewMotionSettings.Usable(clip));
            }
            finally { Object.DestroyImmediate(clip); }
            foreach (var slot in PreviewMotion.Slots.Keys)
            {
                var builtIn = PreviewMotion.BuiltIn(slot);
                Assert.IsTrue(PreviewMotionSettings.Usable(builtIn), slot);
                Assert.IsNull(PreviewMotion.Slot(builtIn));
                Assert.AreEqual(slot != "land_quick", builtIn.isLooping, slot);
            }
        }

        [Test]
        public void PreviewReplacesStaticProxiesWithoutMutatingSdkGraph()
        {
            var source = (AnimatorController)StandaloneDriver.DefaultController(VRCAvatarDescriptor.AnimLayerType.Base);
            Assert.IsNotNull(source);
            var originals = source.animationClips;
            var originalState = source.layers[0].stateMachine;
            Assert.IsTrue(originals.Any(c => PreviewMotion.Slot(c) == "walk_forward"));
            AnimatorController copy;
            using (var preview = new PreviewBaseLayer(_ => null))
            {
                copy = (AnimatorController)preview.CreateController(source);
                Assert.AreNotSame(source, copy);
                Assert.AreNotSame(originalState, copy.layers[0].stateMachine);
                Assert.IsTrue(copy.animationClips.Any(c => c && c.name == "Studio_walk_forward"));
                foreach (var c in originals.Where(c => c && PreviewMotion.Slot(c) == null))
                    CollectionAssert.Contains(copy.animationClips, c);
            }
            Assert.IsFalse(copy);
            CollectionAssert.AreEquivalent(originals, source.animationClips);
            Assert.AreSame(originalState, source.layers[0].stateMachine);
        }
    }
}

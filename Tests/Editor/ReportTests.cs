using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEditor.PackageManager;

namespace VrcAvatarChecker.Tests
{
    public class ReportTests
    {
        private static AvatarCheckReport Safety(Material material, bool visible = true, bool capture = false)
        {
            var root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var renderer = root.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                renderer.enabled = visible;
                using var workspace = AvatarWorkspace.Create(root, false);
                var report = new AvatarCheckReport("Test", "Test");
                FallbackChecks.Run(new CheckContext
                {
                    Report = report, Workspace = workspace,
                    Options = new CheckOptions { CaptureLighting = false, CaptureFallback = capture, CaptureWidth = 64, CaptureHeight = 96 }
                });
                return report;
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void DifferentPreviewColorsAloneNeverWarn()
        {
            var material = new Material(Shader.Find("Unlit/Color")) { color = Color.red };
            material.SetOverrideTag("VRCFallback", "Unlit");
            AvatarCheckReport report = null;
            try
            {
                report = Safety(material, capture: true);
                Assert.AreEqual(0, report.WarnCount);
                if (CaptureRenderer.IsAvailable) Assert.AreEqual(LightingPresets.All.Length, report.Captures.Count);
            }
            finally
            {
                if (report != null) foreach (var c in report.Captures) Object.DestroyImmediate(c.texture);
                Object.DestroyImmediate(material);
            }
        }

        private static Material LilToon()
        {
            var shader = Shader.Find("lilToon");
            if (!shader) Assert.Ignore("Requires lilToon");
            var material = new Material(shader);
            material.SetTexture("_MainTex", Texture2D.whiteTexture);
            material.SetOverrideTag("VRCFallback", "Toon");
            return material;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SafetyExcludesEditorOnlyRendererOrAncestor(bool tagParent)
        {
            var material = LilToon();
            var root = new GameObject("Avatar");
            try
            {
                material.SetVector("_MainTexHSVG", new Vector4(0.2f, 0.6f, 1, 1));
                var holder = new GameObject("Preview");
                holder.transform.SetParent(root.transform);
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.transform.SetParent(holder.transform);
                cube.GetComponent<Renderer>().sharedMaterial = material;
                (tagParent ? holder : cube).tag = "EditorOnly";
                using var ws = AvatarWorkspace.Create(root, false);
                var report = new AvatarCheckReport("Test", "Test");
                FallbackChecks.Run(new CheckContext { Workspace = ws, Report = report,
                    Options = new CheckOptions { CaptureFallback = false } });
                Assert.AreEqual(0, report.WarnCount);
                Assert.IsEmpty(report.Fallback);
                CaptureRenderer.PrepareCapture(ws);
                Assert.IsFalse(ws.Copy.GetComponentInChildren<Renderer>(true).enabled);
                Assert.IsTrue(cube.GetComponent<Renderer>().enabled);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void OnlyActiveCorrectionsWarnAndResetAfterBaking()
        {
            var m = LilToon();
            try
            {
                m.SetFloat("_LightMinLimit", 0.8f);
                m.SetColor("_Color", Color.red);
                m.SetFloat("_MainGradationStrength", 1);
                Assert.AreEqual(0, Safety(m).WarnCount);
                m.SetTexture("_MainGradationTex", Texture2D.grayTexture);
                Assert.AreEqual(1, Safety(m).WarnCount);
                m.SetFloat("_MainGradationStrength", 0);
                m.SetVector("_MainTexHSVG", new Vector4(0.2f, 0.6f, 1, 1));
                Assert.AreEqual(0, Safety(m, false).WarnCount);
                var report = Safety(m);
                Assert.AreEqual(1, report.WarnCount);
                Assert.AreEqual("Warn", report.Fallback[0].severity);
                StringAssert.Contains("Toon", report.Items[0].message);
                StringAssert.Contains("_MainTex", report.Items[0].hint);
                m.SetOverrideTag("VRCFallback", "Hidden");
                Assert.AreEqual(0, Safety(m).WarnCount);
                m.SetOverrideTag("VRCFallback", "Toon");
                m.SetVector("_MainTexHSVG", new Vector4(0, 1, 1, 1));
                Assert.AreEqual(0, Safety(m).WarnCount);
            }
            finally { Object.DestroyImmediate(m); }
        }

        [TestCase("2nd")]
        [TestCase("3rd")]
        public void ExtraLayersOnlyWarnForMissingBaseTexture(string layer)
        {
            var m = LilToon();
            try
            {
                var key = "_Main" + layer + "Tex";
                m.SetTexture(key, Texture2D.grayTexture);
                Assert.IsEmpty(Safety(m).Items);
                m.SetFloat("_UseMain" + layer + "Tex", 1);
                var report = Safety(m);
                Assert.AreEqual(0, report.WarnCount);
                Assert.AreEqual(1, report.InfoCount);
                m.SetTexture("_MainTex", null);
                Assert.AreEqual(1, Safety(m).WarnCount);
                m.SetFloat(key + "_UVMode", 1);
                Assert.IsEmpty(Safety(m).Items);
                m.SetFloat(key + "_UVMode", 0);
                m.SetColor("_Color" + layer, Color.clear);
                Assert.IsEmpty(Safety(m).Items);
            }
            finally { Object.DestroyImmediate(m); }
        }

        [TestCase("Excellent", "Great")]
        [TestCase("Good", "Good")]
        [TestCase("Medium", "Medium")]
        [TestCase("Poor", "Poor")]
        [TestCase("Very Poor", "Horrible")]
        public void RankUsesInstalledSdkIcon(string rank, string resource)
        {
            var icon = RankDisplay.Icon(rank);
            Assert.IsNotNull(icon);
            Assert.AreEqual($"Perf_{resource}_32", icon.name);
            StringAssert.StartsWith("Packages/com.vrchat.base/", UnityEditor.AssetDatabase.GetAssetPath(icon));
        }

        [Test]
        public void UnmeasuredRankHasNoIcon()
        {
            Assert.IsNull(RankDisplay.Icon("-"));
            Assert.IsNull(RankDisplay.Icon(null));
        }

        [TestCase(null, "avatar")]
        [TestCase("..", "avatar")]
        [TestCase(" . ", "avatar")]
        [TestCase("なつき. ", "なつき")]
        [TestCase("A/B\\C:?", "A_B_C__")]
        [TestCase("con.txt", "_con.txt")]
        [TestCase("LPT9", "_LPT9")]
        [TestCase("COM10", "COM10")]
        public void OutputNameIsOnePortableFolder(string input, string expected)
        {
            Assert.AreEqual(expected, ReportExporter.SafeFileName(input));
        }

        [Test]
        public void EnvironmentDoesNotExportProjectDirectory()
        {
            var report = new AvatarCheckReport("Test", "Assets/Test.prefab");
            EnvironmentChecks.Run(report);
            var path = Directory.GetParent(Application.dataPath).FullName;
            foreach (var row in report.Environment)
                StringAssert.DoesNotContain(path.Replace('\\', '/'), row.value.Replace('\\', '/'));
        }

        [Test]
        public void VerdictAndPackageVersionAgreeAcrossFormats()
        {
            var package = PackageInfo.FindForAssembly(typeof(AvatarCheckReport).Assembly);
            Assert.AreEqual("com.natuki.natuavatarchecker", package.name);
            var report = new AvatarCheckReport("Test", "Assets/Test.prefab");
            Assert.AreEqual("OK", report.Verdict);
            report.Add(CheckSeverity.Warn, CheckCategory.Basic, "Warning");
            Assert.AreEqual("要確認", report.Verdict);
            report.Add(CheckSeverity.Error, CheckCategory.Basic, "Error");
            var dto = JsonUtility.FromJson<ReportDto>(report.ToJson());
            Assert.AreEqual("NG", dto.verdict);
            Assert.AreEqual(1, dto.errorCount);
            Assert.AreEqual(1, dto.warnCount);
            Assert.AreEqual("natuAvatarChecker " + package.version, dto.tool);
            StringAssert.Contains(dto.tool, report.ToText());
            StringAssert.Contains(dto.verdict, ReportExporter.ToMarkdown(report));
        }
    }
}

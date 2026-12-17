using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEditor.PackageManager;

namespace VrcAvatarChecker.Tests
{
    public class ReportTests
    {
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

using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace VrcAvatarChecker.Tests
{
    public class AvatarBundleSizeTests
    {
        [TestCase(AvatarPlatform.PC, 200, 500)]
        [TestCase(AvatarPlatform.Quest, 10, 40)]
        public void UsesSdkUploadLimitsAndKeepsUnknownSizesDistinct(AvatarPlatform platform, int download, int unpacked)
        {
            var size = AvatarBundleSize.Empty(platform);
            Assert.AreEqual(download * AvatarBundleSize.MB, size.downloadLimitBytes);
            Assert.AreEqual(unpacked * AvatarBundleSize.MB, size.uncompressedLimitBytes);
            Assert.Less(size.downloadBytes, 0);
            Assert.Less(size.uncompressedBytes, 0);
        }

        [TestCase(BuildTarget.StandaloneWindows64, AvatarPlatform.PC)]
        [TestCase(BuildTarget.Android, AvatarPlatform.Quest)]
        [TestCase(BuildTarget.iOS, AvatarPlatform.Auto)]
        public void UsesActualBuildTarget(BuildTarget target, AvatarPlatform expected) =>
            Assert.AreEqual(expected, AvatarBuildSizes.PlatformFor(target));

        [TestCase(AvatarPlatform.PC, true, 150d)]
        [TestCase(AvatarPlatform.PC, false, 375d)]
        [TestCase(AvatarPlatform.Quest, true, 7.5d)]
        [TestCase(AvatarPlatform.Quest, false, 30d)]
        public void DefaultSizeWarningStartsAbove75Percent(AvatarPlatform platform, bool download, double expectedMB)
        {
            var settings = new WarningSettings();
            var report = new AvatarCheckReport("Test", "Test") { Platform = platform };
            var size = AvatarBundleSize.Empty(platform);
            long limit = size.Max(download);
            long threshold = limit * 3 / 4;
            Assert.AreEqual((long)(expectedMB * AvatarBundleSize.MB), settings.SizeWarning(platform, download));

            void Check(long bytes, int warnings, int errors)
            {
                if (download) size.downloadBytes = bytes;
                else size.uncompressedBytes = bytes;
                report.SetBundleSize(size, settings);
                Assert.AreEqual(warnings, report.WarnCount, $"Warnings at {bytes} bytes");
                Assert.AreEqual(errors, report.ErrorCount, $"Errors at {bytes} bytes");
            }

            Check(threshold, 0, 0);
            Check(threshold + 1, 1, 0);
            Check(limit, 1, 0);
            Check(limit + 1, 0, 1);
        }

        [Test]
        public void SizeOverridesPreserveFractionalValuesAndZeroDisablesOnlyWarnings()
        {
            var settings = new WarningSettings { questDownload = 6.5f };
            var report = new AvatarCheckReport("Test", "Test") { Platform = AvatarPlatform.Quest };
            var size = AvatarBundleSize.Empty(report.Platform);
            size.downloadBytes = (long)(6.5 * AvatarBundleSize.MB);
            report.SetBundleSize(size, settings);
            Assert.AreEqual(0, report.WarnCount);
            size.downloadBytes++;
            report.SetBundleSize(size, settings);
            Assert.AreEqual(1, report.WarnCount);

            settings.questDownload = 0;
            report.SetBundleSize(size, settings);
            Assert.AreEqual(0, report.WarnCount);
            size.downloadBytes = size.downloadLimitBytes + 1;
            report.SetBundleSize(size, settings);
            Assert.AreEqual(1, report.ErrorCount);
        }

        [Test]
        public void ExistingIntegerSizeSettingsKeepTheirValues()
        {
            var settings = new WarningSettings();
            JsonUtility.FromJsonOverwrite("{\"pcDownload\":125,\"questDownload\":0}", settings);
            Assert.AreEqual(125L * AvatarBundleSize.MB, settings.SizeWarning(AvatarPlatform.PC, true));
            Assert.AreEqual(0, settings.SizeWarning(AvatarPlatform.Quest, true));
        }

        [Test]
        public void ExactLimitsPassButAnExtraByteIsAnErrorEvenWithMutedWarnings()
        {
            var report = new AvatarCheckReport("Test", "Test") { Platform = AvatarPlatform.Quest };
            var size = AvatarBundleSize.Empty(report.Platform);
            var warnings = new WarningSettings { questDownload = 5, questUncompressed = 35 };
            size.downloadBytes = size.downloadLimitBytes;
            size.uncompressedBytes = size.uncompressedLimitBytes;
            report.SetBundleSize(size, warnings);
            Assert.AreEqual(0, report.ErrorCount);
            Assert.AreEqual(2, report.WarnCount);
            warnings.Set(CheckCategory.Performance, WarningSettings.Mode.Hidden);
            size.downloadBytes++;
            size.uncompressedBytes++;
            report.SetBundleSize(size, warnings);
            Assert.AreEqual(2, report.ErrorCount);
            Assert.AreEqual(0, report.WarnCount);
            report.SetBundleSize(AvatarBundleSize.Empty(report.Platform), warnings);
            Assert.AreEqual(0, report.ErrorCount);
        }

        [Test]
        public void ReportsSizesEvenWhenOnlyCompressedSizeIsKnown()
        {
            var report = new AvatarCheckReport("Test", "Test") { Platform = AvatarPlatform.PC };
            var size = AvatarBundleSize.Empty(report.Platform);
            size.downloadBytes = 25 * AvatarBundleSize.MB;
            size.builtAt = "2026-12-17 12:00:00";
            report.SetBundleSize(size, new WarningSettings { pcDownload = 20 });
            Assert.AreEqual(1, report.WarnCount);
            StringAssert.Contains("25 MB / 200 MB", ReportExporter.ToMarkdown(report));
            StringAssert.Contains("25 MB / 200 MB", report.ToText());
            Assert.AreEqual(-1, JsonUtility.FromJson<ReportDto>(report.ToJson()).bundleSize.uncompressedBytes);
        }

        [Test]
        public void MeasurementsAreIsolatedPerAvatarAndPlatform()
        {
            var a = new GameObject("Test");
            var b = new GameObject("Test");
            try
            {
                var size = AvatarBundleSize.Empty(AvatarPlatform.PC);
                size.downloadBytes = 456;
                AvatarBuildSizes.Record(a, AvatarPlatform.PC, size);
                Assert.AreEqual(456, AvatarBuildSizes.Last(a, AvatarPlatform.PC).downloadBytes);
                Assert.AreEqual(-1, AvatarBuildSizes.Last(b, AvatarPlatform.PC).downloadBytes);
                Assert.AreEqual(-1, AvatarBuildSizes.Last(a, AvatarPlatform.Quest).downloadBytes);
            }
            finally
            {
                AvatarBuildSizes.Record(a, AvatarPlatform.PC, AvatarBundleSize.Empty(AvatarPlatform.PC));
                UnityEngine.Object.DestroyImmediate(a);
                UnityEngine.Object.DestroyImmediate(b);
            }
        }
    }
}

using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace VrcAvatarChecker.Tests
{
    public class PlatformTests
    {
        [TestCase("Avatar_Quest", BuildTarget.StandaloneWindows64, AvatarPlatform.Quest)]
        [TestCase("Avatar (Android)", BuildTarget.StandaloneWindows64, AvatarPlatform.Quest)]
        [TestCase("Avatar-PC", BuildTarget.Android, AvatarPlatform.PC)]
        [TestCase("Request", BuildTarget.StandaloneWindows64, AvatarPlatform.PC)]
        [TestCase("PC_Quest", BuildTarget.Android, AvatarPlatform.Quest)]
        [TestCase("Avatar", BuildTarget.Android, AvatarPlatform.Quest)]
        [TestCase("Avatar", BuildTarget.StandaloneWindows64, AvatarPlatform.PC)]
        public void UsesNameWhenUnambiguousOtherwiseFallsBackToBuildTarget(string name, BuildTarget target, AvatarPlatform expected)
        {
            Assert.AreEqual(expected, PlatformDetection.Guess(name, target, out _));
        }

        [Test]
        public void BuilderAndroidTakesPriorityOverEditorAndName()
        {
            Assert.AreEqual(AvatarPlatform.Quest, PlatformDetection.FromSelection("Avatar PC",
                new[] { BuildTarget.Android }, BuildTarget.StandaloneWindows64, out _));
            Assert.AreEqual(AvatarPlatform.PC, PlatformDetection.FromSelection("Avatar Quest",
                new[] { BuildTarget.StandaloneWindows64 }, BuildTarget.Android, out _));
        }

        [Test]
        public void MultipleBuilderTargetsStillResolveOneVariant()
        {
            var both = new[] { BuildTarget.StandaloneWindows64, BuildTarget.Android };
            Assert.AreEqual(AvatarPlatform.Quest, PlatformDetection.FromSelection("Avatar_Quest",
                both, BuildTarget.StandaloneWindows64, out _));
            Assert.AreEqual(AvatarPlatform.PC, PlatformDetection.FromSelection("Avatar",
                both, BuildTarget.StandaloneWindows64, out _));
        }

        [Test]
        public void ManualOverrideWins()
        {
            var obj = new GameObject("Test Quest");
            try
            {
                Assert.AreEqual(AvatarPlatform.PC, PlatformDetection.Resolve(obj, AvatarPlatform.PC, out _));
            }
            finally { Object.DestroyImmediate(obj); }
        }

        [TestCase(AvatarPlatform.PC, "Quest")]
        [TestCase(AvatarPlatform.Quest, "PC")]
        public void ReportsUseOnlyTheSelectedPlatform(AvatarPlatform selected, string other)
        {
            var report = new AvatarCheckReport("Avatar", "Example")
            {
                Platform = selected, PcRating = "Good", QuestRating = "Very Poor"
            };
            StringAssert.DoesNotContain(other, report.ToText());
            StringAssert.DoesNotContain(other, ReportExporter.ToMarkdown(report));
            Assert.AreEqual(selected.ToString(), JsonUtility.FromJson<ReportDto>(report.ToJson()).platform);
        }
    }
}

using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace VrcAvatarChecker.Tests
{
    public class LightingDetailTests
    {
        private static Color32 Gray(int v) => new Color32((byte)v, (byte)v, (byte)v, 255);
        private static Color32[] Pattern(int low, int high) =>
            Enumerable.Range(0, 25).Select(i => Gray(i % 2 == 0 ? low : high)).ToArray();

        [TestCase(true)]
        [TestCase(false)]
        public void PlainColorsAndUnchangedPatternsDoNotCount(bool white)
        {
            var flat = white ? Pattern(255, 255) : Pattern(0, 0);
            var visible = white ? Pattern(248, 255) : Pattern(0, 7);
            Assert.IsFalse(LightingDetail.Lost(flat, flat, 5, 12, white));
            Assert.IsFalse(LightingDetail.Lost(flat, Pattern(100, 100), 5, 12, white));
            Assert.IsFalse(LightingDetail.Lost(visible, visible, 5, 12, white));
            Assert.IsFalse(LightingDetail.Lost(visible, Pattern(100, 150), 5, 12, white));
            Assert.IsFalse(LightingDetail.Lost(Pattern(128, 128), Pattern(40, 200), 5, 12, white));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OnlyLostVisibleDetailCounts(bool white)
        {
            var flat = white ? Pattern(255, 255) : Pattern(0, 0);
            var texture = Pattern(80, 165);
            Assert.IsTrue(LightingDetail.Lost(flat, texture, 5, 12, white));
            Assert.IsFalse(LightingDetail.Lost(flat, texture, 5, 12, !white));
            texture[12].a = 80;
            Assert.IsFalse(LightingDetail.Lost(flat, texture, 5, 12, white));
            texture[12].a = 255;
            for (int i = 1; i < 25; i += 2) flat[i].a = 0;
            Assert.IsFalse(LightingDetail.Lost(flat, texture, 5, 12, white));
        }

        [Test]
        public void MarkedImageDistinguishesBothKindsWithoutChangingOriginal()
        {
            var pixels = new Color32[15 * 5];
            var reference = new Color32[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                if (i % 15 >= 5 && i % 15 < 10) continue;
                pixels[i] = Gray(i % 15 < 5 ? 255 : 0);
                reference[i] = Gray(i % 2 == 0 ? 50 : 90);
            }
            var result = CaptureRenderer.Analyze(pixels, reference, reference, 15, 5, Color.gray);
            try
            {
                Assert.AreEqual(0.5f, result.WhiteRatio);
                Assert.AreEqual(0.5f, result.BlackRatio);
                Assert.AreEqual(Gray(255), (Color32)result.Image.GetPixel(2, 2));
                Assert.AreEqual(Gray(0), (Color32)result.Image.GetPixel(12, 2));
                Assert.AreEqual(LightingDetail.HighlightMark, (Color32)result.DetailImage.GetPixel(2, 2));
                Assert.AreEqual(LightingDetail.ShadowMark, (Color32)result.DetailImage.GetPixel(12, 2));
                Assert.AreEqual(result.Image.GetPixel(7, 2), result.DetailImage.GetPixel(7, 2));
                var ctx = Context();
                var (_, severity) = LightingChecks.Judge(ctx, LightingPresets.Get("standard"), result, result);
                Assert.AreEqual(CheckSeverity.Warn, severity);
                Assert.AreEqual(2, ctx.Report.WarnCount);
            }
            finally
            {
                Object.DestroyImmediate(result.Image);
                Object.DestroyImmediate(result.DetailImage);
            }
        }

        private static CheckContext Context() =>
            new CheckContext { Report = new AvatarCheckReport("Test", "Test"), Options = new CheckOptions() };

        [TestCase("standard", 0.10f, 0.20f, 0)]
        [TestCase("standard", 0.11f, 0.21f, 2)]
        [TestCase("bright", 0.25f, 0, 0)]
        [TestCase("bright", 0.26f, 0, 1)]
        [TestCase("dark", 0, 0.25f, 0)]
        [TestCase("dark", 0, 0.26f, 1)]
        public void ThresholdsAreStrict(string id, float white, float black, int expected)
        {
            var ctx = Context();
            var r = new CaptureResult { Coverage = 0.5f, WhiteRatio = white, BlackRatio = black, MeanLuminance = 0.1f };
            LightingChecks.Judge(ctx, LightingPresets.Get(id), r, r);
            Assert.AreEqual(expected, ctx.Report.WarnCount);
        }

        [Test]
        public void TinyAndTransparentImagesDoNotReportClipping()
        {
            var pixels = new[] { Gray(255), Gray(0), Gray(255), Gray(0) };
            var result = CaptureRenderer.Analyze(pixels, pixels, pixels, 2, 2, Color.black);
            try
            {
                Assert.Zero(result.WhiteRatio + result.BlackRatio);
                Assert.IsNull(result.DetailImage);
            }
            finally { Object.DestroyImmediate(result.Image); }
        }
    }
}

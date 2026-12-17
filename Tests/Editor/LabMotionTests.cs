using NUnit.Framework;
using UnityEngine;

namespace VrcAvatarChecker.Tests
{
    public class LabMotionTests
    {
        [Test]
        public void DiagonalIsNormalizedAndRemainsAvatarRelative()
        {
            var motion = new LabMotion();
            var pos = Vector3.zero;
            for (int i = 0; i < 20; i++) pos = motion.Advance(pos, 90, Vector2.one, false, 0, 0.02f);
            Assert.That(motion.Velocity.magnitude, Is.EqualTo(2f).Within(0.001f));
            Assert.That(motion.Velocity.x, Is.EqualTo(motion.Velocity.z).Within(0.001f));
            Assert.Greater(pos.x, 0);
            Assert.Less(pos.z, 0);
        }

        [Test]
        public void StoppingAndStageEdgeReturnToIdle()
        {
            var motion = new LabMotion();
            var pos = Vector3.zero;
            for (int i = 0; i < 200; i++) pos = motion.Advance(pos, 0, Vector2.up, true, 0, 0.02f);
            Assert.That(pos.z, Is.EqualTo(LabMotion.Radius).Within(0.001f));
            Assert.IsFalse(motion.Moving);
            for (int i = 0; i < 20; i++) pos = motion.Advance(pos, 0, Vector2.down, false, 0, 0.02f);
            Assert.Less(motion.Velocity.z, 0);
            for (int i = 0; i < 20; i++) pos = motion.Advance(pos, 0, Vector2.zero, false, 0, 0.02f);
            Assert.IsFalse(motion.Moving);
        }

        [Test]
        public void JumpLandsAndCannotDoubleJump()
        {
            var motion = new LabMotion();
            motion.TogglePose(0.55f);
            motion.Jump();
            Assert.IsFalse(motion.Grounded);
            Assert.AreEqual(1, motion.Upright);
            var pos = Vector3.zero;
            for (int i = 0; i < 15; i++) pos = motion.Advance(pos, 0, Vector2.zero, false, 0, 0.02f);
            Assert.That(pos.y, Is.EqualTo(0.459f).Within(0.002f));
            motion.Jump();
            for (int i = 0; i < 20; i++) pos = motion.Advance(pos, 0, Vector2.zero, false, 0, 0.02f);
            Assert.IsTrue(motion.Grounded);
            Assert.AreEqual(0, pos.y);
            Assert.AreEqual(0, motion.Velocity.y);
        }

        [TestCase("proxy_walk_forward", true)]
        [TestCase("proxy_crouch_still", true)]
        [TestCase("AvatarCustom", false)]
        [TestCase(null, false)]
        public void ProxyLabelOnlyIdentifiesTheSdkPrefix(string name, bool result)
        {
            Assert.AreEqual(result, BaseMotionInfo.IsProxy(name));
        }

        [TestCase(417)]
        [TestCase(600)]
        [TestCase(795.5f)]
        public void PresetsUseEqualWidthsAndFixedGaps(float width)
        {
            var row = new Rect(10, 14, width, 22);
            for (int count = 2; count <= 5; count++)
            for (int i = 1; i < count; i++)
            {
                var previous = UiStyles.Cell(row, i - 1, count);
                var rect = UiStyles.Cell(row, i, count);
                Assert.AreEqual(previous.width, rect.width);
                Assert.AreEqual(previous.xMax + 4, rect.x);
                Assert.LessOrEqual(rect.xMax, row.xMax);
                Assert.AreEqual(previous.height, rect.height);
            }
        }

        [Test]
        public void OfflineBuildRejectsNonAvatarObjects()
        {
            var unrelated = new GameObject("No Avatar");
            try { Assert.IsFalse(LocalAvatarTest.CanTest(unrelated)); }
            finally { Object.DestroyImmediate(unrelated); }
        }
    }
}

using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace VrcAvatarChecker.Tests
{
    public class RootRepairTests
    {
        [Test]
        public void PrefabRepairOnlyOverridesSceneInstance()
        {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/AvatarCheckerRepairTest.prefab");
            var source = new GameObject("AvatarCheckerRepairTest");
            GameObject instance = null;
            try
            {
                source.AddComponent<VRCAvatarDescriptor>();
                source.transform.localRotation = Quaternion.Euler(0, 45, 0);
                var prefab = PrefabUtility.SaveAsPrefabAsset(source, path);
                Assert.IsNotNull(prefab);
                Assert.IsNull(RootRepair.Preview(prefab, RootFix.Rotation));
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                var preview = RootRepair.Preview(instance, RootFix.Rotation);
                Assert.IsTrue(RootRepair.Apply(instance, RootFix.Rotation, preview));
                Assert.AreEqual(Quaternion.identity, instance.transform.localRotation);
                Assert.AreEqual(45f, prefab.transform.localEulerAngles.y, 0.01f);
                Undo.PerformUndo();
                Assert.AreEqual(45f, instance.transform.localEulerAngles.y, 0.01f);
            }
            finally
            {
                if (instance) Object.DestroyImmediate(instance);
                Object.DestroyImmediate(source);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void RepairsRequireLiveDescriptorAndCanBeUndone()
        {
            var root = new GameObject("RepairTest");
            try
            {
                root.tag = "EditorOnly";
                root.transform.localRotation = Quaternion.Euler(0, 45, 0);
                Assert.IsNull(RootRepair.Preview(root, RootFix.Tag));
                root.AddComponent<VRCAvatarDescriptor>();
                var tag = RootRepair.Preview(root, RootFix.Tag);
                Assert.IsTrue(RootRepair.Apply(root, RootFix.Tag, tag));
                Assert.IsTrue(root.CompareTag("Untagged"));
                Assert.IsFalse(RootRepair.Apply(root, RootFix.Tag, tag));
                Undo.PerformUndo();
                Assert.IsTrue(root.CompareTag("EditorOnly"));
                var preview = RootRepair.Preview(root, RootFix.Rotation);
                root.transform.localRotation = Quaternion.Euler(0, 90, 0);
                Assert.IsFalse(RootRepair.Apply(root, RootFix.Rotation, preview));
                Assert.IsTrue(RootRepair.Apply(root, RootFix.Rotation, RootRepair.Preview(root, RootFix.Rotation)));
                Assert.AreEqual(Quaternion.identity, root.transform.localRotation);
                Undo.PerformUndo();
                Assert.AreEqual(90f, root.transform.localEulerAngles.y, 0.01f);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("natuAvatarChecker.Editor.Tests")]

namespace VrcAvatarChecker
{
    internal enum RootFix { None, Rotation, Tag }

    internal static class RootRepair
    {
        internal static string Preview(GameObject root, RootFix fix)
        {
            if (!root || EditorApplication.isPlayingOrWillChangePlaymode || EditorUtility.IsPersistent(root)
                || !root.scene.IsValid() || !root.scene.isLoaded || EditorSceneManager.IsPreviewScene(root.scene)
                || PrefabStageUtility.GetPrefabStage(root) != null || !root.GetComponent<VRCAvatarDescriptor>()
                || ((root.hideFlags | root.transform.hideFlags) & HideFlags.NotEditable) != 0)
                return null;

            if (fix == RootFix.Tag && root.CompareTag("EditorOnly"))
                return "Tag   EditorOnly → Untagged";
            if (fix == RootFix.Rotation && Quaternion.Angle(root.transform.localRotation, Quaternion.identity) > 0.5f)
                return $"Transform / Rotation   {root.transform.localEulerAngles:F2} → (0, 0, 0)";
            return null;
        }

        internal static bool Apply(GameObject root, RootFix fix, string preview)
        {
            if (preview == null || Preview(root, fix) != preview) return false;
            Object changed = fix == RootFix.Tag ? (Object)root : root.transform;
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(changed, "natuAvatarChecker " + fix);
            if (fix == RootFix.Tag) root.tag = "Untagged";
            else root.transform.localRotation = Quaternion.identity;
            if (PrefabUtility.IsPartOfPrefabInstance(changed))
                PrefabUtility.RecordPrefabInstancePropertyModifications(changed);
            Undo.FlushUndoRecordObjects();
            Undo.IncrementCurrentGroup();
            return true;
        }
    }
}

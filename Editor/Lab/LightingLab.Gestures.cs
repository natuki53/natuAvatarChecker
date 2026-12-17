using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace VrcAvatarChecker
{
    public static partial class LightingLab
    {
        private const string GestureKey = "VrcAvatarChecker.Lab.Gestures";
        private const string StandaloneKey = "VrcAvatarChecker.Lab.Standalone";
        private const string ManagerPath = "Packages/vrchat.blackstartx.gesture-manager/GestureManager.prefab";
        private const string ManagerName = "GestureManager";
        public static bool GestureSession => SessionState.GetBool(GestureKey, false);
        public static bool PlaySession => GestureSession || SessionState.GetBool(StandaloneKey, false);
        internal static StandaloneDriver Standalone => _driver as StandaloneDriver;
        internal static object GestureModule => (_driver as GestureLocomotion)?.Module;
        public static bool HasGestureManager => AssetDatabase.LoadAssetAtPath<GameObject>(ManagerPath) != null;

        public static bool OpenWithGestures(GameObject avatar) => OpenPlay(avatar, true);

        private static GameObject StageManager()
        {
            var copy = FindAvatar();
            return !copy ? null : copy.scene.GetRootGameObjects().FirstOrDefault(go =>
                go.name == ManagerName && go.GetComponent("GestureManager"));
        }

        // Only retain a snapshot of the settings, never the original manager or its avatar.
        private static string ReadManagerSettings(GameObject avatar, Type managerType)
        {
            if (!avatar.scene.IsValid() || !avatar.scene.isLoaded) return null;
            var descriptor = avatar.GetComponent<VRCAvatarDescriptor>();
            var field = managerType.GetField("settings");
            var favourite = field?.FieldType.GetField("favourite");
            if (favourite == null) return null;
            var matches = avatar.scene.GetRootGameObjects()
                .SelectMany(go => go.GetComponentsInChildren(managerType, false)).OfType<Behaviour>()
                .Where(c => c.isActiveAndEnabled).Select(c => field.GetValue(c)).Where(s => s != null).ToList();
            var assigned = matches.Where(s => (UnityEngine.Object)favourite.GetValue(s) == descriptor).ToList();
            if (assigned.Count == 1) return JsonUtility.ToJson(assigned[0]);
            if (matches.Count == 1 && !(UnityEngine.Object)favourite.GetValue(matches[0]))
                return JsonUtility.ToJson(matches[0]);
            return null;
        }

        public static bool OpenPlay(GameObject avatar, bool useGestureManager = false)
        {
            if (!AvatarChecker.FindAvatarRoot(avatar) || IsOpen ||
                EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return false;
            if (EditorSceneManager.playModeStartScene != null || PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                EditorUtility.DisplayDialog("Lighting Lab", "通常のシーンで、Play 開始シーンの指定を解除してからお試しください。", "閉じる");
                return false;
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ManagerPath);
            var managerType = prefab ? prefab.GetComponent("GestureManager")?.GetType() : null;
            var settings = useGestureManager && managerType != null
                ? ReadManagerSettings(AvatarChecker.FindAvatarRoot(avatar), managerType) : null;
            // Let Apply on Play handle NDMF exactly once, according to the project's settings.
            if (!OpenStage(avatar, applyNdmf: false, selectCopy: false)) return false;
            try
            {
                var copy = FindAvatar();
                if (managerType != null)
                    foreach (var embedded in copy.GetComponentsInChildren(managerType, true))
                        UnityEngine.Object.DestroyImmediate(embedded);
                if (!useGestureManager || managerType == null)
                {
                    SessionState.SetBool(StandaloneKey, true);
                    EditorApplication.EnterPlaymode();
                    return true;
                }
                var manager = (GameObject)PrefabUtility.InstantiatePrefab(prefab, copy.scene);
                manager.name = ManagerName;
                var component = manager.GetComponent("GestureManager");
                if (!component) throw new InvalidOperationException("Gesture Manager のコンポーネントが見つかりません。");
                if (settings != null)
                    JsonUtility.FromJsonOverwrite(settings, managerType.GetField("settings").GetValue(component));
                using (var serialized = new SerializedObject(component))
                {
                    var favourite = serialized.FindProperty("settings.favourite");
                    if (favourite != null)
                    {
                        favourite.objectReferenceValue = copy.GetComponent<VRCAvatarDescriptor>();
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                        PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                    }
                }
                SessionState.SetBool(GestureKey, true);
                // Selecting the manager here can initialize its Inspector before the Base copy is ready.
                EditorApplication.EnterPlaymode();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Close();
                return false;
            }
        }

        private static void OnLabPlayMode(PlayModeStateChange state)
        {
            Pressed.Clear();
            if (!PlaySession) return;
            if (state == PlayModeStateChange.ExitingPlayMode) ReleaseDriver();
            // NDMF Apply on Play rejects an EditorOnly avatar root. Only change the Lab copy.
            if (state == PlayModeStateChange.ExitingEditMode && IsOpen)
            {
                var copy = FindAvatar();
                if (copy) copy.tag = "Untagged";
            }
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                if (IsOpen)
                {
                    BindStage();
                    var settings = PreviewMotionSettings.instance;
                    _preview = new PreviewBaseLayer(settings.Get);
                    try { _preview.Install(FindAvatar(), settings.Enabled); }
                    catch (Exception e)
                    {
                        _preview.Dispose();
                        Debug.LogWarning("[natuAvatarChecker] 代替モーションを適用できませんでした。 " + e.Message);
                    }
                    EnterZone("standard", false);
                }
                EditorApplication.delayCall += () =>
                {
                    if (!PlaySession || !EditorApplication.isPlaying || !IsOpen) return;
                    if (GestureSession && !GestureLocomotion.Connect(StageManager(), FindAvatar()))
                        SelectManager();
                    FocusSceneView();
                    SceneView.lastActiveSceneView?.Focus();
                };
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                _preview?.Dispose();
                _preview = null;
                var copy = IsOpen ? FindAvatar() : null;
                if (copy) copy.tag = "EditorOnly";
                SessionState.EraseBool(GestureKey);
                SessionState.EraseBool(StandaloneKey);
                // Inspector repaint (delayCall) can stall while Unity is in the background.
                EditorApplication.update += RestoreAfterPlay;
            }
        }

        private static void RestoreAfterPlay()
        {
            if (EditorApplication.isUpdating || EditorApplication.isCompiling) return;
            EditorApplication.update -= RestoreAfterPlay;
            if (!EditorApplication.isPlayingOrWillChangePlaymode && IsOpen) Close();
        }

        internal static void SelectManager()
        {
            var manager = StageManager();
            if (manager && manager.GetComponent("GestureManager"))
            {
                Selection.activeGameObject = manager;
                EditorGUIUtility.PingObject(manager);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>
    /// 一時シーンに撮影ステージとアバターのコピーを作り、その場で照明と動きを確認する。
    /// </summary>
    [InitializeOnLoad]
    public static partial class LightingLab
    {
        public const string RootName = "natuAvatarChecker Lighting Lab";
        private const string PrevScenesKey = "VrcAvatarChecker.Lab.PrevScenes";
        private const string AvatarNameKey = "VrcAvatarChecker.Lab.Avatar";
        private static readonly LabMotion Motion = new LabMotion();
        private static ILabDriver _driver;
        private static float _height;
        internal static string MotionLabel
        {
            get
            {
                if (!PlaySession) return Tr("編集モード", "Edit mode");
                if (_driver == null || !_driver.Ready) return Tr("準備中", "Preparing");
                if (_driver.Locked) return Tr("移動ロック中", "Movement locked");
                if (!Motion.Grounded) return Motion.Velocity.y > 0 ? Tr("ジャンプ", "Jump") : Tr("落下", "Falling");
                if (Motion.AngularY != 0 && Motion.Velocity.sqrMagnitude < 0.001f) return Tr("旋回", "Turning");
                return Motion.Upright < 0.4f ? Tr("伏せ", "Prone") : Motion.Upright < 0.7f ? Tr("しゃがみ", "Crouching") :
                    Motion.Running ? Tr("走行", "Running") : Motion.Velocity.magnitude > 0.01f ? Tr("歩行", "Walking") : Tr("待機", "Idle");
            }
        }

        public static bool IsOpen => FindRoot() != null;
        private static PreviewBaseLayer _preview;
        internal static string BaseName => _preview?.BaseName ?? "Base";
        internal static string BaseClip => _preview?.Label(_driver?.BaseMotion?.CurrentClip) ?? "—";
        public static string CurrentZone { get; private set; } = "standard";
        public static bool WalkMode { get; set; } = true;

        private static readonly HashSet<KeyCode> Pressed = new HashSet<KeyCode>();
        internal static void StopInput() => Pressed.Clear();
        private static double _lastUpdate;
        private static float _gain = 1f, _ambient = 1f, _yaw, _pitch;
        private static Color _tint = Color.white;
        private static Transform _lights;
        private static Camera _camera;
        private static int _framing;
        internal static Camera StageCamera => _camera;
        internal static float Gain => _gain;
        internal static float Ambient => _ambient;
        internal static float Yaw => _yaw;
        internal static float Pitch => _pitch;
        internal static Color Tint => _tint;
        internal static int Framing => _framing;
        internal static float FramingDistance => _height * (_framing == 0 ? 2.1f : _framing == 1 ? 1.2f : 0.72f);


        static LightingLab()
        {
            SceneView.duringSceneGui += OnSceneGui;
            SceneView.beforeSceneGui += ReadKeys;
            AssemblyReloadEvents.beforeAssemblyReload += ReleaseDriver;
            EditorApplication.update += OnUpdate;
            EditorApplication.playModeStateChanged += OnLabPlayMode;
        }

        // ---- 開く・閉じる ----

        /// <summary>Lighting Lab を開く。アバターのコピーを置き、NDMF があれば適用してから表示する。</summary>
        public static bool Open(GameObject avatar, bool applyNdmf = true) =>
            OpenStage(avatar, applyNdmf, selectCopy: true);

        private static bool OpenStage(GameObject avatar, bool applyNdmf, bool selectCopy)
        {
            avatar = AvatarChecker.FindAvatarRoot(avatar) ?? avatar;
            if (avatar == null) return false;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog(AvatarCheckReport.ToolName, Tr("Play モード中は Lighting Lab を開けません。Play モードを終了してください。", "Exit Play mode before opening the studio."), "OK");
                return false;
            }

            Scene lab;
            var toClose = new List<Scene>();
            if (!IsOpen)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
                // パッケージが内部で使うシーン（NDMF のプレビュー用など）は対象外にする
                var loaded = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
                    .Where(s => s.isLoaded && !(s.path ?? "").StartsWith("Packages/")).ToList();
                // 無題のシーンは、変更が無ければ閉じても失うものがない（閉じた後は新しいシーンに戻す）。
                // 保存を断られた場合は、元の変更を破棄せずに中止する。
                if (loaded.Any(s => s.isDirty))
                {
                    EditorUtility.DisplayDialog(AvatarCheckReport.ToolName,
                        Tr("未保存の変更があります。シーンを保存してから、もう一度お試しください。", "Save pending scene changes and try again."), "OK");
                    return false;
                }
                // アクティブなシーンを先頭にして覚えておく（閉じるときに開き直す）
                var active = SceneManager.GetActiveScene();
                var prev = loaded.Where(s => !string.IsNullOrEmpty(s.path))
                    .OrderBy(s => s == active ? 0 : 1).Select(s => s.path).ToList();
                SessionState.SetString(PrevScenesKey, string.Join("|", prev));
                SceneViewSnapshot.Save();
                foreach (var window in Resources.FindObjectsOfTypeAll<AvatarCheckerWindow>())
                    window.RememberPreviewTarget();

                // 変更のない無題のシーンは先に閉じる（無題のシーンがあると、シーンを追加で開けないため）
                bool canAdd = true;
                foreach (var s in loaded.Where(s => string.IsNullOrEmpty(s.path)))
                {
                    if (SceneManager.sceneCount > 1 && EditorSceneManager.CloseScene(s, true)) continue;
                    canAdd = false;
                }
                toClose.AddRange(loaded.Where(s => !string.IsNullOrEmpty(s.path)));

                // テスト用シーンを追加で開いてアクティブにし、そこへワールドとアバターのコピーを作る。
                // 追加で開けないとき（無題のシーンしか無いとき）は、置き換えて開く。
                lab = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, canAdd ? NewSceneMode.Additive : NewSceneMode.Single);
                SceneManager.SetActiveScene(lab);
                BuildWorld();
            }
            else
            {
                lab = SceneManager.GetActiveScene();
                var old = FindAvatar();
                if (old == avatar) return true;
                if (old != null) Object.DestroyImmediate(old);
            }

            var copy = Object.Instantiate(avatar);
            if (copy.scene != lab) SceneManager.MoveGameObjectToScene(copy, lab);
            copy.SetActive(true);
            copy.name = "[Lab] " + avatar.name;
            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            SessionState.SetString(AvatarNameKey, copy.name);

            if (applyNdmf && NdmfBridge.IsAvailable)
            {
                try { NdmfBridge.ProcessAvatar(copy); }
                catch (Exception e) { Debug.LogWarning($"[{AvatarCheckReport.ToolName}] Lighting Lab で NDMF の適用に失敗しました（ビルド前の構成で表示します）: {e.InnerException?.Message ?? e.Message}"); }
            }
            // 誤ってこのコピーをアップロードしないように（NDMF は EditorOnly を取り除くので、適用の後に付ける）
            if (copy != null) copy.tag = "EditorOnly";

            // 元のシーンは閉じる（保存はしない。変更は加えていない）
            foreach (var s in toClose)
            {
                if (s.IsValid() && s.isLoaded) EditorSceneManager.CloseScene(s, true);
            }

            BindStage();
            WalkMode = true;
            EnterZone("standard", teleport: true);
            // Selecting the animated avatar keeps its inspectors and Scene handles busy every frame.
            if (selectCopy) Selection.activeGameObject = copy;
            FocusSceneView();
            return true;
        }

        /// <summary>Lighting Lab を閉じ、開く前のシーンに戻る。</summary>
        public static void Close()
        {
            Pressed.Clear();
            if (!IsOpen || string.IsNullOrEmpty(SessionState.GetString(AvatarNameKey, ""))) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (PlaySession) EditorApplication.ExitPlaymode();
                return;
            }
            ReleaseStudio();
            SessionState.EraseBool(GestureKey);
            SessionState.EraseBool(StandaloneKey);
            SessionState.EraseString(AvatarNameKey);
            var prev = SessionState.GetString(PrevScenesKey, "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            SessionState.EraseString(PrevScenesKey);
            if (prev.Length == 0)
            {
                EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            }
            else
            {
                EditorSceneManager.OpenScene(prev[0], OpenSceneMode.Single);
                foreach (var p in prev.Skip(1))
                    EditorSceneManager.OpenScene(p, OpenSceneMode.Additive);
            }
            SceneViewSnapshot.Restore();
            foreach (var window in Resources.FindObjectsOfTypeAll<AvatarCheckerWindow>())
                window.RestorePreviewTarget();
        }

        private static GameObject FindRoot()
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || string.IsNullOrEmpty(SessionState.GetString(AvatarNameKey, ""))) return null;
            return scene.GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
        }

        public static GameObject FindAvatar()
        {
            var name = SessionState.GetString(AvatarNameKey, "");
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || string.IsNullOrEmpty(name)) return null;
            return scene.GetRootGameObjects().FirstOrDefault(g => g.name == name);
        }

        private static void BuildWorld()
        {
            var root = new GameObject(RootName);
            LabStage.Build(root.transform);
            new GameObject("Lights").transform.SetParent(root.transform, false);
            var camera = new GameObject("Lab Camera", typeof(Camera));
            camera.tag = "MainCamera";
            camera.transform.SetParent(root.transform, false);
            var cam = camera.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 35;
            cam.nearClipPlane = 0.02f;
        }

        private static void BindStage()
        {
            var root = FindRoot();
            var avatar = FindAvatar();
            if (!root || !avatar) return;
            _camera = root.transform.Find("Lab Camera").GetComponent<Camera>();
            _lights = root.transform.Find("Lights");
            var descriptor = avatar.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
            _height = descriptor && descriptor.ViewPosition.y > 0.1f ?
                Mathf.Abs(descriptor.ViewPosition.y * avatar.transform.lossyScale.y) * 1.14f :
                Mathf.Max(0.5f, CaptureRenderer.AvatarBounds(avatar).size.y);
            ReleaseDriver();
            Motion.Reset();
            Pressed.Clear();
            _framing = 0;
        }

        private static void ReleaseDriver()
        {
            _driver?.Dispose();
            _driver = null;
        }

        private static void ReleaseStudio()
        {
            ReleaseDriver();
            _camera = null;
            _lights = null;
            var studio = FindRoot().transform.Find("Studio");
            if (!studio) return;
            foreach (var filter in studio.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                var material = filter.GetComponent<MeshRenderer>().sharedMaterial;
                if (mesh && !EditorUtility.IsPersistent(mesh)) Object.DestroyImmediate(mesh);
                if (material && !EditorUtility.IsPersistent(material)) Object.DestroyImmediate(material);
            }
        }

        // Retain the old API for callers. All presets now use the same stage.
        public static Vector3 ZonePosition(string id) => Vector3.zero;

        public static void EnterZone(string id, bool teleport)
        {
            if (!_lights) BindStage();
            if (!_lights) return;
            if (teleport) CenterAvatar();
            var preset = LightingPresets.Get(id);
            CurrentZone = preset.Id;
            for (int i = _lights.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(_lights.GetChild(i).gameObject);
            LightingPresets.BuildLights(preset, (name, types) =>
            {
                var obj = new GameObject(name, types);
                obj.transform.SetParent(_lights, false);
                return obj;
            }, Vector3.up * (_height * 0.5f), _height, null);
            LabStage.AddBackdropLights(_lights.parent.Find("Studio"), FindAvatar().transform, preset);
            Adjust(1, 1, 0, 0, Color.white);
        }

        internal static void Adjust(float gain, float ambient, float yaw, float pitch, Color tint)
        {
            if (!_lights) return;
            _gain = gain;
            _ambient = ambient;
            _yaw = yaw;
            _pitch = pitch;
            _tint = tint;
            var preset = LightingPresets.Get(CurrentZone);
            LightingPresets.ApplyAmbient(preset.Ambient * ambient);
            var backdrop = _lights.parent.Find("Studio").GetComponentsInChildren<Light>();
            int pointIndex = 0;
            for (int i = 0; i < preset.Lights.Length; i++)
            {
                var spec = preset.Lights[i];
                var light = _lights.GetChild(i).GetComponent<Light>();
                light.color = spec.Color * tint;
                light.intensity = spec.Intensity * gain;
                if (spec.Type == LightType.Point && pointIndex < backdrop.Length)
                {
                    var wall = backdrop[pointIndex++];
                    wall.color = light.color;
                    wall.intensity = light.intensity;
                }
                light.transform.rotation = Quaternion.Euler(spec.Euler + new Vector3(pitch, yaw, 0));
                var rotation = Quaternion.Euler(pitch, yaw, 0);
                light.transform.localPosition = (Vector3.up * 0.5f + rotation * spec.Offset) * _height;
            }
            if (_camera) _camera.backgroundColor = preset.Background;
            UpdateGameCamera();
            SceneView.RepaintAll();
        }

        internal static void CenterAvatar()
        {
            var avatar = FindAvatar();
            if (!avatar) return;
            Pressed.Clear();
            Motion.Reset();
            _driver?.Send(Motion);
            avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            UpdateGameCamera();
            FocusSceneView();
        }

        internal static void Frame(int index)
        {
            _framing = index;
            UpdateGameCamera();
            FocusSceneView();
        }

        private static void OnUpdate()
        {
            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Clamp((float)(now - _lastUpdate), 0f, 0.1f);
            _lastUpdate = now;
            if (!WalkMode || (EditorApplication.isPlaying && !PlaySession) ||
                (!(EditorWindow.focusedWindow is SceneView) && !(EditorWindow.focusedWindow is AvatarCheckerWindow)) ||
                EditorApplication.isPaused) Pressed.Clear();
            if (EditorApplication.isPaused || (EditorApplication.isPlaying && !PlaySession)) return;
            if (Pressed.Count == 0 && !Motion.Moving && !PlaySession) return;
            if (!IsOpen) return;
            var avatar = FindAvatar();
            var view = SceneView.lastActiveSceneView;
            if (!avatar || !view) { Pressed.Clear(); return; }
            if (!_camera) BindStage();
            bool playing = PlaySession && Application.isPlaying;
            if (playing && !GestureSession && _driver == null)
                _driver = new StandaloneDriver(avatar, _preview?.Installed == true);
            if (playing && GestureSession && _driver == null)
            {
                var manager = StageManager();
                var component = manager ? manager.GetComponent("GestureManager") : null;
                if (component) _driver = new GestureLocomotion(component, avatar);
            }
            bool locked = playing && _driver != null && _driver.Ready && _driver.Locked;
            if (locked) Pressed.Clear();
            if (playing && !Motion.Moving && Pressed.Count == 0)
            {
                _driver?.Send(Motion);
                UpdateGameCamera(avatar);
                return;
            }

            int Key(KeyCode code) => Pressed.Contains(code) ? 1 : 0;
            var input = new Vector2(Key(KeyCode.D) - Key(KeyCode.A), Key(KeyCode.W) - Key(KeyCode.S));
            var turn = Key(KeyCode.E) - Key(KeyCode.Q);
            var t = avatar.transform;
            // In Play, input is relative to avatar forward so backward and strafe clips can play.
            float yaw = playing ? t.eulerAngles.y : view.rotation.eulerAngles.y;
            var old = t.position;
            var next = Motion.Advance(old, yaw, input, Key(KeyCode.LeftShift) + Key(KeyCode.RightShift) > 0, turn, dt);
            t.position = next;
            if (playing)
            {
                if (turn != 0) t.rotation = Quaternion.Euler(0, yaw + Motion.AngularY * dt, 0);
                _driver?.Send(Motion);
            }
            else if ((next - old).sqrMagnitude > 0.000001f)
                t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(next - old), Mathf.Clamp01(dt * 10));
            view.pivot += next - old;
            UpdateGameCamera(avatar);
            view.Repaint();
        }

        private static void UpdateGameCamera(GameObject avatar = null)
        {
            if (!avatar) avatar = FindAvatar();
            if (!_camera || !avatar) return;
            var t = avatar.transform;
            if (_lights) _lights.position = t.position;
            var center = t.position + Vector3.up * (_height * 0.5f);
            if (_framing != 0)
            {
                var animator = avatar.GetComponent<Animator>();
                var head = animator && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
                center = head ? head.position + Vector3.up * (_height * 0.05f) : t.position + Vector3.up * (_height * 0.88f);
                if (_framing == 1) center -= Vector3.up * (_height * 0.12f);
            }
            _camera.transform.position = center + t.forward * FramingDistance;
            _camera.transform.LookAt(center);
        }

        private static void FocusSceneView()
        {
            var view = SceneView.lastActiveSceneView;
            if (!view || !_camera) return;
            var avatar = FindAvatar();
            if (!avatar) return;
            var distance = FramingDistance;
            var center = _camera.transform.position + _camera.transform.forward * distance;
            if (view.in2DMode) view.in2DMode = false;
            view.LookAt(center, _camera.transform.rotation * Quaternion.Euler(5, 0, 0), distance * 0.39f, false, true);
        }

        private static void OnSceneGui(SceneView view)
        {
            if (!IsOpen) return;
            Handles.BeginGUI();
            var rect = new Rect(8, Mathf.Max(0, view.position.height - 95), Mathf.Min(440, view.position.width - 16), 57);
            EditorGUI.DrawRect(rect, new Color(0.06f, 0.10f, 0.14f, 0.92f));
            GUI.Label(new Rect(rect.x + 8, rect.y + 3, rect.width - 92, 20),
                $"{LightingPresets.Get(CurrentZone).DisplayLabel}   /   {MotionLabel}   {Motion.Velocity.magnitude:F1} m/s", UiStyles.Overlay);
            if (GUI.Button(new Rect(rect.xMax - 78, rect.y + 4, 72, 20), Tr("操作パネル", "Panel")))
                EditorApplication.delayCall += () => AvatarCheckerWindow.Open().Focus();
            var row = new Rect(rect.x + 6, rect.y + 28, rect.width - 12, UiStyles.ButtonHeight);
            if (GUI.Button(UiStyles.Cell(row, 0, 2), Tr("中央へ", "Center"))) CenterAvatar();
            if (GUI.Button(UiStyles.Cell(row, 1, 2), Tr("終了", "Close"))) EditorApplication.delayCall += Close;
            Handles.EndGUI();
        }

        private static void ReadKeys(SceneView view)
        {
            if (Event.current.isKey && IsOpen) HandleKeys();
        }

        internal static void HandleKeys()
        {
            var e = Event.current;
            if (!WalkMode || e == null) return;
            if ((EditorGUIUtility.editingTextField && EditorWindow.focusedWindow is AvatarCheckerWindow)
                || (EditorApplication.isPlaying && !PlaySession)) return;
            bool extra = PlaySession && (e.keyCode == KeyCode.C || e.keyCode == KeyCode.Z ||
                e.keyCode == KeyCode.Space || e.keyCode == KeyCode.Q || e.keyCode == KeyCode.E);
            bool isWalkKey = extra || e.keyCode == KeyCode.RightShift || e.keyCode == KeyCode.W || e.keyCode == KeyCode.A || e.keyCode == KeyCode.S ||
                             e.keyCode == KeyCode.D || e.keyCode == KeyCode.LeftShift;
            if (!isWalkKey) return;
            // 右ドラッグ中（フライスルー）や修飾キー付きは Unity の操作を優先する
            if (Event.current.button == 1 && e.isMouse) return;
            if (e.type == EventType.KeyDown)
            {
                if (e.alt || e.control || e.command || (Tools.viewTool == ViewTool.FPS && GUIUtility.hotControl != 0)) return;
                if (Pressed.Add(e.keyCode) && extra)
                {
                    if (e.keyCode == KeyCode.Space) Motion.Jump();
                    if (e.keyCode == KeyCode.C) Motion.TogglePose(0.55f);
                    if (e.keyCode == KeyCode.Z) Motion.TogglePose(0.2f);
                }
                e.Use();
            }
            else if (e.type == EventType.KeyUp)
            {
                Pressed.Remove(e.keyCode);
                e.Use();
            }
        }
    }
}

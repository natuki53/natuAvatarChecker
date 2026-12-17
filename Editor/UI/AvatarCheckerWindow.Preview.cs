using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    internal struct PreviewRefresh
    {
        private double next;
        private int rate;
        private int? lastPlayFrame;

        internal bool Due(double now, int fps) => fps <= 0 || rate != fps || now >= next;

        internal bool Begin(double now, int fps, int? playFrame)
        {
            if (!Due(now, fps) || (playFrame.HasValue && lastPlayFrame == playFrame)) return false;
            if (fps > 0)
            {
                // Keep the cadence anchored to the first frame. Skip elapsed slots after a stall.
                double interval = 1.0 / fps;
                next = rate != fps ? now + interval : next + (1 + Math.Floor((now - next) / interval)) * interval;
            }
            rate = fps;
            lastPlayFrame = playFrame;
            return true;
        }
    }

    public partial class AvatarCheckerWindow
    {
        [SerializeField] private float monitorHeight;
        private readonly StudioView view = new StudioView();
        private double lastViewUpdate;
        private float resizeOrigin;
        private object radialModule;
        private VisualElement radial;
        private FieldInfo radialRect;
        private Action<VisualElement, Rect> renderRadial;
        private int requestedSamples;

        private static bool ResetLightField(ref Rect rect, string label, bool changed)
        {
            var button = new Rect(rect.xMax - 22, rect.y, 22, rect.height);
            rect.xMax -= 26;
            using (new EditorGUI.DisabledScope(!changed))
            {
                var icon = new GUIContent(EditorGUIUtility.IconContent("Refresh").image,
                    Tr(label + "をリセット", "Reset " + label));
                if (!GUI.Button(button, icon, EditorStyles.miniButton)) return false;
                GUI.changed = true;
                GUIUtility.keyboardControl = 0;
                return true;
            }
        }

        private static float LightSlider(string label, float value, float min, float max)
        {
            var rect = EditorGUILayout.GetControlRect();
            float center = (min + max) * 0.5f;
            bool reset = ResetLightField(ref rect, label, !Mathf.Approximately(center, value));
            float next = EditorGUI.Slider(rect, label, value, min, max);
            return reset ? center : next;
        }

        private sealed class PreviewOptions : PopupWindowContent
        {
            public override Vector2 GetWindowSize() => new Vector2(288, 138);

            public override void OnGUI(Rect rect)
            {
                var settings = CheckerPreferences.instance;
                using (new EditorGUILayout.VerticalScope(EditorStyles.inspectorDefaultMargins))
                {
                    GUILayout.Label(Tr("プレビュー設定", "Preview settings"), EditorStyles.boldLabel);
                    EditorGUI.BeginChangeCheck();
                    settings.samples = EditorGUILayout.IntPopup(Tr("アンチエイリアス", "Anti-aliasing"), settings.samples,
                        new[] { Tr("オフ", "Off"), "2x MSAA", "4x MSAA", "8x MSAA" }, new[] { 1, 2, 4, 8 });
                    settings.resolution = EditorGUILayout.IntPopup(Tr("描画解像度", "Render scale"), settings.resolution,
                        new[] { "75%", "100%", "125%", "150%", "200%" }, new[] { 75, 100, 125, 150, 200 });
                    settings.fps = EditorGUILayout.IntPopup(Tr("更新頻度", "Frame rate"), settings.fps,
                        new[] { Tr("自動（Unity に追従）", "Auto (Unity)"), "15 FPS", "24 FPS", "30 FPS", "60 FPS" },
                        new[] { AutoFps, 15, 24, 30, 60 });
                    bool reset = GUILayout.Button(Tr("初期値に戻す", "Restore defaults"));
                    if (reset)
                    {
                        settings.samples = 4;
                        settings.resolution = 125;
                        settings.fps = AutoFps;
                    }
                    if (EditorGUI.EndChangeCheck() || reset) settings.SavePreview();
                }
            }
        }

        private static LightingPreset DrawPresets(LightingPreset active)
        {
            var presets = LightingPresets.All;
            for (int i = 0; i < presets.Length; i += 4)
            {
                var row = UiStyles.ButtonRow();
                for (int j = 0; j < 4 && i + j < presets.Length; j++)
                {
                    var preset = presets[i + j];
                    if (GUI.Toggle(UiStyles.Cell(row, j, 4), active == preset, preset.DisplayLabel, GUI.skin.button))
                        active = preset;
                }
            }
            return active;
        }

        private void DrawStagePreview(Camera camera)
        {
            BindRadial(LightingLab.GestureModule);
            bool side = LightingLab.PlaySession && position.width >= 780;
            float limit = Mathf.Max(160, position.height - 108);
            float autoHeight = Mathf.Clamp(position.height * 0.42f, side ? 300 : 180, 520);
            float height = Mathf.Clamp(monitorHeight > 0 ? monitorHeight : autoHeight, 145, limit);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                {
                    if (camera) DrawMonitor(camera, height, limit);
                    var row = UiStyles.ButtonRow();
                    for (int i = 0; i < FramingNames.Length; i++)
                    {
                        if (GUI.Toggle(UiStyles.Cell(row, i, 5), LightingLab.Framing == i, Tr(FramingNames[i], EnglishFraming[i]), GUI.skin.button)
                            && LightingLab.Framing != i)
                        {
                            ResetView();
                            LightingLab.Frame(i);
                        }
                    }
                    mirrorPreview = GUI.Toggle(UiStyles.Cell(row, 3, 5), mirrorPreview, Tr("鏡表示", "Mirror"), GUI.skin.button);
                    if (GUI.Button(UiStyles.Cell(row, 4, 5), Tr("中央へ", "Center")))
                    {
                        ResetView();
                        LightingLab.CenterAvatar();
                    }
                }
                if (side)
                {
                    GUILayout.Space(8);
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(316))) DrawRadial(height);
                }
            }
            if (LightingLab.PlaySession && !side) DrawRadial(radial == null ? 46 : 308);
        }

        private void ResetView()
        {
            view.Reset();
            previewRefresh = default;
        }

        private void OnLostFocus() => view.End();

        private void DrawMonitor(Camera camera, float height, float limit)
        {
            var frame = GUILayoutUtility.GetRect(1, height, GUILayout.ExpandWidth(true));
            var grip = GUILayoutUtility.GetRect(1, 9, GUILayout.ExpandWidth(true));
            var e = Event.current;
            var id = GUIUtility.GetControlID("natuAvatarChecker.Monitor".GetHashCode(), FocusType.Passive);
            EditorGUIUtility.AddCursorRect(grip, MouseCursor.ResizeVertical);
            if (e.type == EventType.ScrollWheel && frame.Contains(e.mousePosition))
            {
                view.Wheel(e.delta.y);
                previewRefresh = default;
                e.Use();
            }
            if (e.type == EventType.MouseDown && GUIUtility.hotControl == 0)
            {
                var action = StudioView.Drag.None;
                if (frame.Contains(e.mousePosition))
                {
                    if (e.button == 2) action = StudioView.Drag.Pan;
                    if (e.button == 0 && e.alt) action = StudioView.Drag.Orbit;
                    if (e.button == 1) action = e.alt ? StudioView.Drag.Zoom : StudioView.Drag.Look;
                }
                if (e.button == 0 && grip.Contains(e.mousePosition))
                {
                    if (e.clickCount == 2) { monitorHeight = 0; e.Use(); }
                    else
                    {
                        resizeOrigin = height - e.mousePosition.y;
                        action = StudioView.Drag.Resize;
                    }
                }
                if (action != StudioView.Drag.None)
                {
                    GUIUtility.keyboardControl = 0;
                    GUIUtility.hotControl = id;
                    view.Begin(action);
                    if (action == StudioView.Drag.Look) LightingLab.StopInput();
                    e.Use();
                }
            }
            if (GUIUtility.hotControl == id)
            {
                if (view.Action == StudioView.Drag.Pan) EditorGUIUtility.AddCursorRect(frame, MouseCursor.Pan);
                if (e.type == EventType.MouseDrag)
                {
                    if (view.Action == StudioView.Drag.Resize)
                        monitorHeight = Mathf.Clamp(resizeOrigin + e.mousePosition.y, 145, limit);
                    else view.Move(e.delta, camera.fieldOfView, Mathf.Min(frame.width, frame.height), mirrorPreview);
                    previewRefresh = default;
                    e.Use();
                    Repaint();
                }
                else if (e.rawType == EventType.MouseUp || e.type == EventType.Ignore)
                {
                    GUIUtility.hotControl = 0;
                    view.End();
                    if (e.type != EventType.Ignore) e.Use();
                }
            }
            if (e.type == EventType.Repaint && frame.width > 1)
            {
                RenderMonitor(camera, frame);
                EditorGUI.DrawRect(new Rect(grip.center.x - 23, grip.y + 3, 46, 3), Color.gray);
            }
            if (GUI.Button(new Rect(frame.xMax - 61, frame.y + 5, 56, 19),
                new GUIContent($"{view.Zoom * 100:0}%", Tr("視点をリセット", "Reset view")), EditorStyles.miniButton))
                ResetView();
            var gear = new Rect(frame.xMax - 31, frame.yMax - 29, 26, 24);
            var icon = new GUIContent(EditorGUIUtility.IconContent("Settings").image, Tr("プレビュー設定", "Preview settings"));
            if (GUI.Button(gear, icon, EditorStyles.miniButton))
                UnityEditor.PopupWindow.Show(gear, new PreviewOptions());
        }

        private void RenderMonitor(Camera camera, Rect frame)
        {
            // Render at the display's physical resolution plus a small supersampling margin.
            var settings = CheckerPreferences.instance;
            float scale = Mathf.Min(EditorGUIUtility.pixelsPerPoint * settings.resolution / 100f, 3840 / frame.width, 2160 / frame.height);
            var w = Mathf.Max(2, Mathf.RoundToInt(frame.width * scale));
            var h = Mathf.Max(2, Mathf.RoundToInt(frame.height * scale));
            if (!monitor || monitor.width != w || monitor.height != h || settings.samples != requestedSamples)
            {
                ReleaseMonitor();
                requestedSamples = settings.samples;
                var descriptor = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 24)
                {
                    msaaSamples = requestedSamples,
                    sRGB = QualitySettings.activeColorSpace == ColorSpace.Linear
                };
                descriptor.msaaSamples = Mathf.Max(1, SystemInfo.GetRenderTextureSupportedMSAASampleCount(descriptor));
                monitor = new RenderTexture(descriptor)
                {
                    hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                previewRefresh = default;
            }
            int? playFrame = EditorApplication.isPlaying && !EditorApplication.isPaused ? Time.frameCount : (int?)null;
            if (previewRefresh.Begin(EditorApplication.timeSinceStartup, settings.PreviewFps, playFrame))
            {
                var target = camera.targetTexture;
                var previous = RenderTexture.active;
                var fov = camera.fieldOfView;
                var origin = camera.transform.position;
                var rotation = camera.transform.rotation;
                var msaa = camera.allowMSAA;
                try
                {
                    camera.allowMSAA = monitor.antiAliasing > 1;
                    camera.targetTexture = monitor;
                    camera.transform.SetPositionAndRotation(origin + rotation * (view.Offset * LightingLab.FramingDistance),
                        rotation * view.Rotation);
                    var factor = Mathf.Min(1, (float)w / h);
                    camera.fieldOfView = 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f) / factor);
                    camera.Render();
                }
                finally
                {
                    camera.transform.SetPositionAndRotation(origin, rotation);
                    camera.allowMSAA = msaa;
                    camera.fieldOfView = fov;
                    camera.targetTexture = target;
                    RenderTexture.active = previous;
                }
            }
            // Unity tints IMGUI controls during Play. Preserve the camera's actual colors.
            var tint = GUI.color;
            try
            {
                GUI.color = Color.white;
                GUI.DrawTextureWithTexCoords(frame, monitor, mirrorPreview ? new Rect(1, 0, -1, 1) : new Rect(0, 0, 1, 1), false);
            }
            finally { GUI.color = tint; }
        }

        // Gesture Manager's public extension API. No package reference is needed for standalone Play.
        private void BindRadial(object module)
        {
            if (ReferenceEquals(radialModule, module)) return;
            DetachRadial();
            if (module == null) return;
            radialModule = module;
            try
            {
                var create = module.GetType().GetMethod("GetOrCreateRadial", new[] { typeof(ScriptableObject) });
                var element = create?.Invoke(module, new object[] { this }) as VisualElement;
                if (element == null) return;
                var type = element.GetType();
                radialRect = type.GetField("Rect");
                var method = type.GetMethod("Render", new[] { typeof(VisualElement), typeof(Rect) });
                if (radialRect == null || method == null) return;
                renderRadial = (Action<VisualElement, Rect>)method.CreateDelegate(typeof(Action<VisualElement, Rect>), element);
                radial = element;
            }
            catch (Exception e) { Debug.LogWarning("[natuAvatarChecker] Radial Menu: " + e.GetBaseException().Message); }
        }

        internal static float RadialScale(float height) => Mathf.Clamp(height / 308f, 0.01f, 1f);

        private void DrawRadial(float height)
        {
            var rect = GUILayoutUtility.GetRect(300, height, GUILayout.ExpandWidth(true));
            if (radial == null)
            {
                EditorGUI.DrawRect(rect, UiStyles.Card);
                GUI.Label(rect, Tr("接続待ち", "Waiting for connection"), EditorStyles.centeredGreyMiniLabel);
                if (height > 46) GUILayout.Space(EditorGUIUtility.singleLineHeight);
                return;
            }
            var e = Event.current;
            if (e.type == EventType.Layout || e.type == EventType.Used) rect = (Rect)radialRect.GetValue(radial);
            else radialRect.SetValue(radial, rect);
            var id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.MouseDown)
            {
                if (e.button != 0 || !rect.Contains(e.mousePosition) || GUIUtility.hotControl != 0) return;
                GUIUtility.hotControl = id;
            }
            if (e.type == EventType.MouseUp)
            {
                if (GUIUtility.hotControl != id) return;
                GUIUtility.hotControl = 0;
            }
            // Match the monitor's vertical center. Below the native menu size, transform
            // the pointer about the same center to keep all the slices clickable.
            float scale = RadialScale(height);
            radial.style.scale = new Scale(new Vector3(scale, scale, 1));
            var pointer = e.mousePosition;
            try
            {
                if (scale < 1) e.mousePosition = rect.center + (pointer - rect.center) / scale;
                renderRadial(rootVisualElement, new Rect(rect.position - stageScroll, rect.size));
            }
            finally { if (scale < 1) e.mousePosition = pointer; }
        }

        private void DetachRadial()
        {
            radial?.RemoveFromHierarchy();
            radial = null;
            radialModule = null;
            renderRadial = null;
            radialRect = null;
        }
    }
}

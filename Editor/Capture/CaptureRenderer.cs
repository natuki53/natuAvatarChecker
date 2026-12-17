using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace VrcAvatarChecker
{
    public class CaptureResult
    {
        public Texture2D Image;
        /// <summary>アバターが写っている画素のうち、白飛びしている割合。</summary>
        public float WhiteRatio;
        /// <summary>アバターが写っている画素のうち、黒つぶれしている割合。</summary>
        public float BlackRatio;
        /// <summary>アバターが写っている画素の平均輝度（0〜1）。</summary>
        public float MeanLuminance;
        /// <summary>アバターが写っている画素の割合（0 なら何も写っていない）。</summary>
        public float Coverage;
    }

    /// <summary>
    /// 検査用プレビューシーンでアバターを撮影する。ユーザーのシーンの RenderSettings には触らない
    /// （プレビューシーン用の上書き設定を使う）。
    /// </summary>
    public static class CaptureRenderer
    {
        public static bool IsAvailable => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        /// <summary>アバターの見た目の範囲（メッシュのレンダラーだけで計算）。</summary>
        public static Bounds AvatarBounds(GameObject root)
        {
            // Skinned Mesh の bounds は余裕を持たせて大きめに設定されていることが多く、そのまま使うと
            // アバターが小さく写る。ボーンの位置と、MeshRenderer の bounds から範囲を求める。
            Bounds? b = null;
            void Add(Bounds rb)
            {
                if (b == null) b = rb;
                else { var x = b.Value; x.Encapsulate(rb); b = x; }
            }
            var rootPos = root.transform.position;
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled) continue;
                if (r is SkinnedMeshRenderer smr)
                {
                    var bones = smr.bones;
                    if (bones == null || bones.Length == 0 || smr.sharedMesh == null) { if (smr.sharedMesh != null) Add(smr.bounds); continue; }
                    foreach (var bone in bones)
                    {
                        if (bone == null || !bone.gameObject.activeInHierarchy) continue;
                        if ((bone.position - rootPos).magnitude > 10f) continue;
                        Add(new Bounds(bone.position, Vector3.zero));
                    }
                }
                else if (r is MeshRenderer)
                {
                    var rb = r.bounds;
                    if (rb.size.sqrMagnitude <= 0f || rb.size.magnitude > 20f) continue;
                    Add(rb);
                }
            }
            if (b != null)
            {
                // ボーンは髪先や頭頂・つま先より内側にあるので、高さに応じた余白を足す。
                var x = b.Value;
                float margin = Mathf.Max(x.size.y, 0.3f) * 0.08f;
                x.Expand(margin * 2f);
                if (x.min.y < rootPos.y + margin * 3f)
                    x.SetMinMax(new Vector3(x.min.x, rootPos.y - 0.02f, x.min.z), x.max);
                b = x;
            }
            var result = b ?? new Bounds(new Vector3(0, 0.8f, 0), new Vector3(0.6f, 1.6f, 0.4f));
            if (result.size.y < 0.1f) result = new Bounds(new Vector3(0, 0.8f, 0), new Vector3(0.6f, 1.6f, 0.4f));
            return result;
        }

        public static CaptureResult Render(AvatarWorkspace ws, LightingPreset preset, Bounds bounds, int width, int height)
        {
            var created = new List<GameObject>();
            var occluderMat = ws.Own(new Material(Shader.Find("Standard")));
            float h = Mathf.Max(bounds.size.y, 0.5f);
            created.AddRange(LightingPresets.BuildLights(preset, (n, t) => ws.CreateObject(n, t), bounds.center, h, occluderMat));

            var camGo = ws.CreateObject("CheckerCamera", typeof(Camera));
            created.Add(camGo);
            var cam = camGo.GetComponent<Camera>();
            cam.enabled = false;
            cam.scene = ws.Scene;
            cam.cameraType = CameraType.Preview;
            cam.fieldOfView = 25f;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            Frame(cam, bounds, (float)width / height);

            float oldShadowDistance = QualitySettings.shadowDistance;
            QualitySettings.shadowDistance = Mathf.Max(oldShadowDistance, 30f);

            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Color[] onBlack, onWhite;
            Unsupported.SetOverrideLightingSettings(ws.Scene);
            try
            {
                LightingPresets.ApplyAmbient(preset.Ambient);
                onBlack = RenderOnce(cam, rt, Color.black);
                onWhite = RenderOnce(cam, rt, Color.white);
            }
            finally
            {
                Unsupported.RestoreOverrideLightingSettings();
                QualitySettings.shadowDistance = oldShadowDistance;
                RenderTexture.ReleaseTemporary(rt);
                foreach (var go in created) Object.DestroyImmediate(go);
            }

            return Analyze(onBlack, onWhite, width, height, preset.Background);
        }

        /// <summary>アバター全身が収まるように、正面（+Z 側）からカメラを置く。</summary>
        public static void Frame(Camera cam, Bounds bounds, float aspect)
        {
            float halfV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float distH = bounds.extents.y / halfV;
            float distW = bounds.extents.x / (halfV * aspect);
            float dist = Mathf.Max(distH, distW) * 1.12f + bounds.extents.z;
            cam.transform.position = bounds.center + Vector3.forward * dist;
            cam.transform.rotation = Quaternion.LookRotation(Vector3.back);
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = dist * 4f + 10f;
            cam.aspect = aspect;
        }

        private static Color[] RenderOnce(Camera cam, RenderTexture rt, Color background)
        {
            cam.backgroundColor = background;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            var pixels = tex.GetPixels();
            Object.DestroyImmediate(tex);
            return pixels;
        }

        /// <summary>
        /// 黒背景と白背景の 2 枚から、アバターの不透明度と色を取り出して判定値を計算し、
        /// 表示用に背景色の上へ合成した画像を作る。
        /// </summary>
        private static CaptureResult Analyze(Color[] onBlack, Color[] onWhite, int width, int height, Color background)
        {
            var output = new Color[onBlack.Length];
            int covered = 0, white = 0, black = 0;
            double lumSum = 0;
            var bg = new Color(background.r * 0.6f + 0.1f, background.g * 0.6f + 0.1f, background.b * 0.6f + 0.1f, 1f);

            for (int i = 0; i < onBlack.Length; i++)
            {
                var b = onBlack[i];
                var w = onWhite[i];
                // 黒背景: C = a*F、白背景: C = a*F + (1-a)
                float alpha = 1f - ((w.r - b.r) + (w.g - b.g) + (w.b - b.b)) / 3f;
                alpha = Mathf.Clamp01(alpha);
                output[i] = new Color(b.r + (1 - alpha) * bg.r, b.g + (1 - alpha) * bg.g, b.b + (1 - alpha) * bg.b, 1f);

                if (alpha < 0.98f) continue;
                covered++;
                float lum = 0.2126f * b.r + 0.7152f * b.g + 0.0722f * b.b;
                lumSum += lum;
                if (b.r >= 0.97f && b.g >= 0.97f && b.b >= 0.97f) white++;
                if (lum <= 0.03f) black++;
            }

            var image = new Texture2D(width, height, TextureFormat.RGBA32, false, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
            };
            image.SetPixels(output);
            image.Apply();

            return new CaptureResult
            {
                Image = image,
                Coverage = (float)covered / onBlack.Length,
                WhiteRatio = covered > 0 ? (float)white / covered : 0f,
                BlackRatio = covered > 0 ? (float)black / covered : 0f,
                MeanLuminance = covered > 0 ? (float)(lumSum / covered) : 0f,
            };
        }
    }
}

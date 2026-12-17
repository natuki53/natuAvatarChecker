using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace VrcAvatarChecker
{
    public class LightSpec
    {
        public LightType Type = LightType.Directional;
        public Color Color = Color.white;
        public float Intensity = 1f;
        /// <summary>Directional / Spot の向き（オイラー角）。アバターは +Z を向いている前提。</summary>
        public Vector3 Euler;
        /// <summary>Point / Spot の位置（アバターの中心からの相対、アバターの高さを 1 とした比率）。</summary>
        public Vector3 Offset;
        public float Range = 4f;
        public bool Shadows = true;
    }

    /// <summary>ライティングの条件。自動撮影とシーンでの確認（Lighting Lab）で共通に使う。</summary>
    public class LightingPreset
    {
        public string Id;
        public string Label;
        internal string DisplayLabel => !CheckerPreferences.instance.english ? Label : Id switch
        {
            "standard" => "Standard", "bright" => "Bright", "dark" => "Dark", "nolight" => "No lights",
            "backlight" => "Backlit", "sunset" => "Sunset", "colored" => "Colored", "shadow" => "Shadow",
            _ => Label
        };
        public string Description;
        /// <summary>このライトで何を見るか（ユーザー向けの一言）。</summary>
        public string LookFor;
        public Color Ambient;
        public Color Background;
        public LightSpec[] Lights = Array.Empty<LightSpec>();
        /// <summary>頭上に板を置き、アバターを影の中に入れる。</summary>
        public bool Occluder;
    }

    public static class LightingPresets
    {
        public static readonly LightingPreset[] All =
        {
            new LightingPreset
            {
                Id = "standard", Label = "標準", Description = "昼間の屋外に近い、ごく普通の明るさ",
                LookFor = "基準の見た目。色や陰影が意図どおりか",
                Ambient = new Color(0.45f, 0.46f, 0.5f), Background = new Color(0.36f, 0.42f, 0.5f),
                Lights = new[] { new LightSpec { Color = new Color(1f, 0.97f, 0.92f), Intensity = 1.0f, Euler = new Vector3(40, 200, 0) } },
            },
            new LightingPreset
            {
                Id = "bright", Label = "明るすぎ", Description = "照明の強いクラブ・真っ白なワールドを想定",
                LookFor = "肌や白い服が白飛びしないか",
                Ambient = new Color(1f, 1f, 1f), Background = new Color(0.9f, 0.92f, 0.95f),
                Lights = new[] { new LightSpec { Color = Color.white, Intensity = 2.0f, Euler = new Vector3(45, 190, 0) } },
            },
            new LightingPreset
            {
                Id = "dark", Label = "暗い", Description = "夜のワールドや照明を落とした部屋",
                LookFor = "暗い場所で不自然に光っていないか",
                Ambient = new Color(0.05f, 0.055f, 0.07f), Background = new Color(0.03f, 0.035f, 0.05f),
                Lights = new[] { new LightSpec { Color = new Color(0.6f, 0.7f, 1f), Intensity = 0.12f, Euler = new Vector3(50, 160, 0) } },
            },
            new LightingPreset
            {
                Id = "nolight", Label = "ライトなし", Description = "リアルタイムライトも環境光もないワールド",
                LookFor = "真っ黒にならないか、逆に光りすぎないか",
                Ambient = Color.black, Background = new Color(0.02f, 0.02f, 0.02f),
            },
            new LightingPreset
            {
                Id = "backlight", Label = "逆光", Description = "背後から強い光が当たる状態",
                LookFor = "正面が黒くつぶれないか",
                Ambient = new Color(0.15f, 0.15f, 0.17f), Background = new Color(0.75f, 0.78f, 0.82f),
                Lights = new[] { new LightSpec { Color = Color.white, Intensity = 1.3f, Euler = new Vector3(15, 0, 0) } },
            },
            new LightingPreset
            {
                Id = "sunset", Label = "夕暮れ", Description = "低い角度からのオレンジの光と青紫の環境光",
                LookFor = "色が濁ったり、肌が不自然な色にならないか",
                Ambient = new Color(0.25f, 0.2f, 0.35f), Background = new Color(0.55f, 0.35f, 0.4f),
                Lights = new[] { new LightSpec { Color = new Color(1f, 0.55f, 0.25f), Intensity = 1.1f, Euler = new Vector3(8, 240, 0) } },
            },
            new LightingPreset
            {
                Id = "colored", Label = "カラーライト", Description = "マゼンタとシアンの色付き照明（ライブ会場など）",
                LookFor = "色付きの光で白飛びや色の破綻が起きないか",
                Ambient = new Color(0.05f, 0.05f, 0.08f), Background = new Color(0.06f, 0.04f, 0.1f),
                Lights = new[]
                {
                    new LightSpec { Type = LightType.Point, Color = new Color(1f, 0.1f, 0.8f), Intensity = 2.5f, Offset = new Vector3(-0.6f, 0.2f, 0.5f), Range = 4f, Shadows = false },
                    new LightSpec { Type = LightType.Point, Color = new Color(0.1f, 0.9f, 1f), Intensity = 2.5f, Offset = new Vector3(0.6f, 0.1f, 0.5f), Range = 4f, Shadows = false },
                },
            },
            new LightingPreset
            {
                Id = "shadow", Label = "影の中", Description = "日なたのワールドで、建物などの影に入った状態",
                LookFor = "影に入ったときに暗くなりすぎないか",
                // 多くのワールドはベイクしたライトとライトプローブで影を表すため、影の中では
                // 直接光がほぼ届かず、空からの青い環境光だけになる。リアルタイム影は lilToon などが
                // 既定で受けないので、影の板ではなく「直接光を弱めた状態」で再現する。
                Ambient = new Color(0.30f, 0.33f, 0.40f), Background = new Color(0.30f, 0.36f, 0.44f),
                Lights = new[] { new LightSpec { Color = new Color(0.75f, 0.8f, 0.9f), Intensity = 0.12f, Euler = new Vector3(60, 200, 0), Shadows = false } },
            },
        };

        public static LightingPreset Get(string id) => All.FirstOrDefault(p => p.Id == id) ?? All[0];

        /// <summary>現在の RenderSettings に環境光を設定する（呼び出し側でシーンを選んでおく）。</summary>
        public static void ApplyAmbient(Color ambient)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;
            RenderSettings.ambientIntensity = 1f;
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(QualitySettings.activeColorSpace == ColorSpace.Linear ? ambient.linear : ambient);
            RenderSettings.ambientProbe = sh;
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = null;
            RenderSettings.reflectionIntensity = Mathf.Clamp01(ambient.maxColorComponent);
        }

        /// <summary>
        /// プリセットのライトを作る。create は (名前, 追加コンポーネント) から GameObject を作る関数。
        /// center と height はアバターの中心と高さ（Point ライトの位置や影の板の大きさに使う）。
        /// </summary>
        public static List<GameObject> BuildLights(LightingPreset preset, Func<string, Type[], GameObject> create,
            Vector3 center, float height, Material occluderMaterial)
        {
            var result = new List<GameObject>();
            int i = 0;
            foreach (var spec in preset.Lights)
            {
                var go = create($"Light_{preset.Id}_{i++}", new[] { typeof(Light) });
                var light = go.GetComponent<Light>();
                light.type = spec.Type;
                light.color = spec.Color;
                light.intensity = spec.Intensity;
                light.shadows = spec.Shadows ? LightShadows.Soft : LightShadows.None;
                light.shadowStrength = 1f;
                if (spec.Type == LightType.Directional)
                {
                    go.transform.rotation = Quaternion.Euler(spec.Euler);
                }
                else
                {
                    go.transform.position = center + spec.Offset * height;
                    go.transform.rotation = Quaternion.Euler(spec.Euler);
                    light.range = spec.Range * Mathf.Max(height, 0.5f);
                }
                result.Add(go);
            }

            if (preset.Occluder && preset.Lights.Length > 0)
            {
                var dir = Quaternion.Euler(preset.Lights[0].Euler) * Vector3.forward;
                var go = create($"Occluder_{preset.Id}", new[] { typeof(MeshFilter), typeof(MeshRenderer) });
                go.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = occluderMaterial;
                mr.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                go.transform.position = center - dir * (height * 1.2f);
                go.transform.rotation = Quaternion.LookRotation(dir);
                go.transform.localScale = new Vector3(height * 3f, height * 3f, 0.02f);
                result.Add(go);
            }
            return result;
        }
    }
}

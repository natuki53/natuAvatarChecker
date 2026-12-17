using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VrcAvatarChecker
{
    /// <summary>Single studio set. Combine repeated elements per finish before entering Play.</summary>
    internal static class LabStage
    {
        internal static void Build(Transform parent)
        {
            var stage = new GameObject("Studio").transform;
            stage.SetParent(parent, false);
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            var batches = new Dictionary<Material, List<CombineInstance>>();
            Material Finish(string name, string hex)
            {
                ColorUtility.TryParseHtmlString("#" + hex, out var color);
                var mat = new Material(Shader.Find("Standard")) { name = name, color = color };
                mat.SetFloat("_Glossiness", 0.18f);
                batches.Add(mat, new List<CombineInstance>());
                return mat;
            }
            var floor = Finish("Graphite floor", "455263");
            var shell = Finish("Midnight", "101928");
            var slate = Finish("Fluted panels", "203345");
            var steel = Finish("Edge", "40576A");
            var glow = Finish("Aqua", "5ADBD6");
            var white = Finish("Diffuser", "D6FCFF");
            var warm = Finish("Amber", "FFB778");
            void Piece(Mesh mesh, Material mat, Vector3 pos, Vector3 size, Quaternion rotation)
            {
                batches[mat].Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(pos, rotation, size) });
            }
            void Bar(Material mat, Vector3 pos, float w, float h, float depth, float yaw = 0) =>
                Piece(cube, mat, pos, new Vector3(w, h, depth), Quaternion.Euler(0, yaw, 0));
            void Ring(Material mat, Vector3 center, float radius, float thickness, float depth, bool vertical = false)
            {
                const int segments = 144;
                float width = 2 * radius * Mathf.Tan(Mathf.PI / segments) + 0.002f;
                var plane = vertical ? Quaternion.Euler(-90, 0, 0) : Quaternion.identity;
                for (int i = 0; i < segments; i++)
                {
                    var rot = plane * Quaternion.Euler(0, i * 360f / segments, 0);
                    Piece(cube, mat, center + rot * Vector3.forward * radius, new Vector3(width, depth, thickness), rot);
                }
            }

            // All finishes receive the studio lighting without casting shadows onto the avatar.
            Piece(cylinder, floor, new Vector3(0, -0.09f, 0), new Vector3(16, 0.09f, 16), Quaternion.identity);
            var ground = stage.gameObject.AddComponent<BoxCollider>();
            ground.size = new Vector3(16, 0.18f, 16);
            ground.center = Vector3.down * 0.09f;
            Ring(steel, Vector3.zero, 1.46f, 0.042f, 0.004f);
            Ring(glow, Vector3.zero, 1.40f, 0.012f, 0.005f);
            Ring(steel, Vector3.zero, 5.86f, 0.07f, 0.004f);
            Ring(glow, Vector3.zero, LabMotion.Radius, 0.025f, 0.006f);
            for (int i = 0; i < 72; i++)
            {
                var rot = Quaternion.Euler(0, i * 5, 0);
                bool major = i % 9 == 0;
                Piece(cube, major ? white : steel, rot * Vector3.forward * 1.57f,
                    new Vector3(major ? 0.026f : 0.012f, 0.005f, major ? 0.15f : 0.055f), rot);
            }

            // Swept backdrop with recessed battens and paired light strips.
            for (int i = -30; i <= 30; i++)
            {
                float angle = i * 4;
                var back = Quaternion.Euler(0, angle, 0) * Vector3.back;
                Bar(shell, back * 7.7f + Vector3.up * 2.9f, 0.55f, 6, 0.14f, angle);
                if (Mathf.Abs(i) < 6) continue;
                Bar(slate, back * 7.53f + Vector3.up * 2.9f, 0.42f, 5.9f, 0.17f, angle);
                Bar(steel, back * 7.43f + Vector3.up * 2.9f, 0.027f, 5.9f, 0.04f, angle);
                if (i % 5 == 0)
                {
                    Bar(i % 10 == 0 ? warm : glow, back * 7.38f + Vector3.up * 2.95f, 0.064f, 4.7f, 0.025f, angle);
                    Bar(white, back * 7.38f + Vector3.up * 0.37f, 0.064f, 0.28f, 0.03f, angle);
                }
            }
            var halo = new Vector3(0, 2.0f, -7.08f);
            Ring(slate, halo, 2.14f, 0.29f, 0.11f, true);
            Ring(glow, halo + Vector3.forward * 0.075f, 2.03f, 0.043f, 0.04f, true);
            Ring(white, halo + Vector3.forward * 0.075f, 2.23f, 0.014f, 0.04f, true);
            Ring(slate, Vector3.up * 5.45f, 5.6f, 0.48f, 0.24f);
            Ring(white, Vector3.up * 5.32f, 5.45f, 0.09f, 0.04f);
            Ring(glow, Vector3.up * 5.42f, 5.34f, 0.04f, 0.03f);

            foreach (var batch in batches)
            {
                var go = new GameObject(batch.Key.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(stage, false);
                var mesh = new Mesh { name = "Lab " + batch.Key.name };
                mesh.CombineMeshes(batch.Value.ToArray());
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = batch.Key;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // The near point lights fall off before reaching the back wall. Use separate
        // lights restricted to the set, so the measured avatar lighting stays unchanged.
        internal static void AddBackdropLights(Transform studio, Transform avatar, LightingPreset preset)
        {
            foreach (var light in studio.GetComponentsInChildren<Light>()) Object.DestroyImmediate(light.gameObject);
            if (!System.Array.Exists(preset.Lights, s => s.Type == LightType.Point)) return;
            int used = 0;
            foreach (var t in avatar.GetComponentsInChildren<Transform>(true)) used |= 1 << t.gameObject.layer;
            int layer = 30;
            while (layer >= 8 && (used & (1 << layer)) != 0) layer--;
            if (layer < 8) return;
            foreach (var renderer in studio.GetComponentsInChildren<MeshRenderer>()) renderer.gameObject.layer = layer;
            foreach (var spec in preset.Lights)
            {
                if (spec.Type != LightType.Point) continue;
                var light = new GameObject("Backdrop", typeof(Light)).GetComponent<Light>();
                light.transform.SetParent(studio, false);
                light.transform.localPosition = new Vector3(Mathf.Sign(spec.Offset.x) * 3, 2.3f, -4.8f);
                light.type = LightType.Point;
                light.cullingMask = 1 << layer;
                light.range = 10;
                light.shadows = LightShadows.None;
            }
        }
    }
}

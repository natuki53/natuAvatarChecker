using System;
using System.Linq;
using UnityEngine;

namespace VrcAvatarChecker
{
    public enum FallbackOutcome
    {
        /// <summary>VRChat 組み込みのシェーダーなので、ブロックされても見た目は変わらない。</summary>
        Unchanged,
        /// <summary>簡易シェーダー（Toon / Unlit など）に置き換わる。</summary>
        Simplified,
        /// <summary>Standard に置き換わる（見た目が大きく変わりやすい）。</summary>
        Standard,
        /// <summary>消える（VRCFallback = Hidden）。</summary>
        Hidden,
    }

    public class FallbackPrediction
    {
        public FallbackOutcome Outcome;
        public string Tag;            // VRCFallback タグの値（なければ空）
        public string Predicted;      // VRChat 上での置き換え先（説明用）
        public string Reason;         // なぜそうなるか
        public string RenderShader;   // 撮影に使う、エディターで手に入る近いシェーダー
        public bool Cutout;
        public bool Transparent;
    }

    /// <summary>
    /// VRChat の Shader Fallback の規則（creators.vrchat.com/avatars/shader-fallback-system）に沿って、
    /// シェーダーがブロックされたときの置き換え先を予測する。
    /// 1. VRCFallback タグがあればそれに従う
    /// 2. タグがなく VRChat に組み込まれたシェーダーなら同じ種類のまま
    /// 3. シェーダー名（大文字小文字を区別）とプロパティから種類を推測
    /// 4. どれにも当たらなければ Standard
    /// </summary>
    public static class FallbackPredictor
    {
        private static readonly string[] BuiltInPrefixes =
        {
            "Standard", "Autodesk Interactive", "Unlit/", "Mobile/", "Legacy Shaders/", "Particles/", "Sprites/",
            "VRChat/", "UI/", "Skybox/", "Toon/Lit", "Nature/", "FX/",
        };

        public static FallbackPrediction Predict(Material m)
        {
            var shaderName = m.shader != null ? m.shader.name : "";
            var tag = m.GetTag("VRCFallback", false, "");
            if (!string.IsNullOrEmpty(tag))
            {
                return FromTag(tag);
            }

            if (BuiltInPrefixes.Any(p => shaderName.StartsWith(p, StringComparison.Ordinal)))
            {
                return new FallbackPrediction
                {
                    Outcome = FallbackOutcome.Unchanged, Tag = "", Predicted = shaderName,
                    Reason = "VRChat に組み込まれたシェーダーのため、ブロックされても同じ見た目です。",
                    RenderShader = shaderName,
                };
            }

            // 旧方式: シェーダー名とプロパティから推測
            bool toon = shaderName.Contains("Toon") || m.HasProperty("_Ramp");
            bool unlit = shaderName.Contains("Unlit");
            bool vertexLit = shaderName.Contains("VertexLit");
            bool outline = shaderName.Contains("Outline");
            bool transparent = shaderName.Contains("Transparent") || shaderName.Contains("Fade") || m.IsKeywordEnabled("_ALPHABLEND_ON");
            bool cutout = shaderName.Contains("Cutout") || m.IsKeywordEnabled("_ALPHATEST_ON");
            bool particle = shaderName.Contains("Particle");
            bool sprite = shaderName.Contains("Sprite");
            bool matcap = shaderName.Contains("MatCap");
            const string nameReason = "VRCFallback タグがないため、シェーダー名「{0}」から推測されます。";

            if (sprite) return Simple("Sprites/Default", "Sprites/Default", string.Format(nameReason, shaderName), transparent: true);
            if (particle) return Simple("Particles", "Legacy Shaders/Particles/Alpha Blended", string.Format(nameReason, shaderName), transparent: true);
            if (toon)
            {
                if (transparent) return Simple("Unlit/Transparent", "Unlit/Transparent", string.Format(nameReason, shaderName), transparent: true);
                if (cutout) return Simple("Toon Cutout", "Unlit/Transparent Cutout", string.Format(nameReason, shaderName), cutout: true);
                return Simple(outline ? "Toon (Outline)" : "Toon", "VRChat/Mobile/Toon Lit", string.Format(nameReason, shaderName));
            }
            if (matcap) return Simple("MatCap", "VRChat/Mobile/MatCap Lit", string.Format(nameReason, shaderName));
            if (unlit)
            {
                if (transparent) return Simple("Unlit/Transparent", "Unlit/Transparent", string.Format(nameReason, shaderName), transparent: true);
                if (cutout) return Simple("Unlit/Transparent Cutout", "Unlit/Transparent Cutout", string.Format(nameReason, shaderName), cutout: true);
                return Simple("Unlit/Texture", "Unlit/Texture", string.Format(nameReason, shaderName));
            }
            if (vertexLit) return Simple("VertexLit", "Legacy Shaders/VertexLit", string.Format(nameReason, shaderName));
            if (transparent) return Simple("Unlit/Transparent", "Unlit/Transparent", string.Format(nameReason, shaderName), transparent: true);

            return new FallbackPrediction
            {
                Outcome = FallbackOutcome.Standard, Tag = "", Predicted = cutout ? "Standard（Cutout）" : "Standard",
                Reason = "VRCFallback タグがなく、シェーダー名からも種類が分からないため Standard になります。",
                RenderShader = "Standard", Cutout = cutout,
            };
        }

        private static FallbackPrediction FromTag(string tag)
        {
            string reason = $"シェーダーの VRCFallback タグ「{tag}」に従います。";
            var lower = tag.ToLowerInvariant();
            if (lower.Contains("hidden"))
            {
                return new FallbackPrediction { Outcome = FallbackOutcome.Hidden, Tag = tag, Predicted = "非表示", Reason = reason };
            }
            if (lower == "toonstandard") return Simple("Toon Standard", "VRChat/Mobile/Toon Standard", reason, tag: tag);
            if (lower == "toonstandardoutline") return Simple("Toon Standard (Outline)", "VRChat/Mobile/Toon Standard (Outline)", reason, tag: tag);

            bool transparent = tag.Contains("Transparent") || tag.Contains("Fade");
            bool cutout = tag.Contains("Cutout");
            if (tag.Contains("MobileToon")) return Simple("Toon（モバイル）", "VRChat/Mobile/Toon Lit", reason, tag: tag);
            if (tag.Contains("Toon"))
            {
                if (transparent) return Simple("Unlit/Transparent", "Unlit/Transparent", reason, transparent: true, tag: tag);
                if (cutout) return Simple("Toon Cutout", "Unlit/Transparent Cutout", reason, cutout: true, tag: tag);
                return Simple(tag.Contains("DoubleSided") ? "Toon（両面）" : "Toon", "VRChat/Mobile/Toon Lit", reason, tag: tag);
            }
            if (tag.Contains("Unlit"))
            {
                if (transparent) return Simple("Unlit/Transparent", "Unlit/Transparent", reason, transparent: true, tag: tag);
                if (cutout) return Simple("Unlit/Transparent Cutout", "Unlit/Transparent Cutout", reason, cutout: true, tag: tag);
                return Simple("Unlit/Texture", "Unlit/Texture", reason, tag: tag);
            }
            if (tag.Contains("VertexLit")) return Simple("VertexLit", "Legacy Shaders/VertexLit", reason, tag: tag);
            if (tag.Contains("Particle")) return Simple("Particles", "Legacy Shaders/Particles/Alpha Blended", reason, transparent: true, tag: tag);
            if (tag.Contains("Sprite")) return Simple("Sprites/Default", "Sprites/Default", reason, transparent: true, tag: tag);
            if (tag.Contains("Matcap") || tag.Contains("MatCap")) return Simple("MatCap", "VRChat/Mobile/MatCap Lit", reason, tag: tag);
            if (transparent) return Simple("Unlit/Transparent", "Unlit/Transparent", reason, transparent: true, tag: tag);
            if (cutout) return Simple("Unlit/Transparent Cutout", "Unlit/Transparent Cutout", reason, cutout: true, tag: tag);

            return new FallbackPrediction
            {
                Outcome = FallbackOutcome.Standard, Tag = tag, Predicted = "Standard",
                Reason = $"VRCFallback タグ「{tag}」は対応する値ではないため Standard になります。",
                RenderShader = "Standard",
            };
        }

        private static FallbackPrediction Simple(string predicted, string renderShader, string reason,
            bool transparent = false, bool cutout = false, string tag = "")
        {
            return new FallbackPrediction
            {
                Outcome = FallbackOutcome.Simplified, Tag = tag, Predicted = predicted, Reason = reason,
                RenderShader = renderShader, Transparent = transparent, Cutout = cutout,
            };
        }

        /// <summary>撮影用に、予測した置き換え先のマテリアルを作る（_MainTex と _Color などを引き継ぐ）。</summary>
        public static Material CreatePreviewMaterial(Material source, FallbackPrediction p)
        {
            var shader = Shader.Find(p.RenderShader) ?? Shader.Find("Standard");
            var m = new Material(shader) { name = source.name + " (Fallback)" };
            CopyTexture(source, m, "_MainTex");
            CopyColor(source, m, "_Color");
            CopyFloat(source, m, "_Cutoff");
            if (shader.name == "Standard") CopyTexture(source, m, "_BumpMap");

            if (shader.name == "Standard")
            {
                m.SetFloat("_Glossiness", source.HasProperty("_Glossiness") ? source.GetFloat("_Glossiness") : 0.5f);
                m.SetFloat("_Metallic", source.HasProperty("_Metallic") ? source.GetFloat("_Metallic") : 0f);
                if (p.Cutout)
                {
                    m.SetFloat("_Mode", 1f);
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.renderQueue = 2450;
                }
            }
            return m;
        }

        /// <summary>シェーダーブロック時に「消える」ことを表す、何も描かないマテリアル。</summary>
        public static Material CreateHiddenMaterial()
        {
            var m = new Material(Shader.Find("Sprites/Default")) { name = "Hidden (Fallback)" };
            m.SetColor("_Color", new Color(0, 0, 0, 0));
            return m;
        }

        private static void CopyTexture(Material from, Material to, string prop)
        {
            if (!from.HasProperty(prop) || !to.HasProperty(prop)) return;
            to.SetTexture(prop, from.GetTexture(prop));
            to.SetTextureScale(prop, from.GetTextureScale(prop));
            to.SetTextureOffset(prop, from.GetTextureOffset(prop));
        }

        private static void CopyColor(Material from, Material to, string prop)
        {
            if (from.HasProperty(prop) && to.HasProperty(prop)) to.SetColor(prop, from.GetColor(prop));
        }

        private static void CopyFloat(Material from, Material to, string prop)
        {
            if (from.HasProperty(prop) && to.HasProperty(prop)) to.SetFloat(prop, from.GetFloat(prop));
        }
    }
}

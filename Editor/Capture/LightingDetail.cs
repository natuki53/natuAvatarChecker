using UnityEngine;

namespace VrcAvatarChecker
{
    // Input is the displayed 8-bit RGB over black. Alpha is reconstructed from the
    // two backgrounds for each light level, so silhouettes don't count as texture.
    internal static class LightingDetail
    {
        internal const byte Opaque = 250;
        internal static bool Highlight(Color32 p) => p.r >= 248 && p.g >= 248 && p.b >= 248;
        internal static bool Shadow(Color32 p) => p.r <= 7 && p.g <= 7 && p.b <= 7;
        internal static readonly Color32 HighlightMark = new Color32(255, 68, 32, 255);
        internal static readonly Color32 ShadowMark = new Color32(0, 202, 255, 255);

        // Sum of per-channel variances, including patterns of equal luminance.
        private struct Patch
        {
            private int r, g, b, squares;

            internal void Add(Color32 p)
            {
                r += p.r;
                g += p.g;
                b += p.b;
                squares += p.r * p.r + p.g * p.g + p.b * p.b;
            }

            internal float Variance(int n) =>
                (squares * n - r * r - g * g - b * b) / (3f * n * n);
        }

        internal static bool Lost(Color32[] current, Color32[] reference, int width, int index, bool highlight)
        {
            var p = current[index];
            var q = reference[index];
            if (p.a < Opaque || q.a < Opaque || !(highlight ? Highlight(p) : Shadow(p))) return false;
            // A white/black material that stays at the same level is not evidence of clipping.
            int change = p.r + p.g + p.b - q.r - q.g - q.b;
            if ((highlight ? change : -change) < 3 * 12) return false;

            int x = index % width, y = index / width;
            int xEnd = Mathf.Min(x + 2, width - 1), yEnd = Mathf.Min(y + 2, current.Length / width - 1);
            Patch here = default, there = default;
            int count = 0;
            for (int row = Mathf.Max(0, y - 2); row <= yEnd; row++)
            for (int col = Mathf.Max(0, x - 2); col <= xEnd; col++)
            {
                int i = row * width + col;
                if (current[i].a < Opaque || reference[i].a < Opaque) continue;
                here.Add(current[i]);
                there.Add(reference[i]);
                count++;
            }
            if (count < 9) return false;
            float detail = there.Variance(count), remaining = here.Variance(count);
            // Require visible reference detail, a nearly flat result and at least
            // two thirds of the local RMS contrast lost in the clipped image.
            return detail >= 5 * 5 && remaining <= 2.5f * 2.5f && remaining * 9 <= detail;
        }
    }
}

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace VrcAvatarChecker
{
    internal static class RankDisplay
    {
        // Same resource names as VRCSdkControlPanelBuilder. Keep SDK art in the installed SDK.
        private static readonly Dictionary<string, Texture> Icons = new Dictionary<string, Texture>();

        internal static Texture Icon(string rank)
        {
            if (string.IsNullOrEmpty(rank)) return null;
            if (Icons.TryGetValue(rank, out var icon)) return icon;
            string name;
            switch (rank)
            {
                case "Excellent": name = "Great"; break;
                case "Good": name = "Good"; break;
                case "Medium": name = "Medium"; break;
                case "Poor": name = "Poor"; break;
                case "Very Poor": name = "Horrible"; break;
                default: return null;
            }
            return Icons[rank] = Resources.Load<Texture>($"PerformanceIcons/Perf_{name}_32");
        }

        internal static void Draw(Rect rect, string rank, int size = 22)
        {
            var icon = Icon(rank);
            if (icon != null)
            {
                GUI.DrawTexture(new Rect(rect.x, rect.center.y - size / 2f, size, size), icon, ScaleMode.ScaleToFit);
                rect.xMin += size + 3;
            }
            GUI.Label(rect, string.IsNullOrEmpty(rank) || rank == "-" ? "未計測" : rank, EditorStyles.boldLabel);
        }
    }
}

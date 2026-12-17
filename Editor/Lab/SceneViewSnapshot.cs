using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VrcAvatarChecker
{
    // SessionState survives the domain reload on entering Play. Store no scene objects.
    [Serializable]
    internal sealed class SceneViewSnapshot
    {
        private const string Key = "VrcAvatarChecker.Lab.SceneViews";

        [Serializable]
        private struct View
        {
            public int id;
            public Vector3 pivot;
            public Quaternion rotation;
            public float size;
            public bool orthographic;
            public bool in2DMode;
        }

        [SerializeField] private View[] views;

        internal static void Save()
        {
            var snapshot = new SceneViewSnapshot
            {
                views = SceneView.sceneViews.OfType<SceneView>().Where(v => v).Select(v => new View
                {
                    id = v.GetInstanceID(),
                    pivot = v.pivot,
                    rotation = v.rotation,
                    size = v.size,
                    orthographic = v.orthographic,
                    in2DMode = v.in2DMode
                }).ToArray()
            };
            SessionState.SetString(Key, JsonUtility.ToJson(snapshot));
        }

        internal static void Restore()
        {
            var json = SessionState.GetString(Key, "");
            if (string.IsNullOrEmpty(json)) return;
            SessionState.EraseString(Key);
            var snapshot = JsonUtility.FromJson<SceneViewSnapshot>(json);
            if (snapshot?.views == null) return;
            foreach (var saved in snapshot.views)
            {
                var view = EditorUtility.InstanceIDToObject(saved.id) as SceneView;
                if (!view) continue;
                if (view.in2DMode != saved.in2DMode) view.in2DMode = saved.in2DMode;
                view.LookAt(saved.pivot, saved.rotation, saved.size, saved.orthographic, true);
                view.Repaint();
            }
        }
    }
}

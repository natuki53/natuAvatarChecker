using System.Collections.Generic;
using UnityEngine;

namespace VrcAvatarChecker
{
    // Coordinates relative to the framing camera, in units of its distance to the target.
    internal sealed class StudioView
    {
        internal enum Drag { None, Pan, Orbit, Look, Zoom, Resize }
        internal Drag Action { get; private set; }
        internal float Zoom { get; private set; } = 1;
        internal Vector3 Pivot { get; private set; }
        internal Quaternion Rotation => Quaternion.Euler(pitch, yaw, 0);
        internal Vector3 Offset => Vector3.forward + Pivot - Rotation * Vector3.forward / Zoom;
        private float pitch, yaw;
        private readonly HashSet<KeyCode> keys = new HashSet<KeyCode>();

        internal void Reset()
        {
            End();
            pitch = yaw = 0;
            Pivot = Vector3.zero;
            Zoom = 1;
        }

        internal void Wheel(float delta) => Zoom = Mathf.Clamp(Zoom * Mathf.Pow(1.04f, -delta), 0.35f, 6);

        internal void Begin(Drag drag)
        {
            keys.Clear();
            Action = drag;
        }

        internal void End() => Begin(Drag.None);

        internal void Move(Vector2 delta, float fieldOfView, float size, bool mirror)
        {
            if (mirror) delta.x = -delta.x;
            switch (Action)
            {
                case Drag.Pan:
                    float scale = 2 * Mathf.Tan(fieldOfView * Mathf.Deg2Rad * 0.5f) / (Mathf.Max(1, size) * Zoom);
                    Pivot += Rotation * new Vector3(-delta.x, delta.y, 0) * scale;
                    break;
                case Drag.Orbit:
                case Drag.Look:
                    var old = Rotation * Vector3.forward;
                    yaw += delta.x * 0.25f;
                    // IMGUI Y increases downward, as does the camera's positive pitch.
                    pitch = Mathf.Clamp(pitch + delta.y * 0.25f, -89.9f, 89.9f);
                    if (Action == Drag.Look) Pivot += (Rotation * Vector3.forward - old) / Zoom;
                    break;
                case Drag.Zoom:
                    Wheel(-(delta.y + delta.x) * 0.12f);
                    break;
            }
        }

        internal bool Key(KeyCode code, bool down)
        {
            if (Action != Drag.Look) return false;
            switch (code)
            {
                case KeyCode.W: case KeyCode.A: case KeyCode.S: case KeyCode.D:
                case KeyCode.Q: case KeyCode.E: case KeyCode.LeftShift: case KeyCode.RightShift:
                    if (down) keys.Add(code);
                    else keys.Remove(code);
                    return true;
                default: return false;
            }
        }

        internal void Fly(float elapsed)
        {
            if (keys.Count == 0) return;
            int Held(KeyCode k) => keys.Contains(k) ? 1 : 0;
            var direction = Rotation * new Vector3(Held(KeyCode.D) - Held(KeyCode.A), 0, Held(KeyCode.W) - Held(KeyCode.S))
                + Vector3.up * (Held(KeyCode.E) - Held(KeyCode.Q));
            float speed = Held(KeyCode.LeftShift) + Held(KeyCode.RightShift) > 0 ? 2.5f : 0.65f;
            Pivot += direction.normalized * (Mathf.Clamp(elapsed, 0, 0.1f) * speed);
        }
    }
}

using UnityEngine;

namespace VrcAvatarChecker
{
    // The stage floor is flat. Velocities are in metres per second, in avatar space.
    internal sealed class LabMotion
    {
        internal const float Radius = 6f;
        // Player Forces defaults. VRCWorld enables jumping with an impulse of 3.
        private const float Walk = 2, Run = 4, Strafe = 2, JumpImpulse = 3, Gravity = 9.81f;
        internal Vector3 Velocity { get; private set; }
        internal float AngularY { get; private set; }
        internal float Upright { get; private set; } = 1;
        internal bool Grounded => height <= 0 && verticalSpeed <= 0;
        internal bool Running => Grounded && Velocity.magnitude > Walk + 0.01f;
        internal bool Moving => !Grounded || Velocity.sqrMagnitude > 0 || AngularY != 0;
        private float height, verticalSpeed;
        private Vector2 speed;

        internal void TogglePose(float target)
        {
            if (Grounded) Upright = Upright == target ? 1 : target;
        }

        internal void Jump()
        {
            if (!Grounded) return;
            Upright = 1;
            verticalSpeed = JumpImpulse;
        }

        internal Vector3 Advance(Vector3 position, float yaw, Vector2 input, bool run, float turn, float dt)
        {
            if (dt <= 0) return position;
            var axes = Vector2.ClampMagnitude(input, 1);
            var target = Upright < 0.7f ? axes * (Upright < 0.4f ? 1 : 1.25f)
                : new Vector2(axes.x * Strafe, axes.y * (run ? Run : Walk));
            speed = Vector2.MoveTowards(speed, target, dt * 14);
            AngularY = turn * 100;
            var frame = Quaternion.Euler(0, yaw, 0);
            var planar = frame * new Vector3(speed.x, 0, speed.y);
            var next = Vector3.ClampMagnitude(new Vector3(position.x, 0, position.z) + planar * dt, Radius);
            if (!Grounded)
            {
                height += (verticalSpeed - Gravity * dt * 0.5f) * dt;
                verticalSpeed -= Gravity * dt;
                if (height <= 0) height = verticalSpeed = 0;
            }
            next.y = height;
            var local = Quaternion.Inverse(frame) * (next - position) / dt;
            Velocity = new Vector3(local.x, verticalSpeed, local.z);
            if (Velocity.sqrMagnitude < 0.000001f) Velocity = Vector3.zero;
            return next;
        }

        internal void Reset()
        {
            speed = Vector2.zero;
            Velocity = Vector3.zero;
            height = verticalSpeed = AngularY = 0;
            Upright = 1;
        }
    }
}

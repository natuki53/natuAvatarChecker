using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace VrcAvatarChecker
{
    // Gesture Manager owns the PlayableGraph. Writing to Animator directly bypasses its layers.
    // Bind only for a Lab session, without an assembly dependency on the optional package.
    internal sealed class GestureLocomotion : ILabDriver
    {
        private readonly Component manager;
        private readonly FieldInfo moduleField;
        private readonly GameObject avatar;
        private object module;
        private FieldInfo disabled;
        private Action<float> x, y, z, turn, upright, grounded;
        private bool failed;
        public BaseMotionInfo BaseMotion { get; private set; }
        internal object Module => Ready ? module : null;

        // Connect even when the Inspector is locked or hidden. Older versions can still
        // initialize via their custom Inspector if these entry points aren't present.
        internal static bool Connect(GameObject host, GameObject copy)
        {
            var component = host ? host.GetComponent("GestureManager") : null;
            if (!component || !copy) return false;
            try
            {
                var type = component.GetType();
                if (type.GetField("Module")?.GetValue(component) != null) return true;
                const string helper = "BlackStartX.GestureManager.Editor.Modules.ModuleHelper";
                var api = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(helper)).FirstOrDefault(t => t != null);
                var create = api?.GetMethod("GetModuleFor", new[] { typeof(VRC.SDKBase.VRC_AvatarDescriptor) });
                var attach = type.GetMethod("SetModule");
                if (create == null || attach == null) return false;
                var avatar = copy.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
                var instance = create.Invoke(null, new object[] { avatar });
                if (instance == null) return false;
                attach.Invoke(component, new[] { instance });
                return type.GetField("Module")?.GetValue(component) != null;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[natuAvatarChecker] Gesture Manager: " + e.GetBaseException().Message);
                return false;
            }
        }

        internal GestureLocomotion(Component manager, GameObject avatar)
        {
            this.manager = manager;
            this.avatar = avatar;
            moduleField = manager.GetType().GetField("Module");
        }

        public bool Ready
        {
            get
            {
                if (!manager || !avatar || failed) return false;
                var current = moduleField?.GetValue(manager);
                if (current == null) return false;
                if (current == module) return true;
                try
                {
                    var type = current.GetType();
                    if ((GameObject)type.GetField("Avatar")?.GetValue(current) != avatar) return false;
                    var get = type.GetMethod("GetParam", new[] { typeof(string) });
                    Action<float> Bind(string name)
                    {
                        var param = get?.Invoke(current, new object[] { name });
                        var set = param?.GetType().GetMethod("Set", new[] { type, typeof(float), typeof(object) });
                        if (set == null) throw new MissingMemberException("Gesture Manager: " + name);
                        var args = new object[] { current, null, null };
                        float previous = float.NaN;
                        return value =>
                        {
                            if (Mathf.Abs(value - previous) < 0.0001f) return;
                            args[1] = value;
                            set.Invoke(param, args);
                            previous = value;
                        };
                    }
                    x = Bind("VelocityX");
                    y = Bind("VelocityY");
                    z = Bind("VelocityZ");
                    turn = Bind("AngularY");
                    upright = Bind("Upright");
                    grounded = Bind("Grounded");
                    disabled = type.GetField("LocomotionDisabled", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    module = current;
                    BaseMotion = BaseMotionInfo.FromManager(current);
                    return true;
                }
                catch (Exception e)
                {
                    Fail(e);
                    return false;
                }
            }
        }

        public bool Locked => disabled?.GetValue(module) is true;

        // Gesture Manager owns and destroys its own graph.
        public void Dispose() { }

        public void Send(LabMotion motion)
        {
            if (!Ready) return;
            try
            {
                var v = motion.Velocity;
                // ModuleVrc3 computes VelocityMagnitude from these three parameters.
                x(v.x);
                y(v.y);
                z(v.z);
                turn(motion.AngularY);
                upright(motion.Upright);
                grounded(motion.Grounded ? 1 : 0);
            }
            catch (Exception e) { Fail(e); }
        }

        private void Fail(Exception e)
        {
            failed = true;
            Debug.LogWarning("[natuAvatarChecker] Gesture Manager の移動連携を停止しました。 " + e.GetBaseException().Message);
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Gatsby
{
    public static class Clock
    {
        public const int None = 0, Frame = 1, Tick = 2, Mixed = 3;
        public static int Phase;
        private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static readonly Assembly Game = typeof(Level).Assembly;
        private static readonly Dictionary<Type, int> types = new Dictionary<Type, int>(), iters = new Dictionary<Type, int>();
        private static readonly Dictionary<int, int> cols = new Dictionary<int, int>();
        private static readonly float[] tmp = new float[Sim.N];
        private static readonly List<MonoBehaviour> comps = new List<MonoBehaviour>();

        private static int F => Math.Max(1, Session.SampleEvery);

        public static void Reset() => cols.Clear();

        public static void Step(Box e)
        {
            if (F <= 1 || Session.Off("framestep")) return;
            Step(e.px);
            Step(e.py);
            Step(e.pw);
            Step(e.ph);
        }

        private static void Step(float[] a)
        {
            Array.Copy(a, tmp, Sim.N);
            for (int i = 0; i < Sim.N; i++) a[i] = tmp[Math.Min(Sim.N - 1, F * ((i + Phase) / F))];
        }

        public static int Of(Co c)
        {
            object cur = c.L<object>("$current");
            if (cur is WaitForFixedUpdate) return Tick;
            if (cur == null && c.pc > 0) return Frame;
            return Iter(c.it.GetType());
        }

        public static int Of(Box e)
        {
            if (e.col == null) return None;
            int id = e.col.GetInstanceID();
            if (cols.TryGetValue(id, out int k)) return k;
            k = None;
            for (Transform t = e.col.transform; t != null && k == None; t = t.parent)
            {
                t.GetComponents(comps);
                foreach (MonoBehaviour m in comps)
                    if (m != null) k |= Of(m.GetType());
            }
            cols[id] = k;
            return k;
        }

        public static bool Animated(Box e) => e.animator != null && e.animator.updateMode == AnimatorUpdateMode.Normal && Of(e) <= Frame;

        public static int Of(Type t)
        {
            if (types.TryGetValue(t, out int k)) return k;
            k = None;
            try
            {
                for (Type b = t; b != null && b.Assembly == Game; b = b.BaseType)
                {
                    foreach (MethodInfo m in b.GetMethods(Declared))
                        if ((m.Name == "Update" || m.Name == "LateUpdate" || m.Name == "FixedUpdate") && Writes(m, t, 0)) k |= m.Name == "FixedUpdate" ? Tick : Frame;
                    foreach (Type n in b.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
                    {
                        MethodInfo mn = typeof(IEnumerator).IsAssignableFrom(n) ? n.GetMethod("MoveNext", Declared) : null;
                        if (mn != null && Writes(mn, t, 0)) k |= Iter(n);
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("clock " + t.Name + ": " + ex.Message);
                k = Mixed;
            }
            types[t] = k;
            return k;
        }

        private static int Iter(Type n)
        {
            if (iters.TryGetValue(n, out int k)) return k;
            bool fixedWait = false, nullWait = false;
            OpCode last = OpCodes.Nop;
            MethodInfo mn = n.GetMethod("MoveNext", Declared);
            if (mn != null)
                foreach (var op in PatchProcessor.ReadMethodBody(mn))
                {
                    if (op.Key == OpCodes.Newobj && op.Value is ConstructorInfo ci && ci.DeclaringType == typeof(WaitForFixedUpdate)) fixedWait = true;
                    if (op.Key == OpCodes.Stfld && op.Value is FieldInfo f && f.Name == "$current" && last == OpCodes.Ldnull) nullWait = true;
                    last = op.Key;
                }
            k = fixedWait ? nullWait ? Mixed : Tick : Frame;
            iters[n] = k;
            return k;
        }

        private static bool Writes(MethodBase m, Type self, int depth)
        {
            foreach (var op in PatchProcessor.ReadMethodBody(m))
            {
                if (!(op.Value is MethodInfo mi) || op.Key != OpCodes.Call && op.Key != OpCodes.Callvirt) continue;
                Type d = mi.DeclaringType;
                string n = mi.Name;
                if (d == typeof(Transform) && (n.StartsWith("set_") && n != "set_parent" && n != "set_localScale" || n == "Translate" || n == "Rotate" || n == "SetPositionAndRotation")) return true;
                if (d == typeof(Rigidbody2D) && (n == "MovePosition" || n == "MoveRotation" || n == "set_position" || n == "set_rotation")) return true;
                if (d != null && d.Name == "TransformExtensions" && (n.StartsWith("Add") || n.StartsWith("Set") || n.StartsWith("Move")) && !n.EndsWith("Scale")) return true;
                if (depth >= 2 || d == null || d.Assembly != Game || mi.IsStatic || !d.IsAssignableFrom(self)) continue;
                MethodInfo o = Resolve(self, mi);
                if (o != null && o != m && !o.IsAbstract && Writes(o, self, depth + 1)) return true;
            }
            return false;
        }

        private static MethodInfo Resolve(Type self, MethodInfo mi)
        {
            if (!mi.IsVirtual) return mi;
            Type[] ps = Array.ConvertAll(mi.GetParameters(), p => p.ParameterType);
            for (Type b = self; b != null && b != mi.DeclaringType; b = b.BaseType)
            {
                MethodInfo o = b.GetMethod(mi.Name, Declared, null, ps, null);
                if (o != null) return o;
            }
            return mi;
        }
    }
}

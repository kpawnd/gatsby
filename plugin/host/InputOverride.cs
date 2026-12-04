using System;
using System.Reflection;
using HarmonyLib;
using Rewired;
using UnityEngine;

namespace Gatsby
{
    public static class InputOverride
    {
        private const int N = 32;

        public static bool Active;
        public static Player Target;
        public static int CompletedSteps;
        public static bool HooksOk { get; private set; }

        private static readonly bool[] held = new bool[N];
        private static readonly float[] pressTime = new float[N];
        private static readonly int[] pressStep = Never(), pressFrame = Never(), releaseStep = Never(), releaseFrame = Never();
        private static float axisX, axisY;

        private static int[] Never()
        {
            var a = new int[N];
            for (int i = 0; i < N; i++) a[i] = int.MinValue;
            return a;
        }

        public static void Install(Harmony harmony)
        {
            Type[] one = { typeof(int) };
            HooksOk = Patch(harmony, "GetButton", one, nameof(GetButtonPrefix))
                    & Patch(harmony, "GetButtonDown", one, nameof(GetButtonDownPrefix))
                    & Patch(harmony, "GetButtonUp", one, nameof(GetButtonUpPrefix))
                    & Patch(harmony, "GetButtonTimePressed", one, nameof(GetButtonTimePressedPrefix))
                    & Patch(harmony, "GetAxis", one, nameof(GetAxisPrefix))
                    & Patch(harmony, "GetAxisRaw", one, nameof(GetAxisPrefix));
            Patch(harmony, "GetAnyButtonDown", Type.EmptyTypes, nameof(GetAnyButtonDownPrefix));
            Patch(harmony, "GetAnyButton", Type.EmptyTypes, nameof(GetAnyButtonPrefix));
            if (!HooksOk) Plugin.Log.LogError("Some Rewired input hooks failed; the AI may not be able to control the player.");
        }

        private static bool Patch(Harmony harmony, string method, Type[] args, string prefix)
        {
            try
            {
                MethodInfo target = AccessTools.Method(typeof(Player), method, args);
                if (target != null)
                {
                    harmony.Patch(target, new HarmonyMethod(typeof(InputOverride), prefix));
                    return true;
                }
                Plugin.Log.LogWarning("Rewired.Player." + method + " not found.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Failed to hook Rewired.Player." + method + ": " + e);
            }
            return false;
        }

        public static void Apply(int h, int v, bool jump, bool dash, bool shoot, bool lck, bool ex, bool swap)
        {
            SetAxis(h, v);
            Set(CupheadButton.Jump, jump);
            Set(CupheadButton.Dash, dash);
            Set(CupheadButton.Shoot, shoot);
            Set(CupheadButton.Lock, lck);
            Set(CupheadButton.Super, ex);
            Set(CupheadButton.SwitchWeapon, swap);
        }

        public static void Neutral()
        {
            SetAxis(0, 0);
            for (int i = 0; i < N; i++) Set(i, false);
        }

        private static void SetAxis(int h, int v)
        {
            axisX = Mathf.Clamp(h, -1, 1);
            axisY = Mathf.Clamp(v, -1, 1);
        }

        private static void Set(CupheadButton b, bool v) => Set((int)b, v);

        private static void Set(int id, bool down)
        {
            if (id < 0 || id >= N) return;
            if (down && !held[id])
            {
                pressStep[id] = CompletedSteps;
                pressFrame[id] = Time.frameCount;
                pressTime[id] = Time.time;
            }
            else if (!down && held[id])
            {
                releaseStep[id] = CompletedSteps;
                releaseFrame[id] = Time.frameCount;
            }
            held[id] = down;
        }

        private static bool Edge(int step, int frame) => Time.inFixedTimeStep ? step == CompletedSteps : frame == Time.frameCount;
        private static bool Held(int id) => id >= 0 && id < N && held[id];
        private static bool Pressed(int id) => Held(id) && Edge(pressStep[id], pressFrame[id]);
        private static bool Released(int id) => id >= 0 && id < N && !held[id] && Edge(releaseStep[id], releaseFrame[id]);

        private static bool Any(bool pressed)
        {
            for (int i = 0; i < N; i++) if (pressed ? Pressed(i) : held[i]) return true;
            return false;
        }

        private static bool Mine(Player p) => Active && Target != null && ReferenceEquals(p, Target);

        private static bool GetButtonPrefix(Player __instance, int actionId, ref bool __result)
        {
            if (!Mine(__instance)) return true;
            __result = Held(actionId);
            return false;
        }

        private static bool GetButtonDownPrefix(Player __instance, int actionId, ref bool __result)
        {
            if (!Mine(__instance)) return true;
            __result = Pressed(actionId);
            return false;
        }

        private static bool GetButtonUpPrefix(Player __instance, int actionId, ref bool __result)
        {
            if (!Mine(__instance)) return true;
            __result = Released(actionId);
            return false;
        }

        private static bool GetAnyButtonDownPrefix(Player __instance, ref bool __result)
        {
            if (!Mine(__instance)) return true;
            __result = Any(true);
            return false;
        }

        private static bool GetAnyButtonPrefix(Player __instance, ref bool __result)
        {
            if (!Mine(__instance)) return true;
            __result = Any(false);
            return false;
        }

        private static bool GetButtonTimePressedPrefix(Player __instance, int actionId, ref float __result)
        {
            if (!Mine(__instance)) return true;
            __result = Held(actionId) ? Mathf.Max(0f, Time.time - pressTime[actionId]) : 0f;
            return false;
        }

        private static bool GetAxisPrefix(Player __instance, int actionId, ref float __result)
        {
            if (!Mine(__instance)) return true;
            __result = actionId == (int)CupheadButton.MoveHorizontal ? axisX : actionId == (int)CupheadButton.MoveVertical ? axisY : 0f;
            return false;
        }
    }
}

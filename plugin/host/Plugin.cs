using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace Gatsby
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "local.gatsby";
        public const string Name = "Gatsby";
        public const string Version = "0.2.0";

        public static ManualLogSource Log;
        public static ConfigEntry<int> Port;
        public static ConfigEntry<KeyCode> ReleaseKey;
        public static string Folder;

        private static readonly MethodInfo healthSetter = AccessTools.PropertySetter(typeof(PlayerStatsManager), "Health");
        private Harmony harmony;

        private void Awake()
        {
            Log = Logger;
            Folder = System.IO.Path.GetDirectoryName(Info.Location);
            Port = Config.Bind("Connection", "Port", 48555, "TCP port (127.0.0.1 only) for commands.");
            ReleaseKey = Config.Bind("Display", "ReleaseKey", KeyCode.F10, "Press to stop the AI and give control back.");
            harmony = new Harmony(Guid);
            InputOverride.Install(harmony);
            Hook("OnParry", null, nameof(OnParryPostfix));
            Hook("OnDamageTaken", nameof(DamageTakenPrefix), null);
            Hook("TakeDamage", nameof(TakeDamagePrefix), nameof(TakeDamagePostfix));
            gameObject.AddComponent<Host>();
            Log.LogInfo(Name + " " + Version + " loaded.");
        }

        private void Hook(string method, string prefix, string postfix)
        {
            try
            {
                MethodInfo target = AccessTools.Method(typeof(PlayerStatsManager), method);
                if (target == null) Log.LogWarning("PlayerStatsManager." + method + " not found.");
                else harmony.Patch(target, Of(prefix), Of(postfix));
            }
            catch (Exception e)
            {
                Log.LogError("Hook " + method + " failed: " + e);
            }
        }

        private static HarmonyMethod Of(string name) => name == null ? null : new HarmonyMethod(typeof(Plugin), name);

        private static void OnParryPostfix() => Host.ParryCount++;

        private static void DamageTakenPrefix(DamageDealer.DamageInfo info)
        {
            try
            {
                Host.OnHit?.Invoke(info != null ? info.origin : Vector2.zero, info != null ? info.damageSource.ToString() : "");
            }
            catch (Exception e)
            {
                Log.LogWarning("hit hook: " + e.Message);
            }
        }

        private static void TakeDamagePrefix(PlayerStatsManager __instance, out int __state)
        {
            if (Host.Practice && __instance.Health <= 1 && healthSetter != null)
                healthSetter.Invoke(__instance, new object[] { 2 });
            __state = __instance.Health;
        }

        private static void TakeDamagePostfix(PlayerStatsManager __instance, int __state)
        {
            if (__instance.Health < __state) Host.PlayerHits++;
        }
    }
}

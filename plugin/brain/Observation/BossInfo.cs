using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;

namespace Gatsby
{
    public static class BossInfo
    {
        private sealed class Accessors
        {
            public FieldInfo Properties, TotalHealth, States, StateIndex, StateName, HealthTrigger;
            public PropertyInfo CurrentHealth, CurrentState, CurrentPattern, PeekNextPattern;
            public MethodInfo DealDamage;
        }

        private static Type cachedType;
        private static Accessors cached;

        private static Accessors Get(Level level)
        {
            Type t = level.GetType();
            if (t == cachedType) return cached;
            cachedType = t;
            cached = null;
            FieldInfo props = AccessTools.Field(t, "properties");
            if (props == null) return null;
            Type pt = props.FieldType;
            var a = new Accessors
            {
                Properties = props,
                CurrentHealth = AccessTools.Property(pt, "CurrentHealth"),
                TotalHealth = AccessTools.Field(pt, "TotalHealth"),
                States = AccessTools.Field(pt, "states"),
                StateIndex = AccessTools.Field(pt, "stateIndex"),
                DealDamage = AccessTools.Method(pt, "DealDamage", new[] { typeof(float) }),
                CurrentState = AccessTools.Property(pt, "CurrentState"),
            };
            if (a.CurrentHealth == null || a.TotalHealth == null || a.DealDamage == null) return null;
            if (a.CurrentState != null)
            {
                Type st = a.CurrentState.PropertyType;
                a.StateName = AccessTools.Field(st, "stateName");
                a.HealthTrigger = AccessTools.Field(st, "healthTrigger");
                a.CurrentPattern = AccessTools.Property(st, "CurrentPattern");
                a.PeekNextPattern = AccessTools.Property(st, "PeekNextPattern");
            }
            return cached = a;
        }

        private static object Props(Level level, out Accessors a)
        {
            a = level == null ? null : Get(level);
            return a == null ? null : a.Properties.GetValue(level);
        }

        private static float Hp(Accessors a, object props) => (float)a.CurrentHealth.GetValue(props, null);
        private static float Total(Accessors a, object props) => (float)a.TotalHealth.GetValue(props);
        private static float Chunk(float total) => Math.Max(total / 500f, 0.5f);
        private static float Floor(float total) => Math.Max(total * 0.02f, 1f);
        private static void Hit(Accessors a, object props, float d) => a.DealDamage.Invoke(props, new object[] { d });

        private static string StateName(Accessors a, object props)
        {
            object st = a.CurrentState.GetValue(props, null);
            return st == null ? "" : Convert.ToString(a.StateName.GetValue(st));
        }

        public static void Read(Level level, BossState into)
        {
            into.known = false;
            into.hp = into.hp_max = into.next_trigger = 0f;
            into.phase = 0;
            into.phase_count = 1;
            into.phase_name = "";
            into.pattern = into.next_pattern = -1;
            if (level == null) return;
            try
            {
                object props = Props(level, out Accessors a);
                if (props != null)
                {
                    into.hp = Hp(a, props);
                    into.hp_max = Total(a, props);
                    into.known = into.hp_max > 0;
                }
                if (level.timeline != null && level.timeline.health > 0)
                {
                    into.hp_max = level.timeline.health;
                    into.hp = Math.Max(0f, level.timeline.health - level.timeline.damage);
                    into.known = true;
                }
                if (props == null) return;
                var states = a.States != null ? a.States.GetValue(props) as IList : null;
                if (states != null) into.phase_count = Math.Max(1, states.Count);
                if (a.StateIndex != null) into.phase = (int)a.StateIndex.GetValue(props);
                if (states != null && into.phase + 1 < states.Count && a.HealthTrigger != null)
                    into.next_trigger = (float)a.HealthTrigger.GetValue(states[into.phase + 1]);
                object st = a.CurrentState != null && a.StateName != null ? a.CurrentState.GetValue(props, null) : null;
                if (st == null) return;
                into.phase_name = Convert.ToString(a.StateName.GetValue(st));
                try
                {
                    if (a.CurrentPattern != null) into.pattern = Convert.ToInt32(a.CurrentPattern.GetValue(st, null));
                    if (a.PeekNextPattern != null) into.next_pattern = Convert.ToInt32(a.PeekNextPattern.GetValue(st, null));
                }
                catch (Exception)
                {
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("BossInfo.Read failed: " + e.Message);
            }
        }

        public static float ReduceToFraction(Level level, float fraction)
        {
            object props = Props(level, out Accessors a);
            if (props == null) return 0f;
            float total = Total(a, props), target = Math.Max(total * fraction, Floor(total)), chunk = Chunk(total), dealt = 0f;
            for (float hp; (hp = Hp(a, props)) > target;)
            {
                float d = Math.Min(chunk, hp - target);
                Hit(a, props, d);
                dealt += d;
            }
            return dealt;
        }

        public static float SkipPhases(Level level, int count)
        {
            object props = Props(level, out Accessors a);
            if (props == null || count <= 0 || a.CurrentState == null || a.StateName == null) return 0f;
            float total = Total(a, props), floor = Floor(total), chunk = Chunk(total), dealt = 0f;
            for (int i = 0; i < count; i++)
            {
                string start = StateName(a, props), now;
                do
                {
                    if (Hp(a, props) - chunk <= floor) return dealt;
                    Hit(a, props, chunk);
                    dealt += chunk;
                    now = StateName(a, props);
                } while (now == "Generic" || now == start);
            }
            return dealt;
        }
    }
}

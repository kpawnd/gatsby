using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Gatsby
{
    public delegate bool RootModel(Co c, World w);

    public sealed class Co
    {
        public object it;
        public Component owner;
        public string name;
        public RootModel model;
        public int pc = -2, last, waitPc = -9;
        public float t0, pcSince;
        public bool on, done, keep, armed;
        public object wait;
        public Transform root;
        public Animator anim;
        public int animHash;
        public bool Fresh => Time.frameCount - last <= 2;
        public float WaitLeft
        {
            get
            {
                if (pc != waitPc) return -1f;
                if (wait != null) return Math.Max(0f, Intent.Local<float>(wait, "time") - Intent.Local<float>(wait, "t"));
                if (anim == null || !anim.isActiveAndEnabled) return -1f;
                AnimatorStateInfo s = anim.GetCurrentAnimatorStateInfo(0);
                return s.fullPathHash != animHash || s.loop ? -1f : Math.Max(0f, (1f - s.normalizedTime) * s.length / Math.Max(0.01f, anim.speed));
            }
        }
        public readonly float[] x = new float[Sim.N], y = new float[Sim.N];
        public T L<T>(string local) => Intent.Local<T>(it, local);
    }

    public static class Intent
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        private sealed class Entry
        {
            public Type owner;
            public string method;
            public RootModel model;
            public bool keep;
        }

        private static readonly Entry[] Table =
        {
            new Entry { owner = typeof(SallyStagePlayLevelSally), method = "diveKick_cr", model = Moves.SallyDive },
            new Entry { owner = typeof(SallyStagePlayLevelSally), method = "jump_cr", model = Moves.SallyRise },
            new Entry { owner = typeof(SallyStagePlayLevelSally), method = "jumpRoll_cr", model = Moves.SallyRoll },
            new Entry { owner = typeof(SallyStagePlayLevelSally), method = "fall_cr", model = Moves.SallyFall },
            new Entry { owner = typeof(SallyStagePlayLevelSally), method = "slide_cr", model = Moves.SallySlide },
            new Entry { owner = typeof(SallyStagePlayLevelSally), method = "move_position_cr", model = Moves.SallyDrop },
            new Entry { owner = typeof(ClownLevelClown), method = "bumper_car_cr", model = Moves.Bumper },
            new Entry { owner = typeof(ClownLevelClown), method = "dash_timer_cr" },
            new Entry { owner = typeof(ClownLevelCoaster), method = "move_coaster_front_cr", model = Moves.Coaster },
            new Entry { owner = typeof(ClownLevelDogBalloon), method = "move_cr", model = Moves.DogBalloon },
            new Entry { owner = typeof(ClownLevelDucks), method = "move_cr", model = Moves.ClownDuck },
            new Entry { owner = typeof(DicePalaceChipsLevelChips), method = "chipAttack_cr" },
            new Entry { owner = typeof(DicePalaceChipsLevelChips), method = "moveChip_cr", model = Moves.DiceChip },
            new Entry { owner = typeof(DicePalaceCigarLevelCigar), method = "finish_teleport_cr" },
            new Entry { owner = typeof(DicePalaceRouletteLevelRoulette), method = "twirl_cr", model = Moves.Roulette },
            new Entry { owner = typeof(DragonLevelFireMarcher), method = "jump_cr", model = Moves.FireMarcher },
            new Entry { owner = typeof(DragonLevelMeteor), method = "moveY_cr", model = Moves.DragonMeteor },
            new Entry { owner = typeof(DragonLevelTail), method = "go_cr", model = Moves.DragonTail },
            new Entry { owner = typeof(MouseLevelSawBlade), method = "attack_cr", model = Moves.SawBlade },
            new Entry { owner = typeof(MouseLevelCanMouse), method = "tween_cr", model = Moves.MouseTween },
            new Entry { owner = typeof(MouseLevelCanMouse), method = "dash_cr", model = Moves.MouseCanDash },
            new Entry { owner = typeof(MouseLevelBrokenCanMouse), method = "main_cr" },
            new Entry { owner = typeof(MouseLevelBrokenCanMouse), method = "tween_cr", model = Moves.MouseTween },
            new Entry { owner = typeof(FrogsLevelTigerBullet), method = "bullet_cr", model = Moves.TigerBall },
            new Entry { owner = typeof(RobotLevelRobotHead), method = "warningLaser_cr" },
            new Entry { owner = typeof(RobotLevelHelihead), method = "horizontalMovement_cr" },
            new Entry { owner = typeof(PirateLevelBoatProjectile), method = "bullet_cr" },
            new Entry { owner = typeof(FlowerLevelFlower), method = "laserCharge_cr" },
            new Entry { owner = typeof(FlowerLevelFlower), method = "onLaser_cr" },
            new Entry { owner = typeof(RobotLevelHatchShotbot), method = "rotate_cr", model = Moves.Shotbot },
            new Entry { owner = typeof(RobotLevelHatchShotbot), method = "tweenRotation_cr" },
            new Entry { owner = typeof(RobotLevelHatchShotbot), method = "intro_cr" },
            new Entry { owner = typeof(SlimeLevelSlime), method = "jump_cr", model = Moves.Goopy },
            new Entry { owner = typeof(FlyingBlimpLevelBlimpLady), method = "move_cr", model = Moves.HildaLoop },
            new Entry { owner = typeof(FlyingBlimpLevelBlimpLady), method = "dash_cr", model = Moves.HildaDash },
            new Entry { owner = typeof(FlyingBlimpLevelBlimpLady), method = "taurus_cr" },
            new Entry { owner = typeof(FlyingGenieLevelObelisk), method = "shoot_cr" },
            new Entry { owner = typeof(FlyingBirdLevelSmallBird), method = "shooting_cr" },
            new Entry { owner = typeof(DevilLevelSittingDevil), method = "clap_cr" },
            new Entry { owner = typeof(DevilLevelSittingDevil), method = "spider_cr" },
            new Entry { owner = typeof(DevilLevelSpiderHead), method = "attack_cr", model = Moves.SpiderDrop },
            new Entry { owner = typeof(DevilLevelDemon), method = "demonMovement_cr" },
            new Entry { owner = typeof(DevilLevelPitchforkWheelProjectile), method = "main_cr" },
            new Entry { owner = typeof(DevilLevelPitchforkBouncingProjectile), method = "main_cr" },
            new Entry { owner = typeof(DevilLevelDevilArm), method = "attack_cr", model = Moves.DevilArm, keep = true },
            new Entry { owner = typeof(DevilLevelDevilArm), method = "move_away_cr", model = Moves.DevilArmBack },
            new Entry { owner = typeof(TrainLevelSkeleton), method = "loop_cr" },
            new Entry { owner = typeof(HomingProjectile), method = "move_cr" },
            new Entry { owner = typeof(FrogsLevelShort), method = "clap_cr" },
            new Entry { owner = typeof(FrogsLevelShort), method = "rage_cr" },
            new Entry { owner = typeof(FrogsLevelShort), method = "roll_cr", model = Moves.RibbyRoll },
            new Entry { owner = typeof(FrogsLevelShort), method = "morphRoll_cr", model = Moves.MorphRoll },
            new Entry { owner = typeof(SaltbakerLevelLime), method = "move_cr", model = Moves.Lime },
            new Entry { owner = typeof(SaltbakerLevelSaltbaker), method = "limes_cr" },
            new Entry { owner = typeof(ChessQueenLevelLightning), method = "move_cr", model = Moves.QueenLightning },
            new Entry { owner = typeof(AirplaneLevelLeader), method = "fire_lasers_cr" },
        };

        private static readonly Dictionary<Type, Entry> types = new Dictionary<Type, Entry>();
        private static readonly Dictionary<object, Co> live = new Dictionary<object, Co>();
        private static readonly Dictionary<string, FieldInfo> locals = new Dictionary<string, FieldInfo>();
        private static readonly Dictionary<string, MemberInfo> members = new Dictionary<string, MemberInfo>();
        private static readonly Dictionary<Transform, Co> roots = new Dictionary<Transform, Co>();
        private static readonly HashSet<string> warned = new HashSet<string>();
        private static readonly List<object> dead = new List<object>();
        private static Co cur;

        public static int Install(Harmony h)
        {
            var pre = new HarmonyMethod(typeof(Intent), nameof(Enter));
            var post = new HarmonyMethod(typeof(Intent), nameof(Seen));
            int n = 0;
            Wrap(h, typeof(CupheadTime), "waitForSeconds_cr", nameof(WaitStart));
            Wrap(h, typeof(AnimatorExtensions), "waitForNamedAnimEnd_cr", nameof(AnimStart));
            foreach (Entry e in Table)
                foreach (Type t in e.owner.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
                {
                    MethodInfo mn = t.Name.StartsWith("<" + e.method + ">") ? AccessTools.Method(t, "MoveNext") : null;
                    if (mn == null) continue;
                    h.Patch(mn, pre, post);
                    types[t] = e;
                    n++;
                }
            return n;
        }

        private static void Wrap(Harmony h, Type owner, string method, string hook)
        {
            foreach (Type t in owner.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
                if (t.Name.StartsWith("<" + method + ">")) h.Patch(AccessTools.Method(t, "MoveNext"), new HarmonyMethod(typeof(Intent), hook));
        }

        private static float Now => Level.Current != null ? Level.Current.LevelTime : 0f;

        private static void Enter(object __instance, out Co __state)
        {
            __state = cur;
            if (!live.TryGetValue(__instance, out Co c))
            {
                if (!types.TryGetValue(__instance.GetType(), out Entry e)) return;
                live[__instance] = c = new Co { it = __instance, owner = Local<Component>(__instance, "$this"), name = e.method, model = e.model, keep = e.keep, t0 = Now };
            }
            cur = c;
        }

        private static void WaitStart(object __instance)
        {
            if (cur == null || Local<int>(__instance, "$PC") != 0) return;
            cur.wait = __instance;
            cur.anim = null;
            cur.armed = true;
        }

        private static void AnimStart(object __instance)
        {
            if (cur == null || Local<int>(__instance, "$PC") != 0) return;
            cur.wait = null;
            cur.anim = Local<Animator>(__instance, "animator");
            cur.animHash = Local<int>(__instance, "animationHash");
            cur.armed = true;
        }

        private static void Seen(object __instance, bool __result, Co __state)
        {
            cur = __state;
            if (!live.TryGetValue(__instance, out Co c)) return;
            if (!__result)
            {
                if (c.keep && !c.done)
                {
                    c.done = true;
                    c.pc = -1;
                    c.pcSince = Now;
                }
                else live.Remove(__instance);
                return;
            }
            c.last = Time.frameCount;
            int pc = Local<int>(__instance, "$PC");
            if (c.armed)
            {
                c.armed = false;
                c.waitPc = pc;
                c.pcSince = Now;
            }
            else if (pc == c.pc) return;
            else
            {
                c.pcSince = Now;
                c.wait = null;
                c.anim = null;
            }
            c.pc = pc;
        }

        public static void Update(World w)
        {
            roots.Clear();
            dead.Clear();
            cur = null;
            foreach (var kv in live)
            {
                Co c = kv.Value;
                c.on = false;
                if (c.owner == null)
                {
                    dead.Add(kv.Key);
                    continue;
                }
                if (c.model == null || Session.Off("intent") || !c.owner.gameObject.activeInHierarchy)
                {
                    if (c.done) dead.Add(kv.Key);
                    continue;
                }
                try
                {
                    c.on = c.model(c, w);
                }
                catch (Exception ex)
                {
                    if (warned.Add(c.name)) Plugin.Log.LogWarning("intent " + c.name + ": " + ex.Message);
                }
                if (c.on) roots[c.root != null ? c.root : c.owner.transform] = c;
                else if (c.done) dead.Add(kv.Key);
            }
            foreach (object k in dead) live.Remove(k);
        }

        public static Co Of(Transform t)
        {
            if (roots.Count == 0) return null;
            for (; t != null; t = t.parent)
                if (roots.TryGetValue(t, out Co c)) return c;
            return null;
        }

        public static Co Find(Component owner, string method)
        {
            foreach (Co c in live.Values)
                if (c.name == method && c.owner == owner) return c;
            return null;
        }

        internal static IEnumerable<Co> Active => live.Values;

        public static T Local<T>(object it, string name)
        {
            Type t = it.GetType();
            string key = t.FullName + "|" + name;
            if (!locals.TryGetValue(key, out FieldInfo f))
            {
                f = t.GetFields(Any).FirstOrDefault(x => x.Name == name || x.Name.StartsWith("<" + name + ">__"));
                locals[key] = f;
            }
            return f == null ? default(T) : (T)f.GetValue(it);
        }

        public static object Val(object o, string path)
        {
            foreach (string n in path.Split('.'))
            {
                if (o == null) return null;
                Type t = o.GetType();
                string key = t.FullName + ":" + n;
                if (!members.TryGetValue(key, out MemberInfo m))
                {
                    for (Type b = t; b != null && m == null; b = b.BaseType)
                        m = (MemberInfo)b.GetField(n, Any | BindingFlags.DeclaredOnly) ?? b.GetProperty(n, Any | BindingFlags.DeclaredOnly);
                    members[key] = m;
                }
                o = m is FieldInfo f ? f.GetValue(o) : m is PropertyInfo p ? p.GetValue(o, null) : null;
            }
            return o;
        }

        public static float F(object o, string path) => Val(o, path) is float v ? v : 0f;

        public static string Dump() => Json.O("patched", types.Count, "live", live.Values.Select(c => (object)new Json.Raw(Json.O("name", c.name,
            "owner", c.owner != null ? c.owner.name : "(gone)", "pc", c.pc, "since", c.pcSince, "t0", c.t0, "wait", c.WaitLeft, "path", c.on,
            "to", c.on ? new[] { c.x[Sim.N - 1], c.y[Sim.N - 1] } : null))).ToList());
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Gatsby
{
    public sealed class Args
    {
        public string Verb = "";
        public readonly List<string> Pos = new List<string>();
        private readonly Dictionary<string, string> kv = new Dictionary<string, string>();
        public IEnumerable<KeyValuePair<string, string>> Options => kv;

        public static Args Parse(string line)
        {
            var a = new Args();
            foreach (string part in line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = part.IndexOf('=');
                if (a.Verb == "") a.Verb = part.ToLowerInvariant();
                else if (i > 0) a.kv[part.Substring(0, i).ToLowerInvariant()] = part.Substring(i + 1);
                else a.Pos.Add(part);
            }
            return a;
        }

        public bool Has(string k) => kv.ContainsKey(k);
        public string Str(string k, string d) => kv.TryGetValue(k, out string v) ? v : d;
        public int Int(string k, int d) => kv.TryGetValue(k, out string v) && int.TryParse(v, out int r) ? r : d;
        public float Float(string k, float d) => kv.TryGetValue(k, out string v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float r) ? r : d;
        public bool Bool(string k, bool d) => kv.TryGetValue(k, out string v) ? v == "1" || v == "true" || v == "on" : d;
    }

    public sealed class Brain : IBrain
    {
        private readonly Session session = new Session();
        private Harmony harmony;

        public void Start()
        {
            try
            {
                harmony = new Harmony("local.gatsby.brain." + DateTime.Now.Ticks);
                harmony.Patch(AccessTools.Method(typeof(Level), "Awake"), new HarmonyMethod(typeof(Brain), nameof(SeedLevel)));
                Type sound = AccessTools.Inner(typeof(AudioManagerComponent), "SoundGroup");
                foreach (string m in new[] { "Play", "PlayLoop" })
                    harmony.Patch(AccessTools.Method(sound, m), new HarmonyMethod(typeof(Brain), nameof(SaveRng)), new HarmonyMethod(typeof(Brain), nameof(LoadRng)));
                Plugin.Log.LogInfo("Gatsby intent hooks: " + Intent.Install(harmony));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Gatsby hooks failed: " + e.Message);
            }
            Plugin.Log.LogInfo("Gatsby brain ready.");
        }

        public void Stop()
        {
            session.Stop("brain reloaded", false);
            harmony?.UnpatchSelf();
        }

        private static void SeedLevel()
        {
            if (Session.PendingSeed != 0) UnityEngine.Random.InitState(Session.PendingSeed);
        }

        private static void SaveRng(out UnityEngine.Random.State __state) => __state = UnityEngine.Random.state;

        private static void LoadRng(UnityEngine.Random.State __state)
        {
            if (Session.Seeded) UnityEngine.Random.state = __state;
        }

        public void Update() => session.Update();

        public void FixedStep() => session.FixedStep();

        public void OnGUI() => session.OnGUI();

        public void Command(string line)
        {
            Args a = Args.Parse(line);
            switch (a.Verb)
            {
                case "status": Host.Done(session.Status); break;
                case "run": session.Run(a); break;
                case "stop": session.Stop("stopped"); break;
                case "hud": session.Hud = a.Pos.Count == 0 || a.Pos[0] != "0" && a.Pos[0] != "off"; Host.Done(session.Status); break;
                case "render": session.Render = a.Pos.Count == 0 || a.Pos[0] != "0" && a.Pos[0] != "off"; Host.Done(session.Status); break;
                case "tune":
                    if (!a.Options.Any()) Session.Knobs.Clear();
                    foreach (var option in a.Options)
                    {
                        if (float.TryParse(option.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
                            Session.Knobs[option.Key] = value;
                    }
                    Host.Done(Json.O("knobs", Session.Knobs.Select(kv => kv.Key + "=" + kv.Value).ToList()));
                    break;
                case "off":
                    Session.Switches.Clear();
                    foreach (string s in a.Pos.SelectMany(p => p.Split(','))) Session.Switches.Add(s);
                    Host.Done(session.Status);
                    break;
                case "scene": Host.Done(session.Scene()); break;
                case "intent": Host.Done(Intent.Dump()); break;
                case "clips": Host.Done(Clips(a.Pos.Count > 0 ? a.Pos[0] : a.Str("cls", ""))); break;
                case "fore": Host.Done(session.Fore(a.Pos.Count > 0 ? a.Pos[0] : "")); break;
                case "inspect": Host.Done(Inspect(a.Pos.Count > 0 ? a.Pos[0] : a.Str("cls", ""), a.Int("n", 1))); break;
                default: Host.Done(Json.O("error", "unknown command " + a.Verb, "commands", "status run stop hud render off tune scene fore inspect intent clips reload ping")); break;
            }
        }

        private static string Inspect(string cls, int n)
        {
            var found = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>().Where(m => m != null && m.GetType().Name == cls).Take(n).ToList();
            var rows = new List<object>();
            foreach (MonoBehaviour m in found)
            {
                var fields = new Dictionary<string, object>();
                for (Type t = m.GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType)
                    foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (fields.ContainsKey(f.Name)) continue;
                        object v;
                        try
                        {
                            v = f.GetValue(m);
                        }
                        catch (Exception)
                        {
                            continue;
                        }
                        fields[f.Name] = Show(v);
                    }
                Vector3 p = m.transform.position;
                rows.Add(new Json.Raw(Json.O("name", m.name, "x", p.x, "y", p.y, "active", m.isActiveAndEnabled, "fields", fields)));
            }
            return Json.O("cls", cls, "count", found.Count, "objects", rows);
        }

        private static string Clips(string cls)
        {
            MonoBehaviour m = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>().FirstOrDefault(x => x != null && x.GetType().Name == cls);
            if (m == null) return Json.O("cls", cls, "error", "none live");
            var rows = new List<object>();
            foreach (Animator an in m.GetComponentsInChildren<Animator>(true))
            {
                if (an.runtimeAnimatorController == null) continue;
                AnimatorStateInfo st = an.GetCurrentAnimatorStateInfo(0);
                var cl = an.runtimeAnimatorController.animationClips.Where(k => k != null).Distinct().Select(k => (object)new Json.Raw(Json.O("clip", k.name,
                    "len", k.length, "loop", k.isLooping, "events", k.events.Select(e => e.functionName + "@" + e.time.ToString("0.###", CultureInfo.InvariantCulture)).ToList()))).ToList();
                rows.Add(new Json.Raw(Json.O("animator", an.name, "speed", an.speed, "now", an.GetCurrentAnimatorClipInfo(0).Select(c => c.clip != null ? c.clip.name : "").ToList(), "t", st.normalizedTime, "clips", cl)));
            }
            return Json.O("cls", cls, "object", m.name, "animators", rows);
        }

        private static object Show(object v)
        {
            switch (v)
            {
                case null: return null;
                case float f: return f;
                case int i: return i;
                case bool b: return b;
                case string s: return s;
                case Enum e: return e.ToString();
                case Vector2 v2: return new[] { v2.x, v2.y };
                case Vector3 v3: return new[] { v3.x, v3.y, v3.z };
                case UnityEngine.Object o: return o == null ? "(destroyed)" : o.GetType().Name + ":" + o.name;
                case ICollection c: return v.GetType().Name + "[" + c.Count + "]";
                default:
                    Type t = v.GetType();
                    if (t.IsPrimitive) return Convert.ToString(v, CultureInfo.InvariantCulture);
                    var sub = new Dictionary<string, object>();
                    foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Take(24))
                    {
                        object x = f.GetValue(v);
                        sub[f.Name] = x is float || x is int || x is bool || x is Enum ? (x is Enum ? x.ToString() : x) : x?.GetType().Name;
                    }
                    return sub;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gatsby
{
    public static class Harmless
    {
        private const int Enough = 3;
        private static readonly Dictionary<string, int> safe = new Dictionary<string, int>();
        private static readonly HashSet<string> hurt = new HashSet<string>();
        private static readonly List<string> pending = new List<string>();
        private static int hitsAtCheck;

        public static int Known => safe.Count;

        private static string Key(World w, Box e) => (w.level != null ? w.level.CurrentLevel.ToString() : "") + "|" + e.cls + "|" + e.owner;

        public static void Filter(World w)
        {
            if (Session.Off("harmless")) return;
            w.hazards.RemoveAll(e => !e.arming && safe.TryGetValue(Key(w, e), out int n) && n >= Enough && !hurt.Contains(Key(w, e)));
        }

        public static void Observe(World w, bool vulnerable)
        {
            bool hit = Host.PlayerHits != hitsAtCheck;
            hitsAtCheck = Host.PlayerHits;
            foreach (string k in pending)
            {
                if (hit) hurt.Add(k);
                else
                {
                    safe.TryGetValue(k, out int n);
                    safe[k] = n + 1;
                }
            }
            pending.Clear();
            Me m = w.me;
            if (!vulnerable || m.parrying || m.dashing && m.plane) return;
            Collider2D pc = w.player != null ? w.player.collider : null;
            bool exact = pc != null && pc.enabled && !Session.Off("exactharmless");
            foreach (Box e in w.hazards)
            {
                if (e.arming || e.ghost) continue;
                if (Math.Abs(e.x - m.x) >= (e.w + m.w) / 2 - 4f || Math.Abs(e.y - m.y) >= (e.h + m.h) / 2 - 4f) continue;
                if (exact)
                {
                    if (e.col == null || !e.col.enabled || !e.col.gameObject.activeInHierarchy) continue;
                    ColliderDistance2D d = e.col.Distance(pc);
                    if (!d.isValid || d.distance > -4f) continue;
                }
                pending.Add(Key(w, e));
            }
        }

        public static void Clear()
        {
            safe.Clear();
            hurt.Clear();
            pending.Clear();
        }
    }
}

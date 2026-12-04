using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Gatsby
{
    public static class Exact
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        private sealed class SceneActors<T> where T : Component
        {
            public static Level Level;
            public static T[] Items;

            public static void Clear()
            {
                Level = null;
                Items = null;
            }
        }

        private static T[] Actors<T>(Level level, string field, string secondField = null) where T : Component
        {
            if (Session.Off("sceneactors")) return UnityEngine.Object.FindObjectsOfType<T>();
            if (SceneActors<T>.Level != level)
            {
                T first = Get<T>(level, field);
                if (secondField == null) SceneActors<T>.Items = new[] { first };
                else
                {
                    T second = Get<T>(level, secondField);
                    // Match the scene search's instance-ID order during phase overlap.
                    SceneActors<T>.Items = first != null && second != null && first.GetInstanceID() > second.GetInstanceID()
                        ? new[] { second, first } : new[] { first, second };
                }
                SceneActors<T>.Level = level;
            }
            return SceneActors<T>.Items;
        }

        private static DevilLevelSittingDevil SittingDevil(Level level)
        {
            if (!(level is DevilLevel)) return null;
            foreach (DevilLevelSittingDevil devil in Actors<DevilLevelSittingDevil>(level, "sittingDevil"))
                if (devil != null && devil.gameObject.activeInHierarchy) return devil;
            return null;
        }

        private static readonly Dictionary<string, Func<Box, World, bool>> models = new Dictionary<string, Func<Box, World, bool>>
        {
            { "TrainLevelBlindSpecterEyeProjectile", Eye },
            { "FlyingMermaidLevelYellProjectile", Yell },
            { "SlimeLevelSlime", Slime },
            { "FrogsLevelShortClapBullet", Clap },
            { "RobotLevelHoseLaser", Hose },
            { "RobotLevelGemProjectile", RobotGem },
            { "RobotLevelBlockade", RobotBlockade },
            { "DevilLevelPitchforkWheelProjectile", Wheel },
            { "DevilLevelPitchforkOrbitingProjectile", Orbit },
            { "DevilLevelPitchforkBouncingProjectile", Bouncer },
            { "DevilLevelBomb", Bomb },
            { "RobotLevelHelihead", Heli },
            { "PirateLevelBoatProjectile", Cannonball },
            { "FlowerLevelFlower", Lunge },
            { "DevilLevelDragonHead", Dragon },
        };

        private static float ClipAt(Animator an, AnimationClip clip)
        {
            if (an == null || clip == null) return -1f;
            for (int l = 0; l < an.layerCount; l++)
                foreach (AnimatorClipInfo ci in an.GetCurrentAnimatorClipInfo(l))
                    if (ci.clip == clip) return Math.Min(an.GetCurrentAnimatorStateInfo(l).normalizedTime, 1f) * clip.length;
            return -1f;
        }

        private sealed class Serpent
        {
            public DevilLevelDragonHead h;
            public Animator an;
            public AnimationClip atk;
            public Transform kids;
            public Collider2D[] parts;
            public float appear, stop, hide, v, ta, rate;
        }

        private static readonly Serpent dg = new Serpent();

        private static bool DragonClock(DevilLevelDragonHead h)
        {
            if (Session.Off("dragoncode") || h == null || h.state == DevilLevelDragonHead.State.Idle) return false;
            DevilLevelSittingDevil d = SittingDevil(Level.Current);
            Animator an = d != null ? d.GetComponent<Animator>() : null;
            Transform kids = Get<Transform>(h, "children");
            if (an == null || kids == null) return false;
            float tStop = Moves.Event(an, "DragonStop", out AnimationClip atk), tHide = Moves.Event(an, "ResetPosition", out AnimationClip atk2);
            if (atk == null || atk2 != atk) return false;
            float rate = Math.Max(0.01f, an.speed), dir = Math.Sign(h.transform.localScale.x);
            if (dg.h != h || dg.kids != kids) dg.parts = kids.GetComponentsInChildren<Collider2D>(true);
            dg.h = h;
            dg.an = an;
            dg.atk = atk;
            dg.kids = kids;
            dg.rate = rate;
            dg.v = Get<float>(h, "speed") * an.speed * dir;
            if (!kids.gameObject.activeSelf)
            {
                if (h.state != DevilLevelDragonHead.State.Moving) return false;
                AnimationClip s0 = ClipNamed(an, "dragon_morph_start"), s1 = ClipNamed(an, "dragon_morph_start_" + (dir > 0 ? "left" : "right"));
                if (s0 == null || s1 == null) return false;
                float a1 = ClipAt(an, s1), a0 = ClipAt(an, s0);
                if (a1 >= 0f) dg.appear = (s1.length - a1) / rate;
                else if (a0 >= 0f) dg.appear = (s0.length - a0 + s1.length) / rate;
                else return false;
                dg.ta = 0f;
                dg.stop = dg.appear + tStop / rate;
                dg.hide = dg.appear + tHide / rate;
                return true;
            }
            dg.appear = 0f;
            dg.ta = Math.Max(0f, ClipAt(an, atk));
            dg.stop = h.state == DevilLevelDragonHead.State.Stopped ? 0f : Math.Max(0f, (tStop - dg.ta) / rate);
            dg.hide = Math.Max(0f, (tHide - dg.ta) / rate);
            return true;
        }

        private static readonly Dictionary<string, Vector4[][][]> partTracks = new Dictionary<string, Vector4[][][]>();

        private static bool UnderActive(Transform t, Transform top)
        {
            for (; t != null && t != top; t = t.parent)
                if (!t.gameObject.activeSelf) return false;
            return true;
        }

        private static Vector4[][][] TrackParts(Animator an, AnimationClip clip, Transform rel, Transform top, Collider2D[] parts)
        {
            float flip = Math.Sign(rel.lossyScale.x) < 0 ? -1f : 1f;
            string key = clip.GetInstanceID() + "|" + top.GetInstanceID() + "|" + flip;
            if (partTracks.TryGetValue(key, out Vector4[][][] r)) return r;
            Transform[] ts = an.GetComponentsInChildren<Transform>(true);
            var lp = new Vector3[ts.Length];
            var lr = new Quaternion[ts.Length];
            var ls = new Vector3[ts.Length];
            var act = new bool[ts.Length];
            for (int i = 0; i < ts.Length; i++)
            {
                lp[i] = ts[i].localPosition;
                lr[i] = ts[i].localRotation;
                ls[i] = ts[i].localScale;
                act[i] = ts[i].gameObject.activeSelf;
            }
            Collider2D[] cols = an.GetComponentsInChildren<Collider2D>(true);
            var en = new bool[cols.Length];
            var offs = new Vector2[cols.Length];
            var size = new Vector2[cols.Length];
            var rad = new float[cols.Length];
            for (int i = 0; i < cols.Length; i++)
            {
                en[i] = cols[i].enabled;
                offs[i] = cols[i].offset;
                if (cols[i] is BoxCollider2D bc) size[i] = bc.size;
                if (cols[i] is CircleCollider2D cc) rad[i] = cc.radius;
            }
            int n = Math.Max(1, Mathf.CeilToInt(clip.length / Sim.Tick) + 1);
            r = new Vector4[parts.Length][][];
            for (int j = 0; j < parts.Length; j++) r[j] = new Vector4[n][];
            try
            {
                for (int k = 0; k < n; k++)
                {
                    clip.SampleAnimation(an.gameObject, Math.Min(k * Sim.Tick, clip.length));
                    Vector3 rp = rel.position;
                    for (int j = 0; j < parts.Length; j++)
                    {
                        Collider2D c = parts[j];
                        if (c == null || !c.enabled || !UnderActive(c.transform, top) || !World.ShapeBounds(c, out Bounds b)) continue;
                        Vector4[] ps = Shapes.Split(c) > 1 ? Shapes.Pieces.ToArray() : new[] { new Vector4(b.center.x, b.center.y, b.size.x, b.size.y) };
                        for (int q = 0; q < ps.Length; q++) ps[q] = new Vector4((ps[q].x - rp.x) * flip, ps[q].y - rp.y, ps[q].z, ps[q].w);
                        r[j][k] = ps;
                    }
                }
            }
            finally
            {
                for (int i = 0; i < ts.Length; i++)
                {
                    ts[i].localPosition = lp[i];
                    ts[i].localRotation = lr[i];
                    ts[i].localScale = ls[i];
                    if (ts[i].gameObject.activeSelf != act[i]) ts[i].gameObject.SetActive(act[i]);
                }
                for (int i = 0; i < cols.Length; i++)
                {
                    cols[i].enabled = en[i];
                    cols[i].offset = offs[i];
                    if (cols[i] is BoxCollider2D bc) bc.size = size[i];
                    if (cols[i] is CircleCollider2D cc) cc.radius = rad[i];
                }
                Physics2D.SyncTransforms();
            }
            partTracks[key] = r;
            return r;
        }

        private static Vector4[] DragonAt(Vector4[][] tr, int i)
        {
            float t = i * Sim.Tick;
            if (t < dg.appear || t >= dg.hide) return null;
            return tr[Mathf.Clamp(Mathf.FloorToInt((dg.ta + (t - dg.appear) * dg.rate) / Sim.Tick), 0, tr.Length - 1)];
        }

        private static void DragonPart(int j, int part, int parts, Box e)
        {
            Vector4[][] tr = TrackParts(dg.an, dg.atk, dg.h.transform, dg.kids, dg.parts)[j];
            Vector3 hp = dg.h.transform.position;
            float flip = Math.Sign(dg.h.transform.lossyScale.x) < 0 ? -1f : 1f;
            for (int i = 0; i < Sim.N; i++)
            {
                Vector4[] ps = DragonAt(tr, i);
                Vector4 g = ps == null ? Vector4.zero : ps.Length == parts ? ps[part] : Union(ps);
                gx[i] = ps != null ? hp.x + dg.v * (Math.Min(i * Sim.Tick, dg.stop) - dg.appear) + g.x * flip : 0f;
                gy[i] = ps != null ? hp.y + g.y : 1e6f;
                gw[i] = g.z;
                gh[i] = g.w;
            }
            if (e == null) return;
            float dx = gy[0] < 1e5f ? e.x - gx[0] : 0f, dy = gy[0] < 1e5f ? e.y - gy[0] : 0f;
            if (Math.Abs(dx) > 40f || Math.Abs(dy) > 40f) dx = dy = 0f;
            for (int i = 0; i < Sim.N; i++)
            {
                bool on = gy[i] < 1e5f;
                e.px[i] = on ? gx[i] + dx : 1e6f;
                e.py[i] = on ? gy[i] + dy : 1e6f;
                e.pw[i] = gw[i];
                e.ph[i] = gh[i];
            }
        }

        private static bool Dragon(Box e, World w)
        {
            DevilLevelDragonHead h = e.col != null ? e.col.GetComponentInParent<DevilLevelDragonHead>() : null;
            if (!DragonClock(h)) return false;
            int j = Array.IndexOf(dg.parts, e.col);
            if (j < 0) return false;
            e.cls = "DevilLevelDragonHead";
            DragonPart(j, e.piece ? e.part : 0, e.piece ? e.parts : 1, e);
            Clock.Step(e);
            return true;
        }

        private static void DragonSoon(World w)
        {
            if (!(w.level is DevilLevel)) return;
            DevilLevelDragonHead h;
            if (Session.Off("sceneactors")) h = UnityEngine.Object.FindObjectOfType<DevilLevelDragonHead>();
            else
            {
                DevilLevelSittingDevil devil = SittingDevil(w.level);
                h = devil != null ? Get<DevilLevelDragonHead>(devil, "dragonHead") : null;
                if (h == null || !h.gameObject.activeInHierarchy) return;
            }
            Transform kids = h != null ? Get<Transform>(h, "children") : null;
            if (kids == null || kids.gameObject.activeSelf || !DragonClock(h)) return;
            Vector4[][][] tr = TrackParts(dg.an, dg.atk, dg.h.transform, dg.kids, dg.parts);
            for (int j = 0; j < dg.parts.Length; j++)
            {
                int n = 0;
                for (int i = 0; i < Sim.N && n == 0; i++) n = DragonAt(tr[j], i)?.Length ?? 0;
                for (int q = 0; q < n; q++)
                {
                    DragonPart(j, q, n, null);
                    Box g = Swept(w, "(dragon)", "DevilLevelDragonHead");
                    if (g != null) Clock.Step(g);
                }
            }
        }

        private static readonly string[] LungeParts = { "_laser_start", "_laser_attack_start", "_laser_attack_hold", "_laser_attack_end" };

        private static bool LungeClock(FlowerLevelFlower f, out Animator an, out AnimationClip[] seq, out float u0, out float keep)
        {
            an = null;
            seq = null;
            u0 = keep = 0f;
            if (Session.Off("lungecode") || f == null) return false;
            Co lc = Intent.Find(f, "laserCharge_cr"), hc = Intent.Find(f, "onLaser_cr");
            if (lc == null && hc == null) return false;
            an = f.GetComponent<Animator>();
            string side = Get<char>(f, "attackType") == 'T' ? "top" : "bottom";
            seq = new AnimationClip[LungeParts.Length];
            for (int k = 0; k < seq.Length; k++)
                if ((seq[k] = ClipNamed(an, side + LungeParts[k])) == null) return false;
            keep = Intent.F(f, "properties.CurrentState.laser.attackHold");
            if (hc != null)
            {
                float hl = hc.WaitLeft, te = Moves.Playing(an, seq[3]);
                u0 = hc.wait != null && hl >= 0f ? keep - hl : keep + Math.Max(0f, te);
                return true;
            }
            float wl = lc.WaitLeft;
            if (lc.wait != null && wl >= 0f)
            {
                u0 = -wl;
                return true;
            }
            float ts = Moves.Playing(an, seq[0]);
            if (ts < 0f) return false;
            u0 = -(seq[0].length - ts + Get<float>(f, "attackCharge"));
            return true;
        }

        private static bool LungePose(Animator an, AnimationClip[] seq, float keep, float u, string part, out Vector4 g)
        {
            g = new Vector4(0f, 1e6f, 0f, 0f);
            AnimationClip clip;
            float t;
            if (u < 0f) return false;
            if (u < seq[1].length)
            {
                clip = seq[1];
                t = u;
            }
            else if (u < keep)
            {
                clip = seq[2];
                t = (u - seq[1].length) % seq[2].length;
            }
            else if (u < keep + seq[3].length)
            {
                clip = seq[3];
                t = u - keep;
            }
            else return false;
            string key = clip.GetInstanceID() + "|" + part;
            if (duds.Contains(key)) return true;
            Vector4[] tr = Track(an, clip, part);
            if (tr == null) return true;
            if (!tracks.ContainsKey(key)) duds.Add(key);
            g = tr[Math.Min(tr.Length - 1, Mathf.FloorToInt(t / Sim.Tick))];
            return true;
        }

        private static bool Lunge(Box e, World w)
        {
            FlowerLevelFlower f = e.col != null ? e.col.GetComponentInParent<FlowerLevelFlower>() : null;
            if (f == null || !LungeClock(f, out Animator an, out AnimationClip[] seq, out float u0, out float keep) || an == null) return false;
            LungeFill(e.col.name, an, seq, u0, keep, e);
            Clock.Step(e);
            return true;
        }

        private static void LungeFill(string part, Animator an, AnimationClip[] seq, float u0, float keep, Box e)
        {
            Vector3 rp = an.transform.position;
            float flip = Math.Sign(an.transform.lossyScale.x) < 0 ? -1f : 1f, rate = Math.Max(0.01f, an.speed);
            for (int i = 0; i < Sim.N; i++)
            {
                bool lunge = LungePose(an, seq, keep, u0 + i * Sim.Tick * rate, part, out Vector4 g);
                bool on = lunge ? g.y < 1e5f : e != null;
                gx[i] = !on ? 0f : lunge ? rp.x + g.x * flip : e.x;
                gy[i] = !on ? 1e6f : lunge ? rp.y + g.y : e.y;
                gw[i] = !on ? 0f : lunge ? g.z : e.w;
                gh[i] = !on ? 0f : lunge ? g.w : e.h;
                if (e == null) continue;
                e.px[i] = on ? gx[i] : 1e6f;
                e.py[i] = on ? gy[i] : 1e6f;
                e.pw[i] = gw[i];
                e.ph[i] = gh[i];
            }
        }

        private static void FaceLunge(World w)
        {
            if (!(w.level is FlowerLevel)) return;
            FlowerLevelFlower f = UnityEngine.Object.FindObjectOfType<FlowerLevelFlower>();
            if (!LungeClock(f, out Animator an, out AnimationClip[] seq, out float u0, out float keep) || an == null) return;
            var seen = new HashSet<string>();
            foreach (Collider2D c in an.GetComponentsInChildren<Collider2D>(true))
            {
                if (c == null || c.enabled && c.gameObject.activeInHierarchy || (World.Classify(c) & Kind.Hazard) == 0 || !seen.Add(c.name)) continue;
                LungeFill(c.name, an, seq, u0, keep, null);
                Swept(w, "(lunge)", "FlowerLevelFlower");
            }
        }

        private static bool Cannonball(Box e, World w)
        {
            if (Session.Off("cannoncode") || !(e.comp is PirateLevelBoatProjectile b) || b.dead) return false;
            Co c = Intent.Find(b, "bullet_cr");
            if (c == null) return false;
            float v = c.L<float>("speed"), rot = c.L<float>("rotationSpeed");
            Vector3 p = b.transform.position;
            float ox = e.x - p.x, oy = e.y - p.y;
            for (int i = 0; i < Sim.N; i++)
            {
                float t = i * Sim.Tick, a = -rot * t * Mathf.Deg2Rad, cs = Mathf.Cos(a), sn = Mathf.Sin(a);
                e.px[i] = p.x - v * t + ox * cs - oy * sn;
                e.py[i] = p.y + ox * sn + oy * cs;
                e.pw[i] = e.w;
                e.ph[i] = e.h;
            }
            Clock.Step(e);
            return true;
        }

        private static bool Heli(Box e, World w)
        {
            if (Session.Off("helicode") || !(e.comp is RobotLevelHelihead h)) return false;
            if (Convert.ToInt32(Get<object>(h, "current")) != 0 || Get<bool>(h, "offScreen") || Intent.Find(h, "horizontalMovement_cr") == null) return false;
            float sp = Get<float>(h, "speed"), wd = Get<float>(h, "width"), x0 = h.transform.position.x, lo = Level.Current.Left - wd, hi = Level.Current.Right + wd;
            for (int i = 0; i < Sim.N; i++)
            {
                float x = x0 - sp * i * Sim.Tick;
                bool on = x > lo && x < hi;
                e.px[i] = on ? e.x + x - x0 : 1e6f;
                e.py[i] = on ? e.y : 1e6f;
                e.pw[i] = e.w;
                e.ph[i] = e.h;
            }
            return true;
        }

        private static void HeliReturn(World w)
        {
            if (!(w.level is RobotLevel) || Session.Off("helicode")) return;
            foreach (RobotLevelHelihead h in UnityEngine.Object.FindObjectsOfType<RobotLevelHelihead>())
            {
                if (h == null || Convert.ToInt32(Get<object>(h, "current")) != 0 || !Get<bool>(h, "offScreen")) continue;
                Co hc = Intent.Find(h, "horizontalMovement_cr");
                float left = hc != null ? hc.WaitLeft : -1f;
                Collider2D c = h.GetComponent<Collider2D>();
                if (left < 0f || c == null || !World.ShapeBounds(c, out Bounds b)) continue;
                float sp = Intent.F(Intent.Val(h, "properties.CurrentState.heliHead"), "heliheadMovementSpeed"), wd = Get<float>(h, "width");
                float px = h.transform.position.x, lo = Level.Current.Left - wd, hi = Level.Current.Right + wd;
                bool fromLeft = px < (Level.Current.Left + Level.Current.Right) / 2f;
                float x0 = px + (fromLeft ? 50f : 0f), v = fromLeft ? sp : -sp;
                for (int i = 0; i < Sim.N; i++)
                {
                    float s = i * Sim.Tick - left - Sim.Tick, x = x0 + v * Math.Max(0f, s);
                    bool on = s >= 0f && x > lo && x < hi;
                    gx[i] = b.center.x + x - px;
                    gy[i] = on ? b.center.y : 1e6f;
                    gw[i] = b.size.x;
                    gh[i] = b.size.y;
                }
                Swept(w, "RobotLevelHelihead", "RobotLevelHelihead");
            }
        }

        private static readonly Dictionary<int, Vector2> bombLanding = new Dictionary<int, Vector2>();

        private static bool BombPath(Component b, float[] xs, float[] ys, out int boom)
        {
            object p = Get<object>(b, "properties");
            boom = -1;
            if (p == null) return false;
            float xh = Get<float>(p, "xSinHeight"), yh = Get<float>(p, "ySinHeight"), xs0 = Get<float>(p, "xSinSpeed"), ys0 = Get<float>(p, "ySinSpeed"), delay = Get<float>(p, "explodeDelay");
            float fx = Get<bool>(b, "flipX") ? -1f : 1f, fy = Get<bool>(b, "flipY") ? -1f : 1f, t = Get<float>(b, "t");
            bool out0 = Get<bool>(b, "comingOut");
            Vector3 pos = b.transform.position;
            Vector2 end = Get<Vector2>(b, "endPos");
            float outLeft = 0f;
            if (out0)
            {
                Vector2 st = Get<Vector2>(b, "startPos");
                float target = Get<bool>(b, "onLeft") ? st.x + 300f : st.x - 300f, frac = Math.Abs(target - st.x) > 1e-3f ? (pos.x - st.x) / (target - st.x) : 1f;
                outLeft = Math.Max(0f, (1f - frac) * 0.5f);
                end = new Vector2(target, pos.y);
                t = 0f;
            }
            for (int i = 0; i < Sim.N; i++)
            {
                float s = i * Sim.Tick;
                if (s < outLeft)
                {
                    xs[i] = Mathf.Lerp(pos.x, end.x, s / Math.Max(outLeft, 1e-4f));
                    ys[i] = pos.y;
                    continue;
                }
                float u = t + s - outLeft;
                if (u > delay)
                {
                    if (boom < 0) boom = i;
                    xs[i] = i > 0 ? xs[i - 1] : pos.x;
                    ys[i] = 1e6f;
                    continue;
                }
                xs[i] = end.x + Mathf.Sin(u * xs0 * fx) * xh;
                ys[i] = end.y + Mathf.Sin(u * ys0 * fy) * yh;
            }
            return true;
        }

        private static bool Bomb(Box e, World w)
        {
            if (Session.Off("bombcode") || !BombPath(e.comp, cx, cy, out int boom)) return false;
            Vector3 p = e.comp.transform.position;
            for (int i = 0; i < Sim.N; i++)
            {
                e.px[i] = cy[i] >= 1e5f ? 1e6f : cx[i] + e.x - p.x;
                e.py[i] = cy[i] >= 1e5f ? 1e6f : cy[i] + e.y - p.y;
                e.pw[i] = e.w;
                e.ph[i] = e.h;
            }
            return true;
        }

        private static void BombBlasts(World w)
        {
            if (!(w.level is DevilLevel) || Session.Off("bombcode")) return;
            foreach (DevilLevelBomb b in UnityEngine.Object.FindObjectsOfType<DevilLevelBomb>())
            {
                if (b == null || b.dead || !BombPath(b, cx, cy, out int boom) || boom < 0) continue;
                var prefab = Get<DevilLevelBombExplosion>(b, "explosionPrefab");
                float r = 546f;
                if (prefab != null && prefab.GetComponent<CircleCollider2D>() is CircleCollider2D cc)
                {
                    Vector3 sc = prefab.transform.localScale;
                    float pr = cc.radius * Math.Max(Math.Abs(sc.x), Math.Abs(sc.y));
                    if (pr >= 100f) r = pr;
                }
                float bx = cx[Math.Max(0, boom - 1)], by = cy[Math.Max(0, boom - 1)];
                Shapes.Pieces.Clear();
                Shapes.Slabs(bx, by, r);
                foreach (Vector4 piece in Shapes.Pieces)
                {
                    for (int k = 0; k < Sim.N; k++)
                    {
                        bool on = k >= boom && k < boom + 60;
                        gx[k] = piece.x;
                        gy[k] = on ? piece.y : 1e6f;
                        gw[k] = piece.z;
                        gh[k] = piece.w;
                    }
                    Swept(w, "DevilLevelBombExplosion", "DevilLevelBomb");
                }
            }
        }

        private static bool Bouncer(Box e, World w)
        {
            if (Session.Off("bouncecode")) return false;
            Component c = e.comp;
            Co mc = Intent.Find(c, "main_cr");
            float r = c.GetComponent<CircleCollider2D>() is CircleCollider2D cc ? cc.radius : 0f, dt = Sim.Tick, pause = 1f / 12f;
            Vector2 v = Get<Vector2>(c, "velocity"), vold = Get<Vector2>(c, "velocityOld");
            float bt = Get<float>(c, "bounceTime"), start = 0f;
            int left = Convert.ToInt32(Intent.Val(c, "BouncesRemaining"));
            bool moving = Get<bool>(c, "waitTimeUp") && Convert.ToInt32(Intent.Val(c, "state")) != 0;
            if (!moving)
            {
                if (mc == null || mc.pc != 1 && mc.pc != 2 || mc.WaitLeft < 0f) return false;
                start = mc.WaitLeft + (mc.pc == 1 ? Get<float>(c, "attackDelay") : 0f);
            }
            Level l = Level.Current;
            Vector3 p = c.transform.position;
            float x = p.x, y = p.y, ox = e.x - p.x, oy = e.y - p.y;
            int k0 = Mathf.CeilToInt(start / dt);
            for (int i = 0; i < Sim.N; i++)
            {
                e.px[i] = x + ox;
                e.py[i] = y + oy;
                e.pw[i] = e.w;
                e.ph[i] = e.h;
                if (i < k0) continue;
                x += v.x * dt;
                y += v.y * dt;
                if (v == Vector2.zero)
                {
                    bt += dt;
                    if (bt > pause) v = vold;
                }
                if (left > 0)
                {
                    if (v.x < 0f && x < l.Left + r || v.x > 0f && x > l.Right - r)
                    {
                        if (bt == 0f)
                        {
                            vold = v;
                            v = Vector2.zero;
                        }
                        else if (bt > pause)
                        {
                            left--;
                            v.x = -v.x;
                            bt = 0f;
                        }
                    }
                    if (v.y > 0f && y > l.Ceiling + r)
                    {
                        if (bt == 0f)
                        {
                            vold = v;
                            v = Vector2.zero;
                        }
                        else if (bt > pause)
                        {
                            left--;
                            v.y = -v.y;
                            bt = 0f;
                        }
                    }
                }
                if (v.y < 0f && y < l.Ground + r)
                {
                    if (bt == 0f)
                    {
                        vold = v;
                        v = Vector2.zero;
                    }
                    else if (bt > pause)
                    {
                        left--;
                        v.y = -v.y;
                        bt = 0f;
                    }
                }
            }
            return true;
        }

        private static readonly float[] cx = new float[Sim.N], cy = new float[Sim.N];

        private static bool CenterPath(Component c, World w)
        {
            Vector3 p = c.transform.position;
            if (c is DevilLevelPitchforkWheelProjectile wh && !Session.Off("wheelcode"))
            {
                Co mc = Intent.Find(wh, "main_cr");
                Vector2 v = Get<Vector2>(wh, "velocity");
                float r = wh.GetComponent<CircleCollider2D>() is CircleCollider2D cc ? cc.radius : 0f;
                Level l = Level.Current;
                int k0 = 0;
                if (mc != null && mc.pc == 1)
                {
                    float left = mc.WaitLeft;
                    k0 = left < 0f ? 0 : Mathf.CeilToInt(left / Sim.Tick);
                    v = Get<float>(wh, "speed") * ((Vector2)new Vector3(w.me.x, w.me.y) - (Vector2)p).normalized;
                }
                float x = p.x, y = p.y;
                for (int i = 0; i < Sim.N; i++)
                {
                    cx[i] = x;
                    cy[i] = y;
                    if (i < k0) continue;
                    if (x < l.Left + r || x > l.Right - r || y < l.Ground + r || y > l.Ceiling - r) v = -v;
                    x += v.x * Sim.Tick;
                    y += v.y * Sim.Tick;
                }
                return true;
            }
            Box b = w.hazards.Find(h => h.comp == c);
            float vx = b != null && b.tickOk ? b.vx : 0f, vy = b != null && b.tickOk ? b.vy : 0f;
            for (int i = 0; i < Sim.N; i++)
            {
                cx[i] = p.x + vx * i * Sim.Tick;
                cy[i] = p.y + vy * i * Sim.Tick;
            }
            return true;
        }

        private static bool Wheel(Box e, World w)
        {
            if (!CenterPath(e.comp, w)) return false;
            Vector3 p = e.comp.transform.position;
            for (int i = 0; i < Sim.N; i++)
            {
                e.px[i] = cx[i] + e.x - p.x;
                e.py[i] = cy[i] + e.y - p.y;
                e.pw[i] = e.w;
                e.ph[i] = e.h;
            }
            return true;
        }

        private static bool Orbit(Box e, World w)
        {
            var target = Get<AbstractProjectile>(e.comp, "target");
            if (target == null || Session.Off("orbitcode") || !CenterPath(target, w)) return false;
            bool moving = Get<bool>(e.comp, "waitTimeUp");
            float ang = Get<float>(e.comp, "angle"), rot = moving ? Get<float>(e.comp, "rotationSpeed") : 0f, rad = Get<float>(e.comp, "radius");
            Vector3 p = e.comp.transform.position;
            for (int i = 0; i < Sim.N; i++)
            {
                float a = (ang + rot * i * Sim.Tick) * Mathf.Deg2Rad;
                e.px[i] = moving ? cx[i] + Mathf.Cos(a) * rad + e.x - p.x : e.x;
                e.py[i] = moving ? cy[i] + Mathf.Sin(a) * rad + e.y - p.y : e.y;
                e.pw[i] = e.w;
                e.ph[i] = e.h;
            }
            return true;
        }

        private static readonly Dictionary<int, float> hoseSeen = new Dictionary<int, float>();

        public static void Reset()
        {
            SceneActors<DevilLevelSittingDevil>.Clear();
            SceneActors<SlimeLevelSlime>.Clear();
            SceneActors<SlimeLevelTombstone>.Clear();
            hoseSeen.Clear();
            rootPrev.Clear();
            rootNow.Clear();
            sliced.Clear();
            stopSeen.Clear();
            tracks.Clear();
            duds.Clear();
            byParent.Clear();
            partTracks.Clear();
            dg.h = null;
            reach.Clear();
            reachAll.Clear();
            bombLanding.Clear();
            mermaid = null;
            mermaidLevel = null;
        }

        private static bool RobotBlockade(Box e, World w)
        {
            if (Session.Off("robotfinal") || !(e.comp is RobotLevelBlockade wall)) return false;
            float vx = -Get<int>(wall, "xSpeed"), vy = Get<int>(wall, "ySpeed");
            for (int i = 0; i < Sim.N; i++)
            {
                e.px[i] = e.x + vx * Sim.T[i];
                e.py[i] = e.y + vy * Sim.T[i];
                e.pw[i] = e.w;
                e.ph[i] = e.h;
            }
            return true;
        }

        private static bool RobotGem(Box e, World w)
        {
            if (Session.Off("robotfinal") || !(e.comp is RobotLevelGemProjectile gem) || gem.dead) return false;
            Transform tr = gem.transform;
            Vector3 right = tr.right, up = tr.up;
            float speed = gem.Speed, max = Get<float>(gem, "maxSpeed"), acceleration = Get<float>(gem, "acceleration");
            float length = Get<float>(gem, "waveLength"), frequency = Get<float>(gem, "waveSpeedMultiplier");
            int frame = Math.Max(1, Session.SampleEvery);
            float frameTime = frame * Sim.Tick;
            float time = Get<float>(gem, "time");
            float initial = Vector3.Dot(tr.position - Get<Vector3>(gem, "originalPosition"), up), distance = 0f;
            for (int i = 0; i < Sim.N; i++)
            {
                float wave = i == 0 ? 0f : Mathf.Sin((time + Math.Max(0f, Sim.T[i] - frameTime)) * frequency) * length - initial;
                e.px[i] = e.x - right.x * distance + up.x * wave;
                e.py[i] = e.y - right.y * distance + up.y * wave;
                e.pw[i] = e.w;
                e.ph[i] = e.h;
                distance += speed * Sim.Tick;
                if ((i + 1) % frame == 0 && speed < max) speed += acceleration;
            }
            return true;
        }

        private static bool Hose(Box e, World w)
        {
            if (!e.arming) return false;
            int key = e.comp.GetInstanceID();
            if (!hoseSeen.TryGetValue(key, out float t0)) hoseSeen[key] = t0 = w.time;
            if (hoseSeen.Count > 64) hoseSeen.Clear();
            RobotLevelRobotHead head = UnityEngine.Object.FindObjectOfType<RobotLevelRobotHead>();
            object warn = head != null ? HarmonyLib.Traverse.Create(head).Field("properties").Property("CurrentState").Field("hose").Field("warningDuration").GetValue() : null;
            float wait = warn is float f ? f : 1f;
            Co wl = head != null && !Session.Off("hosecode") ? Intent.Find(head, "warningLaser_cr") : null;
            float since = wl != null && wl.pc == 3 ? w.time - wl.pcSince : Session.Off("hosewait") ? w.time - t0 : wait;
            float left = wait - since;
            if (!Session.Off("robotwarning") && wl != null && wl.pc == 3 && wl.WaitLeft >= 0f)
                left = wl.WaitLeft;
            int k = Mathf.Clamp(Mathf.CeilToInt(left / Sim.Tick), 0, Sim.N);
            for (int i = 0; i < Sim.N; i++)
            {
                bool on = i >= k;
                e.px[i] = on ? e.x : 1e6f;
                e.py[i] = on ? e.y : 1e6f;
                e.pw[i] = e.w;
                e.ph[i] = e.h;
            }
            e.arming = false;
            return true;
        }

        private static bool Clap(Box e, World w)
        {
            Component c = e.comp;
            Vector2 v = Get<Vector2>(c, "velocity");
            bool up = Convert.ToInt32(Get<object>(c, "direction")) == 0;
            Vector3 t = c.transform.position;
            float offX = e.x - t.x, offY = e.y - t.y, x = t.x, y = t.y, ground = Level.Current.Ground;
            float vx = Convert.ToInt32(Get<object>(c, "frogDirection")) != (int)FrogsLevelShort.Direction.Right ? -v.x : v.x;
            for (int i = 0; i < Sim.N; i++)
            {
                e.px[i] = x + offX;
                e.py[i] = y + offY;
                e.pw[i] = e.w;
                e.ph[i] = e.h;
                if (up && y >= 360f) up = false;
                else if (!up && y <= ground) up = true;
                x += vx * Sim.Tick;
                y += (up ? v.y : -v.y) * Sim.Tick;
            }
            return true;
        }

        private static bool Slime(Box e, World w)
        {
            SlimeLevelSlime s = e.comp as SlimeLevelSlime ?? e.col.GetComponentInParent<SlimeLevelSlime>();
            if (s == null || !Get<bool>(s, "inAir") || Intent.Of(s.transform) != null) return false;
            float vy = Get<float>(s, "velocityY"), g = Get<float>(s, "gravity"), ground = Get<float>(s, "onGroundY"), maxX = Get<float>(s, "maxX");
            Vector3 r = s.transform.position;
            float offX = e.x - r.x, offY = e.y - r.y, x = r.x, y = r.y, vx = e.tickOk ? e.vx : 0f, dt = Sim.Tick;
            bool up = vy > 0f, landed = false;
            for (int i = 0; i < Sim.N; i++)
            {
                e.px[i] = x + offX;
                e.py[i] = y + offY;
                e.pw[i] = e.w;
                e.ph[i] = e.h;
                if (landed) continue;
                vy -= g * dt;
                x += vx * dt;
                y += vy * dt;
                if (vy < 0f) up = false;
                if (x < -maxX || x > maxX)
                {
                    x = x < -maxX ? -maxX : maxX;
                    vx = up ? -vx : 0f;
                }
                if (!up && y <= ground)
                {
                    y = ground;
                    landed = true;
                }
            }
            return true;
        }
        private static readonly Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>();

        private static readonly Dictionary<int, Func<Box, World, bool>> byParent = new Dictionary<int, Func<Box, World, bool>>();

        public static bool Try(Box e, World w)
        {
            if (Session.Off("exact")) return false;
            Func<Box, World, bool> f = null;
            if (e.cls == "" && e.col != null)
            {
                int id = e.col.GetInstanceID();
                if (!byParent.TryGetValue(id, out f)) byParent[id] = f = e.col.GetComponentInParent<DevilLevelDragonHead>() != null ? Dragon : null;
                if (f == null) return false;
            }
            else if (e.comp == null || !models.TryGetValue(e.cls, out f)) return false;
            try
            {
                return f(e, w);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("exact " + e.cls + ": " + ex.Message);
                return false;
            }
        }

        public static T Get<T>(object o, string name)
        {
            string key = o.GetType().FullName + "." + name;
            if (!fields.TryGetValue(key, out FieldInfo fi))
            {
                for (Type t = o.GetType(); t != null && fi == null; t = t.BaseType) fi = t.GetField(name, Any);
                fields[key] = fi;
            }
            return (T)fi.GetValue(o);
        }

        private static bool Eye(Box e, World w)
        {
            Component c = e.comp;
            float t = Get<float>(c, "t"), start = Get<float>(c, "start"), end = Get<float>(c, "end"), startPos = Get<float>(c, "startPos");
            float half = Get<Vector2>(c, "time").y;
            if (half <= 0f) return false;
            float y0 = c.transform.position.y, off = e.y - y0, dt = Sim.Tick;
            Box car = w.platforms.Find(p => p.cls == "TrainLevelPlatform");
            float carTop = car != null ? car.y + car.h / 2 : -1e9f, carY = car != null ? car.comp.transform.position.y : 0f;
            int phase = e.vy > 30f ? 0 : e.vy < -30f ? 1 : Math.Abs(y0 - end) < Math.Abs(y0 - start) ? 1 : 2;
            int wait = phase == 2 ? 7 : 0;
            float y = y0;
            for (int i = 0; i < Sim.N; i++)
            {
                e.px[i] = e.x + e.vx * Sim.T[i];
                e.pw[i] = e.w;
                e.ph[i] = e.h;
                if (i == 0)
                {
                    e.py[0] = e.y;
                    continue;
                }
                if (phase == 0)
                {
                    if (t < half)
                    {
                        y = EaseUtils.Ease(EaseUtils.EaseType.easeOutSine, start, end, t / half);
                        t += dt;
                    }
                    else
                    {
                        y = end;
                        start = startPos;
                        phase = 1;
                        t = 0f;
                    }
                }
                else if (phase == 1)
                {
                    bool overCar = car != null && Math.Abs(e.px[i] - (car.x + car.vx * Sim.T[i])) <= (car.w + e.w) / 2;
                    if (t < half && !(overCar && y + off - e.h / 2 <= carTop))
                    {
                        y = EaseUtils.Ease(EaseUtils.EaseType.easeInSine, end, start, t / half);
                        t += dt;
                    }
                    else
                    {
                        if (overCar && t < half) start = carY + 20f;
                        y = start;
                        phase = 2;
                        wait = 7;
                    }
                }
                else if (--wait <= 0)
                {
                    phase = 0;
                    start = y;
                    t = 0f;
                }
                e.py[i] = y + off;
            }
            return true;
        }

        private static readonly int[] Peeks = { 0, 6, 12, 18, 24, 32, 40, 50, 60 };
        private static readonly Dictionary<Animator, List<Box>> groups = new Dictionary<Animator, List<Box>>();
        private static readonly Dictionary<Animator, Vector3> rootPrev = new Dictionary<Animator, Vector3>();
        private static readonly Dictionary<Animator, Vector3> rootNow = new Dictionary<Animator, Vector3>();
        private static readonly float[,] sx = new float[64, Peeks.Length], sy = new float[64, Peeks.Length], sw = new float[64, Peeks.Length], sh = new float[64, Peeks.Length];
        private static readonly bool[,] son = new bool[64, Peeks.Length];
        private static readonly Dictionary<Collider2D, Vector4[]> sliced = new Dictionary<Collider2D, Vector4[]>();

        private static Vector4 Union(Vector4[] ps)
        {
            if (ps.Length == 0) return new Vector4(1e6f, 1e6f, 1f, 1f);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (Vector4 p in ps)
            {
                x0 = Math.Min(x0, p.x - p.z / 2);
                x1 = Math.Max(x1, p.x + p.z / 2);
                y0 = Math.Min(y0, p.y - p.w / 2);
                y1 = Math.Max(y1, p.y + p.w / 2);
            }
            return new Vector4((x0 + x1) / 2, (y0 + y1) / 2, x1 - x0, y1 - y0);
        }

        public static void Animated(World w)
        {
            if (Session.Off("animpeek")) return;
            groups.Clear();
            rootNow.Clear();
            foreach (Box e in w.hazards)
            {
                e.peeked = false;
                if (e.exact || e.arming || e.Has(Kind.Projectile) || e.animator == null || e.piece && Session.Off("piecepeek")) continue;
                if (!groups.TryGetValue(e.animator, out var list)) groups[e.animator] = list = new List<Box>();
                if (list.Count < 64) list.Add(e);
            }
            bool mouseBodyLayer = w.level is MouseLevel && !Session.Off("mousebodylayer");
            foreach (var kv in groups)
            {
                try
                {
                    Peek(kv.Key, kv.Value, mouseBodyLayer);
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning("animpeek " + kv.Key.name + ": " + ex.Message);
                }
            }
            rootPrev.Clear();
            foreach (var kv in rootNow) rootPrev[kv.Key] = kv.Value;
        }

        private static void Peek(Animator an, List<Box> boxes, bool mouseBodyLayer)
        {
            if (an == null || !an.isActiveAndEnabled || an.runtimeAnimatorController == null) return;
            int layer = mouseBodyLayer && an.layerCount > 1 &&
                an.GetComponent<MouseLevelBrokenCanMouse>() != null ? 1 : 0;
            if (an.IsInTransition(layer)) return;
            AnimatorClipInfo[] clips = an.GetCurrentAnimatorClipInfo(layer);
            if (clips.Length == 0) return;
            AnimationClip clip = clips[0].clip;
            for (int i = 1; i < clips.Length; i++)
                if (clips[i].weight > clips[0].weight) clip = clips[i].clip;
            if (clip == null || clip.length <= 0f) return;
            AnimatorStateInfo st = an.GetCurrentAnimatorStateInfo(layer);
            float len = clip.length, rate = st.speed * st.speedMultiplier * an.speed, now = st.normalizedTime * len;
            bool loop = clip.isLooping;
            Transform root = an.transform;
            Vector3 rp = root.position;
            rootNow[an] = rp;
            Vector3 rv = rootPrev.TryGetValue(an, out Vector3 prev) ? (rp - prev) / (Session.Gap * Sim.Tick) : Vector3.zero;
            if (rv.magnitude > 3000f) rv = Vector3.zero;
            Co ic = Intent.Of(root);
            Transform[] ts = an.GetComponentsInChildren<Transform>();
            var lp = new Vector3[ts.Length];
            var lr = new Quaternion[ts.Length];
            var ls = new Vector3[ts.Length];
            for (int i = 0; i < ts.Length; i++)
            {
                lp[i] = ts[i].localPosition;
                lr[i] = ts[i].localRotation;
                ls[i] = ts[i].localScale;
            }
            Collider2D[] cols = an.GetComponentsInChildren<Collider2D>(true);
            var en = new bool[cols.Length];
            var size = new Vector2[cols.Length];
            var offs = new Vector2[cols.Length];
            for (int i = 0; i < cols.Length; i++)
            {
                en[i] = cols[i].enabled;
                offs[i] = cols[i].offset;
                if (cols[i] is BoxCollider2D bc) size[i] = bc.size;
            }
            bool sane = true;
            try
            {
                for (int k = 0; k < Peeks.Length; k++)
                {
                    float t = now + Peeks[k] * Sim.Tick * rate;
                    t = loop ? t % len : Math.Min(t, len);
                    clip.SampleAnimation(an.gameObject, t);
                    Physics2D.SyncTransforms();
                    sliced.Clear();
                    for (int j = 0; j < boxes.Count; j++)
                    {
                        Collider2D c = boxes[j].col;
                        bool on = c != null && c.enabled && c.gameObject.activeInHierarchy;
                        son[j, k] = on;
                        if (!on) continue;
                        if (boxes[j].piece)
                        {
                            if (!sliced.TryGetValue(c, out Vector4[] ps))
                            {
                                Shapes.Split(c);
                                sliced[c] = ps = Shapes.Pieces.ToArray();
                            }
                            Vector4 g = ps.Length == boxes[j].parts ? ps[boxes[j].part] : Union(ps);
                            sx[j, k] = g.x;
                            sy[j, k] = g.y;
                            sw[j, k] = g.z;
                            sh[j, k] = g.w;
                            continue;
                        }
                        Bounds b = World.ShapeBounds(c, out Bounds sb) ? sb : c.bounds;
                        sx[j, k] = b.center.x;
                        sy[j, k] = b.center.y;
                        sw[j, k] = b.size.x;
                        sh[j, k] = b.size.y;
                    }
                }
            }
            finally
            {
                for (int i = 0; i < ts.Length; i++)
                {
                    ts[i].localPosition = lp[i];
                    ts[i].localRotation = lr[i];
                    ts[i].localScale = ls[i];
                }
                for (int i = 0; i < cols.Length; i++)
                {
                    cols[i].enabled = en[i];
                    cols[i].offset = offs[i];
                    if (cols[i] is BoxCollider2D bc) bc.size = size[i];
                }
                Physics2D.SyncTransforms();
            }
            for (int j = 0; j < boxes.Count && sane; j++)
            {
                Box e = boxes[j];
                if (!son[j, 0]) continue;
                float bx = e.x - sx[j, 0], by = e.y - sy[j, 0];
                if (Math.Abs(bx) > 40f || Math.Abs(by) > 40f) continue;
                for (int i = 0; i < Sim.N; i++)
                {
                    int k = 1;
                    while (k < Peeks.Length - 1 && Peeks[k] < i) k++;
                    int a = k - 1;
                    float f = Peeks[k] == Peeks[a] ? 0f : (i - Peeks[a]) / (float)(Peeks[k] - Peeks[a]);
                    if (f > 1f) f = 1f;
                    int use = f < 0.5f ? a : k;
                    float mx = ic != null ? ic.x[i] - ic.x[0] : rv.x * Sim.T[i], my = ic != null ? ic.y[i] - ic.y[0] : rv.y * Sim.T[i];
                    if (!son[j, a] || !son[j, k])
                    {
                        bool live = son[j, use];
                        e.qx[i] = live ? sx[j, use] + bx + mx : 1e6f;
                        e.qy[i] = live ? sy[j, use] + by + my : 1e6f;
                        e.qw[i] = live ? sw[j, use] : 1f;
                        e.qh[i] = live ? sh[j, use] : 1f;
                        continue;
                    }
                    e.qx[i] = sx[j, a] + (sx[j, k] - sx[j, a]) * f + bx + mx;
                    e.qy[i] = sy[j, a] + (sy[j, k] - sy[j, a]) * f + by + my;
                    e.qw[i] = sw[j, a] + (sw[j, k] - sw[j, a]) * f;
                    e.qh[i] = sh[j, a] + (sh[j, k] - sh[j, a]) * f;
                }
                e.peeked = true;
                e.intent = ic != null;
                e.rootSpeed = rv.magnitude;
            }
        }

        private static readonly Dictionary<int, float> stopSeen = new Dictionary<int, float>();
        private static bool Yell(Box e, World w)
        {
            Component c = e.comp;
            int state = Convert.ToInt32(Get<object>(c, "state"));
            float launch = Get<float>(c, "launchSpeed"), stop = Get<float>(c, "stopTime"), track = Get<float>(c, "trackSpeed");
            float ease = Get<float>(c, "attackEaseTime"), speed = (float)Math.Sqrt(e.vx * e.vx + e.vy * e.vy), t;
            if (state == 0) t = e.tickOk && launch > 0f ? stop / Half * (float)Math.Asin(Mathf.Clamp01(1f - speed / launch)) : 0f;
            else if (state == 1)
            {
                if (!stopSeen.TryGetValue(e.id, out float s0)) stopSeen[e.id] = s0 = w.time;
                t = w.time - s0;
            }
            else t = track > 0f && speed < track ? ease / Half * (float)Math.Acos(Mathf.Clamp01(1f - speed / track)) : ease;
            if (stopSeen.Count > 256) stopSeen.Clear();
            Vector3 tp = c.transform.position;
            YellPath(e, w, state, t, e.x, e.y, Get<Vector2>(c, "direction"), launch, stop, Get<float>(c, "waitTime"), ease, track, 0, e.x - tp.x, e.y - tp.y);
            return true;
        }

        private const float Half = (float)(Math.PI / 2);

        private static void YellPath(Box e, World w, int state, float t, float x, float y, Vector2 dir, float launch, float stop, float wait,
                                     float ease, float track, int start, float offX, float offY)
        {
            e.aimOffX = offX;
            e.aimOffY = offY;
            e.aimAt = -1;
            float dist = 0f, dt = Sim.Tick;
            for (int i = 0; i < Sim.N; i++)
            {
                e.pw[i] = e.w;
                e.ph[i] = e.h;
                e.aimDist[i] = dist;
                if (i < start)
                {
                    e.px[i] = e.py[i] = 1e6f;
                    continue;
                }
                e.px[i] = x;
                e.py[i] = y;
                t += dt;
                float sp = 0f;
                if (state == 0)
                {
                    if (t < stop) sp = launch * (1f - (float)Math.Sin(t / stop * Half));
                    else
                    {
                        state = 1;
                        t = 0f;
                    }
                }
                else if (state == 1)
                {
                    if (t >= wait)
                    {
                        state = 2;
                        t = 0f;
                        e.aimAt = i + 1;
                        e.aimX0 = x;
                        e.aimY0 = y;
                    }
                }
                else sp = t < ease ? track * (1f - (float)Math.Cos(t / ease * Half)) : track;
                if (e.aimAt >= 0) dist += sp * dt;
                else
                {
                    x += dir.x * sp * dt;
                    y += dir.y * sp * dt;
                }
            }
            if (e.aimAt >= 0 && e.aimAt < Sim.N) AimAt(e, w.me.x, w.me.y);
            else e.aimAt = -1;
        }

        private static readonly List<Box> ghosts = new List<Box>();
        private static readonly int yellEnd = Animator.StringToHash("Yell_Anticipation_End");
        private static FlyingMermaidLevelMermaid mermaid;
        private static Level mermaidLevel;

        public static void Spawns(World w)
        {
            if (Session.Off("spawns")) return;
            ghostUsed = 0;
            Guard("MermaidYells", MermaidYells, w);
            Guard("SlimePunch", SlimePunch, w);
            Guard("BlimpDash", BlimpDash, w);
            Guard("TombstoneSmash", TombstoneSmash, w);
            Guard("OrbLasers", OrbLasers, w);
            Guard("SkeletonHands", SkeletonHands, w);
            Guard("DevilRam", DevilRam, w);
            Guard("ClapShots", ClapShots, w);
            Guard("RageShots", RageShots, w);
            Guard("Spiders", Spiders, w);
            Guard("SpiderLive", SpiderLive, w);
            Guard("BombBlasts", BombBlasts, w);
            Guard("Taurus", Taurus, w);
            Guard("ObeliskShots", ObeliskShots, w);
            Guard("BirdShots", BirdShots, w);
            Guard("MouseFlames", MouseFlames, w);
            Guard("Demons", Demons, w);
            Guard("HeliReturn", HeliReturn, w);
            Guard("FaceLunge", FaceLunge, w);
            Guard("DragonSoon", DragonSoon, w);
            if (w.level is SaltbakerLevel && !Session.Off("limecode")) Guard("LimesSoon", LimesSoon, w);
            if (w.level is AirplaneLevel airplane && !airplane.Rotating && !Session.Off("aceslaser"))
                Guard("AcesLasersSoon", AcesLasersSoon, w);
            if (Session.Switches.Contains("cardash-on")) Guard("ClownDash", ClownDash, w);
            if (w.level is ClownLevel && !Session.Off("coasterpath")) Guard("CoasterSoon", CoasterSoon, w);
            if (w.level is DicePalaceChipsLevel && !Session.Off("dicechips")) Guard("DiceChipsSoon", DiceChipsSoon, w);
            if (w.level is DicePalaceCigarLevel && !Session.Off("cigarteleport")) Guard("CigarReturn", CigarReturn, w);
            if (w.level is DicePalaceBoozeLevel && !Session.Off("boozetumbler")) Guard("TumblerSpray", TumblerSpray, w);
            if (w.level is MouseLevel && !Session.Off("mousecherry")) Guard("MouseCherryChildren", MouseCherryChildren, w);
            if (w.level is MouseLevel && !Session.Off("mousepaw")) Guard("CatPaws", CatPaws, w);
            if (w.level is DragonLevel && !Session.Off("dragontail")) Guard("DragonTailSoon", DragonTailSoon, w);
        }

        private static void Guard(string name, Action<World> f, World w)
        {
            try
            {
                f(w);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("spawns " + name + ": " + ex.Message);
            }
        }

        private static void LimesSoon(World w)
        {
            foreach (Co attack in Intent.Active)
            {
                if (attack.name != "limes_cr" || attack.pc != 1 || !attack.Fresh || attack.owner == null) continue;
                var p = attack.L<LevelProperties.Saltbaker.Limes>("p");
                var height = Get<PatternString>(attack.owner, "limeHeightString");
                if (p == null || height == null) continue;
                float delay = Math.Max(0f, attack.L<float>("delay") - attack.L<float>("delayTime"));
                if (attack.L<float>("attackTime") + delay > p.boomerangAttackDuration) continue;
                int start = (int)(delay / Sim.Tick) + 1;
                if (start >= Sim.N) continue;
                var pattern = Get<string[]>(height, "subPatternString");
                int next = height.GetSubStringIndex() + 1;
                string heightCode;
                if (pattern == null || pattern.Length == 0) continue;
                if (next < pattern.Length) heightCode = pattern[next];
                else
                {
                    var main = Get<string[]>(height, "mainPatternString");
                    if (main == null || main.Length == 0) continue;
                    heightCode = main[(height.GetMainStringIndex() + 1) % main.Length].Split(',')[0];
                }
                bool fromLeft = attack.L<bool>("side");
                float x = fromLeft ? w.left : w.right;
                float y = heightCode == "H" ? p.highStartY : p.lowStartY;
                float direction = fromLeft ? 1f : -1f;
                Box ghost = Zone(w, "(lime soon)", "SaltbakerLevelLime", x - 35f, x + 35f, y - 35f, y + 35f,
                    start, direction * p.straightSpeed);
                for (int i = start; i < Sim.N; i++)
                    if (direction * ghost.px[i] > p.distToTurn) ghost.py[i] = 1e6f;
            }
        }

        private static void AcesLasersSoon(World w)
        {
            foreach (Co attack in Intent.Active)
            {
                // During build-out the hitboxes can still be moving into position.
                // Resume points 2 and 3 are the hesitation and warning waits.
                if (attack.name != "fire_lasers_cr" || attack.owner == null || attack.pc < 2 || attack.pc > 3) continue;
                float wait = attack.WaitLeft;
                if (wait < 0f) continue;
                var settings = attack.L<LevelProperties.Airplane.Laser>("p");
                var indices = attack.L<List<int>>("lasers");
                Animator[] animators = Get<Animator[]>(attack.owner, "laserAnimator");
                if (settings == null || indices == null || animators == null) continue;
                float fire = wait + (attack.pc == 2 ? settings.warningTime : 0f);
                int start = (int)Math.Floor(fire / Sim.Tick);
                if (start >= Sim.N) continue;
                int end = Math.Min(Sim.N, (int)Math.Ceiling((fire + settings.laserDuration) / Sim.Tick));
                foreach (int index in indices)
                {
                    if (index < 0 || index >= animators.Length || animators[index] == null) continue;
                    foreach (var damage in animators[index].GetComponentsInChildren<BasicDamageDealingObject>(true))
                    {
                        var col = damage.GetComponent<Collider2D>();
                        if (col == null || col.enabled || !col.gameObject.activeInHierarchy ||
                            (World.Classify(col) & Kind.Hazard) == 0) continue;
                        Shapes.Split(col);
                        foreach (Vector4 piece in Shapes.Pieces)
                        {
                            Box ghost = Zone(w, "(laser soon)", "AirplaneLevelLeader", piece.x - piece.z / 2, piece.x + piece.z / 2,
                                piece.y - piece.w / 2, piece.y + piece.w / 2, start);
                            for (int i = end; i < Sim.N; i++) ghost.py[i] = 1e6f;
                        }
                    }
                }
            }
        }

        private static Box Zone(World w, string cls, string owner, float x0, float x1, float y0, float y1, int start, float vx = 0f, float lim0 = -1e9f, float lim1 = 1e9f, bool soft = false)
        {
            Box g = Ghost(ghostUsed++);
            g.soft = soft;
            g.cls = cls;
            g.owner = owner;
            g.aimAt = -1;
            g.aimMode = 0;
            g.kind = Kind.Hazard | Kind.Projectile;
            g.x = (x0 + x1) / 2;
            g.y = (y0 + y1) / 2;
            g.w = Math.Abs(x1 - x0);
            g.h = Math.Abs(y1 - y0);
            for (int i = 0; i < Sim.N; i++)
            {
                bool on = i >= start;
                float x = g.x + vx * Math.Max(0, i - start) * Sim.Tick;
                x = Mathf.Clamp(x, lim0 + g.w / 2, lim1 - g.w / 2);
                g.px[i] = on ? x : 1e6f;
                g.py[i] = on ? g.y : 1e6f;
                g.pw[i] = g.w;
                g.ph[i] = g.h;
            }
            w.hazards.Add(g);
            w.all.Add(g);
            return g;
        }

        private static readonly float[] gx = new float[Sim.N], gy = new float[Sim.N], gw = new float[Sim.N], gh = new float[Sim.N];

        private static Box Swept(World w, string cls, string owner, bool soft = false)
        {
            int f = 0;
            while (f < Sim.N - 1 && gy[f] >= 1e5f) f++;
            if (gy[f] >= 1e5f) return null;
            Box g = Ghost(ghostUsed++);
            g.soft = soft;
            g.cls = cls;
            g.owner = owner;
            g.aimAt = -1;
            g.aimMode = 0;
            g.kind = Kind.Hazard | Kind.Projectile;
            g.x = gx[f];
            g.y = gy[f];
            g.w = gw[f];
            g.h = gh[f];
            for (int i = 0; i < Sim.N; i++)
            {
                bool on = gy[i] < 1e5f;
                g.px[i] = on ? gx[i] : 1e6f;
                g.py[i] = on ? gy[i] : 1e6f;
                g.pw[i] = gw[i];
                g.ph[i] = gh[i];
            }
            w.hazards.Add(g);
            w.all.Add(g);
            return g;
        }

        private static void DevilRam(World w)
        {
            if (!(w.level is DevilLevel)) return;
            foreach (DevilLevelSittingDevil d in Actors<DevilLevelSittingDevil>(w.level, "sittingDevil"))
            {
                if (d == null || !d.isActiveAndEnabled) continue;
                Co cl = Session.Off("ramcode") ? null : Intent.Find(d, "clap_cr");
                if (cl != null)
                {
                    if (cl.pc != 1 && cl.pc != 2) continue;
                    object p = Intent.Val(d, "properties.CurrentState.clap");
                    float sp = Intent.F(p, "speed"), lo = Intent.F(p, "delay.min");
                    float left = cl.WaitLeft;
                    if (cl.pc == 1)
                    {
                        if (left < 0f) left = 0.3f;
                        left += lo;
                    }
                    if (left < 0f || sp <= 0f) continue;
                    foreach (DevilLevelDevilArm arm in d.GetComponentsInChildren<DevilLevelDevilArm>(true))
                    {
                        if (arm == null || arm.state != DevilLevelDevilArm.State.Idle) continue;
                        Collider2D c = arm.GetComponent<Collider2D>();
                        if (c == null || !World.ShapeBounds(c, out Bounds b)) continue;
                        float a = Intent.F(arm, "startX"), e = Intent.Val(arm, "endPos") is Transform t ? t.position.x : a, back = Moves.ArmBack(arm, 0f, sp);
                        for (int i = 0; i < Sim.N; i++)
                        {
                            float x = Moves.ArmX(i * Sim.Tick - left, a, e, sp, back);
                            gx[i] = b.center.x + x - a;
                            gy[i] = float.IsNaN(x) ? 1e6f : b.center.y;
                            gw[i] = b.size.x;
                            gh[i] = b.size.y;
                        }
                        Swept(w, "DevilLevelDevilArm", "DevilLevelDevilArm");
                    }
                    continue;
                }
                Animator an = d.GetComponent<Animator>();
                if (an == null) continue;
                bool ram = false;
                foreach (AnimatorClipInfo ci in an.GetCurrentAnimatorClipInfo(0))
                    if (ci.clip != null && ci.clip.name.IndexOf("Ram", StringComparison.OrdinalIgnoreCase) >= 0) ram = true;
                if (!ram) continue;
                object clap = HarmonyLib.Traverse.Create(d).Property("properties").Property("CurrentState").Field("clap").GetValue();
                object range = clap != null ? Get<object>(clap, "delay") : null;
                float delay = range != null ? Get<float>(range, "min") : 0.5f;
                AnimatorStateInfo st = an.GetCurrentAnimatorStateInfo(0);
                float wait = Math.Max(0f, (1f - st.normalizedTime) * st.length) + delay;
                int start = Math.Min(Sim.N - 1, Mathf.CeilToInt(wait / Sim.Tick));
                foreach (DevilLevelDevilArm arm in d.GetComponentsInChildren<DevilLevelDevilArm>(true))
                {
                    if (arm == null || Convert.ToInt32(Get<object>(arm, "state")) == 1) continue;
                    Transform end = Get<Transform>(arm, "endPos");
                    Collider2D c = arm.GetComponent<Collider2D>();
                    if (end == null || c == null || !World.ShapeBounds(c, out Bounds b)) continue;
                    float cx = b.center.x + (end.position.x - arm.transform.position.x);
                    Zone(w, "(ram soon)", "DevilLevelDevilArm", cx - b.size.x / 2, cx + b.size.x / 2, b.min.y, b.max.y, start);
                }
            }
        }

        private static bool BoxOf(Collider2D c, out Vector2 off, out Vector2 size)
        {
            off = size = Vector2.zero;
            if (c == null) return false;
            Vector3 sc = c.transform.lossyScale;
            if (c is BoxCollider2D b) size = new Vector2(b.size.x * Math.Abs(sc.x), b.size.y * Math.Abs(sc.y));
            else if (c is CircleCollider2D r) size = Vector2.one * r.radius * 2f * Math.Max(Math.Abs(sc.x), Math.Abs(sc.y));
            else return false;
            off = new Vector2(c.offset.x * sc.x, c.offset.y * sc.y);
            return true;
        }

        private static void Taurus(World w)
        {
            if (!(w.level is FlyingBlimpLevel) || Session.Off("tauruscode")) return;
            FlyingBlimpLevelBlimpLady h = UnityEngine.Object.FindObjectOfType<FlyingBlimpLevelBlimpLady>();
            Co tc = h != null ? Intent.Find(h, "taurus_cr") : null;
            if (tc == null || tc.pc < 1 || tc.pc > 3) return;
            Animator an = h.GetComponent<Animator>();
            AnimationClip clip = ClipNamed(an, "Taurus_Attack");
            if (clip == null) return;
            float left = tc.pc == 1 ? Intent.F(h, "waitLoopTime") - tc.L<float>("t") : 0f, at = tc.pc == 3 ? Moves.Playing(an, clip) : -1f;
            if (at >= 0f) left = -at / Math.Max(0.01f, an.speed);
            Vector4[] tr = Track(an, clip, "Taurus");
            if (tr == null) return;
            Co mc = Intent.Find(h, "move_cr");
            bool path = mc != null && mc.on;
            int k0 = Mathf.Clamp(Mathf.CeilToInt(left / Sim.Tick), 0, Sim.N - 1);
            Vector3 rp = h.transform.position;
            float ox = path ? mc.x[k0] - mc.x[0] : 0f, oy = path ? mc.y[k0] - mc.y[0] : 0f, flip = Math.Sign(h.transform.lossyScale.x) < 0 ? -1f : 1f, rate = Math.Max(0.01f, an.speed);
            for (int i = 0; i < Sim.N; i++)
            {
                float s = i * Sim.Tick - left;
                int k = Math.Min(tr.Length - 1, Mathf.FloorToInt(s * rate / Sim.Tick));
                bool on = s >= 0f && s * rate <= clip.length && k >= 0 && tr[k].y < 1e5f;
                gx[i] = on ? rp.x + ox + tr[k].x * flip : 0f;
                gy[i] = on ? rp.y + oy + tr[k].y : 1e6f;
                gw[i] = on ? tr[k].z : 0f;
                gh[i] = on ? tr[k].w : 0f;
            }
            Swept(w, "FlyingBlimpLevelBlimpLady", "FlyingBlimpLevelBlimpLady");
        }

        private static void ObeliskShots(World w)
        {
            if (!(w.level is FlyingGenieLevel) || Session.Off("obeliskcode")) return;
            float frame = Math.Max(1, Session.SampleEvery) * Sim.Tick;
            foreach (FlyingGenieLevelObelisk ob in UnityEngine.Object.FindObjectsOfType<FlyingGenieLevelObelisk>())
            {
                Co sc = ob != null && ob.isOn ? Intent.Find(ob, "shoot_cr") : null;
                if (sc == null || sc.pc < 1 || sc.pc > 3) continue;
                var blocks = Intent.Val(ob, "obeliskBlocks") as List<FlyingGenieLevelObeliskBlock>;
                string[] ang = sc.L<string[]>("anglePattern");
                object p = Intent.Val(ob, "properties");
                if (blocks == null || blocks.Count == 0 || ang == null || ang.Length == 0 || p == null) continue;
                float left = sc.pc == 1 ? sc.WaitLeft : 0f, speed = Intent.F(p, "obeliskShootSpeed"), move = Intent.F(p, "obeliskMovementSpeed");
                if (left < 0f) continue;
                int from = 0;
                if (sc.pc == 3) from = blocks.IndexOf(sc.L<FlyingGenieLevelObeliskBlock>("block")) + 1;
                float.TryParse(ang[Math.Min(sc.L<int>("angleIndex"), ang.Length - 1)], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float a);
                Vector2 v = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * speed;
                for (int b = Math.Max(0, from); b < blocks.Count; b++)
                {
                    FlyingGenieLevelObeliskBlock bl = blocks[b];
                    var proj = bl != null ? Intent.Val(bl, "projectile") as Component : null;
                    if (proj == null || !BoxOf(proj.GetComponent<Collider2D>(), out Vector2 co, out Vector2 cs)) continue;
                    float ts = left + (b - from + 1) * frame;
                    int k0 = Mathf.CeilToInt(ts / Sim.Tick);
                    if (k0 >= Sim.N) break;
                    Vector3 root = Intent.Val(bl, "rootPos") is Vector3 rp ? rp : Vector3.zero;
                    float sx = bl.transform.position.x + root.x - move * ts + co.x, sy = bl.transform.position.y + root.y + co.y;
                    for (int k = 0; k < Sim.N; k++)
                    {
                        float u = (k - k0) * Sim.Tick;
                        gx[k] = sx + v.x * u;
                        gy[k] = k < k0 ? 1e6f : sy + v.y * u;
                        gw[k] = cs.x;
                        gh[k] = cs.y;
                    }
                    Swept(w, "BasicProjectile", "FlyingGenieLevelObeliskBlock");
                }
            }
        }

        private static readonly List<float> birdTimes = new List<float>();

        private static void BirdShots(World w)
        {
            if (!(w.level is FlyingBirdLevel) || Session.Off("birdcode")) return;
            float lag = Math.Max(1, Session.SampleEvery) * Sim.Tick;
            foreach (FlyingBirdLevelSmallBird sb in UnityEngine.Object.FindObjectsOfType<FlyingBirdLevelSmallBird>())
            {
                Co sc = sb != null && sb.isActiveAndEnabled ? Intent.Find(sb, "shooting_cr") : null;
                if (sc == null) continue;
                float speed = Intent.F(sb, "properties.CurrentState.smallBird.shotSpeed");
                Animator an = sb.GetComponent<Animator>();
                float ev = Moves.Event(an, "ShootProjectile", out AnimationClip shoot), rate = an != null ? Math.Max(0.01f, an.speed) : 1f;
                var bp = Intent.Val(sb, "bulletPrefab") as Component;
                var root = Intent.Val(sb, "bulletRoot") as Transform;
                Collider2D pc = bp != null ? bp.GetComponentInChildren<Collider2D>(true) : null;
                if (speed <= 0f || root == null || !BoxOf(pc, out Vector2 co, out Vector2 cs)) continue;
                birdTimes.Clear();
                float now = Moves.Playing(an, shoot);
                if (ev >= 0f && now >= 0f && now < ev) birdTimes.Add((ev - now) / rate + lag);
                float left = sc.pc == 1 ? sc.WaitLeft : -1f;
                if (left >= 0f)
                {
                    bool right = Convert.ToInt32(Intent.Val(sb, "direction")) == (int)FlyingBirdLevelSmallBird.Direction.Right;
                    if (right != (w.me.x > sb.transform.position.x))
                    {
                        AnimationClip turn = ClipNamed(an, "Turn");
                        left += turn != null ? turn.length : 0.3f;
                    }
                    birdTimes.Add(left + Math.Max(0f, ev) / rate + lag);
                }
                Vector3 o = root.position;
                foreach (float t in birdTimes)
                {
                    int k0 = Mathf.CeilToInt(t / Sim.Tick);
                    if (k0 >= Sim.N) continue;
                    for (int k = 0; k < Sim.N; k++)
                    {
                        gx[k] = o.x;
                        gy[k] = k < k0 ? 1e6f : o.y;
                        gw[k] = cs.x;
                        gh[k] = cs.y;
                    }
                    Box g = Swept(w, "BasicProjectile", "FlyingBirdLevelSmallBird");
                    if (g == null) continue;
                    g.kind |= Kind.Pink;
                    for (int k = 0; k < Sim.N; k++) g.aimDist[k] = Math.Max(0, k - k0) * Sim.Tick * speed;
                    g.aimAt = k0;
                    g.aimX0 = o.x;
                    g.aimY0 = o.y;
                    g.aimOffX = g.aimOffY = 0f;
                    AimAt(g, w.me.x, w.me.y);
                }
            }
        }

        private static void MouseFlames(World w)
        {
            if (!(w.level is MouseLevel) || Session.Off("flamecode")) return;
            MouseLevelBrokenCanMouse m = UnityEngine.Object.FindObjectOfType<MouseLevelBrokenCanMouse>();
            Co mc = m != null && m.isActiveAndEnabled ? Intent.Find(m, "main_cr") : null;
            if (mc == null) return;
            if (!Session.Off("mouseflames"))
            {
                MouseFlamePath(w, m, mc);
                return;
            }
            if (mc.pc != 4 && mc.pc != 5) return;
            object p = mc.L<object>("p");
            float left = mc.WaitLeft;
            if (p == null || left < 0f) return;
            if (mc.pc == 4) left += Intent.F(p, "chargeTime");
            float loop = Intent.F(p, "loopTime");
            int k0 = Mathf.CeilToInt(left / Sim.Tick), k1 = k0 + Mathf.CeilToInt(loop / Sim.Tick);
            if (k0 >= Sim.N) return;
            foreach (string side in new[] { "leftFlame", "rightFlame" })
            {
                var f = Intent.Val(m, side) as Component;
                if (f == null || !BoxOf(f.GetComponent<BoxCollider2D>(), out Vector2 o, out Vector2 sz)) continue;
                Vector3 q = f.transform.position;
                for (int k = 0; k < Sim.N; k++)
                {
                    gx[k] = q.x + o.x;
                    gy[k] = k < k0 || k > k1 ? 1e6f : q.y + o.y;
                    gw[k] = sz.x;
                    gh[k] = sz.y;
                }
                Swept(w, "MouseLevelFlame", "MouseLevelBrokenCanMouse");
            }
        }

        private static void Splat(World w, DevilLevelSpiderHead head, float x, float y, float at, float aimOff)
        {
            Animator an = head.GetComponent<Animator>();
            AnimationClip clip = ClipNamed(an, "Fall_Splat");
            if (clip == null) return;
            Vector4[] tr = Track(an, clip);
            if (tr == null) return;
            float flip = Math.Sign(head.transform.lossyScale.x) < 0 ? -1f : 1f, rate = Math.Max(0.01f, an.speed);
            int k1 = Mathf.Max(0, Mathf.CeilToInt(at / Sim.Tick));
            if (k1 >= Sim.N) return;
            for (int k = 0; k < Sim.N; k++)
            {
                float s = k * Sim.Tick - at;
                int i = Math.Min(tr.Length - 1, Mathf.FloorToInt(s * rate / Sim.Tick));
                bool on = s >= 0f && s * rate <= clip.length && i >= 0 && tr[i].y < 1e5f;
                gx[k] = on ? x + tr[i].x * flip : 0f;
                gy[k] = on ? y + tr[i].y : 1e6f;
                gw[k] = on ? tr[i].z : 0f;
                gh[k] = on ? tr[i].w : 0f;
            }
            Box g = Swept(w, "DevilLevelSpiderHead", "DevilLevelSittingDevil");
            if (g == null || float.IsNaN(aimOff)) return;
            int f = 0;
            while (f < Sim.N - 1 && gy[f] >= 1e5f) f++;
            g.aimMode = 1;
            g.aimAt = f;
            g.aimOffX = aimOff;
            g.aimOffY = gx[f] - x;
        }

        private static void SpiderLive(World w)
        {
            if (!(w.level is DevilLevel) || Session.Off("spidercode")) return;
            foreach (DevilLevelSpiderHead head in UnityEngine.Object.FindObjectsOfType<DevilLevelSpiderHead>())
            {
                Co hc = Intent.Find(head, "attack_cr");
                if (hc == null || hc.pc != 1 && hc.pc != 2) continue;
                float y0 = hc.L<float>("startY"), dy = Intent.F(head, "moveDistanceY"), at;
                if (hc.pc == 1) at = Math.Max(0f, hc.L<float>("moveTime") - hc.L<float>("t"));
                else
                {
                    Animator an = head.GetComponent<Animator>();
                    float now = Moves.Playing(an, ClipNamed(an, "Fall_Splat"));
                    if (now < 0f) continue;
                    at = -now / Math.Max(0.01f, an.speed);
                }
                Splat(w, head, head.transform.position.x, y0 + dy, at, float.NaN);
            }
        }

        private static void Spiders(World w)
        {
            if (!(w.level is DevilLevel) || Session.Off("spidercode")) return;
            DevilLevelSittingDevil d = SittingDevil(w.level);
            Co sc = d != null ? Intent.Find(d, "spider_cr") : null;
            if (sc == null || sc.pc != 3) return;
            float left = sc.WaitLeft;
            var head = Intent.Val(d, "spiderHead") as DevilLevelSpiderHead;
            string[] offs = Intent.Val(d, "spiderOffsets") as string[];
            object p = sc.L<object>("p");
            if (left < 0f || head == null || offs == null || offs.Length == 0 || p == null) return;
            int idx = (Convert.ToInt32(Intent.Val(d, "spiderOffsetIndex")) + 1) % offs.Length;
            float off = float.TryParse(offs[idx], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float o) ? o : 0f;
            float dy = Intent.F(head, "moveDistanceY"), down = Intent.F(p, "downSpeed");
            if (down <= 0f || !BoxOf(head.GetComponent<CircleCollider2D>(), out Vector2 co, out Vector2 cs)) return;
            float y0 = head.transform.position.y, mt = Math.Abs(dy) / down;
            int k0 = Mathf.CeilToInt(left / Sim.Tick);
            if (k0 >= Sim.N) return;
            float x = Mathf.Clamp(w.me.x + off, -620f, 620f) + co.x;
            for (int k = 0; k < Sim.N; k++)
            {
                float s = (k - k0) * Sim.Tick;
                gx[k] = x;
                gy[k] = k < k0 ? 1e6f : y0 + co.y + dy * (float)Math.Sin(Math.Min(1f, s / mt) * Math.PI / 2);
                gw[k] = cs.x;
                gh[k] = cs.y;
            }
            Box g = Swept(w, "DevilLevelSpiderHead", "DevilLevelSittingDevil");
            if (g == null) return;
            g.aimMode = 1;
            g.aimAt = k0;
            g.aimOffX = off;
            g.aimOffY = co.x;
            Splat(w, head, Mathf.Clamp(w.me.x + off, -620f, 620f), y0 + dy, (k0 * Sim.Tick + mt), off);
        }

        private static void Demons(World w)
        {
            if (!(w.level is DevilLevel) || Session.Off("demoncode") || CupheadLevelCamera.Current == null) return;
            Rect cam = CupheadLevelCamera.Current.CalculateContainsBounds(new Vector2(150f, 150f));
            foreach (DevilLevelDemon dm in UnityEngine.Object.FindObjectsOfType<DevilLevelDemon>())
            {
                Co dc = Intent.Find(dm, "demonMovement_cr");
                if (dc == null || dc.pc != 1 && dc.pc != 2) continue;
                float speed = Intent.F(dm, "speed"), dir = Intent.F(dm, "frontDirection"), left;
                if (dc.pc == 2) left = dc.WaitLeft;
                else
                {
                    Vector3 bd = dc.L<Vector3>("backDirection"), pos = dm.transform.position;
                    float tx = bd.x > 1e-4f ? (cam.xMax - pos.x) / bd.x : bd.x < -1e-4f ? (cam.xMin - pos.x) / bd.x : float.MaxValue;
                    float ty = bd.y > 1e-4f ? (cam.yMax - pos.y) / bd.y : bd.y < -1e-4f ? (cam.yMin - pos.y) / bd.y : float.MaxValue;
                    left = Math.Max(0f, Math.Min(tx, ty)) / Math.Max(1f, speed) + Intent.F(dm, "frontWaitTime");
                }
                if (left < 0f || speed <= 0f || !(Intent.Val(dm, "FrontSpawn") is Vector3 fs)) continue;
                Collider2D c = Intent.Val(dm, "collider2d") as Collider2D;
                if (c == null || !(c is BoxCollider2D b)) continue;
                int k0 = Mathf.CeilToInt(left / Sim.Tick);
                if (k0 >= Sim.N) continue;
                for (int k = 0; k < Sim.N; k++)
                {
                    gx[k] = fs.x - dir * b.offset.x + dir * speed * (k - k0) * Sim.Tick;
                    gy[k] = k < k0 ? 1e6f : fs.y + b.offset.y;
                    gw[k] = b.size.x;
                    gh[k] = b.size.y;
                }
                Swept(w, "DevilLevelDemon", "DevilLevelDemon");
            }
        }

        private static void RageShots(World w)
        {
            if (!(w.level is FrogsLevel) || Session.Off("ragecode")) return;
            FrogsLevelShort f = UnityEngine.Object.FindObjectOfType<FrogsLevelShort>();
            Co rc = f != null ? Intent.Find(f, "rage_cr") : null;
            if (rc == null || rc.pc < 2 || rc.pc > 4) return;
            object p = rc.L<object>("p");
            Transform[] roots = Intent.Val(f, "rageRoots") as Transform[];
            float left = rc.WaitLeft, delay = Intent.F(p, "shotDelay"), speed = Intent.F(p, "shotSpeed");
            if (p == null || roots == null || roots.Length == 0 || left < 0f || delay <= 0f) return;
            AnimationClip ant = ClipNamed(f.GetComponent<Animator>(), "anticipate_end");
            if (rc.pc == 2) left += (ant != null ? ant.length : 0.3f) + delay;
            else if (rc.pc == 3) left += delay;
            int count = rc.pc == 4 ? rc.L<int>("shotCount") : Intent.Val(p, "shotCount") is int sc ? sc : 0, root = rc.pc == 4 ? rc.L<int>("root") : 0;
            float vx = speed * (Convert.ToInt32(Intent.Val(f, "direction")) != (int)FrogsLevelShort.Direction.Left ? 1f : -1f);
            for (int n = 0; n < count; n++, root = (root + 1) % roots.Length)
            {
                int k0 = Mathf.CeilToInt((left + n * delay) / Sim.Tick);
                if (k0 >= Sim.N) break;
                Vector3 o = roots[root].position;
                for (int k = 0; k < Sim.N; k++)
                {
                    gw[k] = gh[k] = 70f;
                    gx[k] = o.x + vx * (k - k0 + 1) * Sim.Tick;
                    gy[k] = k < k0 ? 1e6f : o.y;
                }
                Swept(w, "FrogsLevelShortRageBullet", "FrogsLevelShort");
            }
        }

        private static readonly List<Vector2> shots = new List<Vector2>();

        private static void ClapShots(World w)
        {
            if (!(w.level is FrogsLevel) || Session.Off("clapcode")) return;
            FrogsLevelShort f = UnityEngine.Object.FindObjectOfType<FrogsLevelShort>();
            Co cc = f != null ? Intent.Find(f, "clap_cr") : null;
            if (cc == null || cc.pc < 1 || cc.pc > 4) return;
            KeyValue[] pat = cc.L<KeyValue[]>("pattern");
            float left = cc.WaitLeft;
            if (pat == null || left < 0f && cc.pc != 2) return;
            Animator an = f.GetComponent<Animator>();
            float ev = Moves.Event(an, "ShootClap", out AnimationClip _);
            if (ev < 0f) ev = 0.125f;
            AnimationClip endClip = ClipNamed(an, "clap_end");
            float endLen = endClip != null ? endClip.length : 1.2f, lag = Math.Max(1, Session.SampleEvery) * Sim.Tick, horizon = Sim.N * Sim.Tick;
            int i = cc.L<int>("i"), ii = cc.L<int>("ii"), dir = Convert.ToInt32(Intent.Val(f, "clapDirection"));
            float t = 0f;
            shots.Clear();
            if (cc.pc == 1) t = left;
            else if (cc.pc == 3)
            {
                bool last = i >= pat.Length - 1 && i >= 0 && ii >= pat[Math.Min(i, pat.Length - 1)].value - 1;
                if (!last && 0.5f - left < ev) shots.Add(new Vector2(ev - (0.5f - left) + lag, dir));
                t = left;
                ii++;
            }
            else if (cc.pc == 4)
            {
                t = left;
                i++;
                ii = 0;
            }
            else
            {
                float now = Moves.Playing(an, endClip);
                if (now >= 0f && now < ev) shots.Add(new Vector2(ev - now + lag, dir));
                i = pat.Length;
            }
            for (; i < pat.Length && t < horizon; i++, ii = 0)
            {
                if (pat[i].key != "S")
                {
                    t += pat[i].value;
                    continue;
                }
                for (; ii < pat[i].value && t < horizon; ii++)
                {
                    dir = 1 - dir;
                    shots.Add(new Vector2(t + ev + lag, dir));
                    t += i >= pat.Length - 1 && ii >= pat[i].value - 1 ? endLen + 0.5f : 0.5f;
                }
            }
            if (shots.Count == 0) return;
            Transform root = Intent.Val(f, "clapRoot") as Transform;
            if (root == null) return;
            Vector2 v = root.right * Intent.F(f, "clapProperties.bulletSpeed");
            float vx = Convert.ToInt32(Intent.Val(f, "direction")) != (int)FrogsLevelShort.Direction.Right ? -v.x : v.x, ground = Level.Current.Ground;
            foreach (Vector2 sh in shots)
            {
                int k0 = Mathf.CeilToInt(sh.x / Sim.Tick);
                if (k0 >= Sim.N) continue;
                bool up = sh.y < 0.5f;
                float x = root.position.x, y = root.position.y, vy = up ? v.y : -v.y;
                for (int k = 0; k < Sim.N; k++)
                {
                    gw[k] = gh[k] = 80f;
                    if (k < k0 || x > 680f)
                    {
                        gx[k] = 0f;
                        gy[k] = 1e6f;
                        continue;
                    }
                    if (up && y >= 360f)
                    {
                        up = false;
                        vy = -v.y;
                    }
                    else if (!up && y <= ground)
                    {
                        up = true;
                        vy = v.y;
                    }
                    x += vx * Sim.Tick;
                    y += vy * Sim.Tick;
                    gx[k] = x;
                    gy[k] = y;
                }
                Swept(w, "FrogsLevelShortClapBullet", "FrogsLevelShort");
            }
        }

        private static readonly Dictionary<string, Vector4[]> tracks = new Dictionary<string, Vector4[]>();
        private static readonly HashSet<string> duds = new HashSet<string>();

        private static Vector4[] Track(Animator an, AnimationClip clip, string only = null)
        {
            string key = clip.GetInstanceID() + "|" + only;
            if (tracks.TryGetValue(key, out Vector4[] r)) return r;
            if (!an.gameObject.activeInHierarchy) return null;
            Transform root = an.transform;
            Vector3 rp = root.position;
            float flip = Math.Sign(root.lossyScale.x) < 0 ? -1f : 1f;
            Transform[] ts = an.GetComponentsInChildren<Transform>();
            var lp = new Vector3[ts.Length];
            var lr = new Quaternion[ts.Length];
            var ls = new Vector3[ts.Length];
            for (int i = 0; i < ts.Length; i++)
            {
                lp[i] = ts[i].localPosition;
                lr[i] = ts[i].localRotation;
                ls[i] = ts[i].localScale;
            }
            Collider2D[] cols = an.GetComponentsInChildren<Collider2D>(true);
            var en = new bool[cols.Length];
            var offs = new Vector2[cols.Length];
            var size = new Vector2[cols.Length];
            var rad = new float[cols.Length];
            for (int i = 0; i < cols.Length; i++)
            {
                en[i] = cols[i].enabled;
                offs[i] = cols[i].offset;
                if (cols[i] is BoxCollider2D bc) size[i] = bc.size;
                if (cols[i] is CircleCollider2D cc) rad[i] = cc.radius;
            }
            int n = Math.Max(1, Mathf.CeilToInt(clip.length / Sim.Tick) + 1);
            r = new Vector4[n];
            try
            {
                for (int k = 0; k < n; k++)
                {
                    clip.SampleAnimation(an.gameObject, Math.Min(k * Sim.Tick, clip.length));
                    float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                    foreach (Collider2D c in cols)
                    {
                        if (c == null || !c.enabled || !c.gameObject.activeInHierarchy || only != null && c.name.IndexOf(only, StringComparison.OrdinalIgnoreCase) < 0 ||
                            (World.Classify(c) & Kind.Hazard) == 0 || !World.ShapeBounds(c, out Bounds b)) continue;
                        x0 = Math.Min(x0, b.min.x - rp.x);
                        x1 = Math.Max(x1, b.max.x - rp.x);
                        y0 = Math.Min(y0, b.min.y - rp.y);
                        y1 = Math.Max(y1, b.max.y - rp.y);
                    }
                    r[k] = x0 > x1 ? new Vector4(0f, 1e6f, 0f, 0f) : new Vector4((x0 + x1) / 2 * flip, (y0 + y1) / 2, x1 - x0, y1 - y0);
                }
            }
            finally
            {
                for (int i = 0; i < ts.Length; i++)
                {
                    ts[i].localPosition = lp[i];
                    ts[i].localRotation = lr[i];
                    ts[i].localScale = ls[i];
                }
                for (int i = 0; i < cols.Length; i++)
                {
                    cols[i].enabled = en[i];
                    cols[i].offset = offs[i];
                    if (cols[i] is BoxCollider2D bc) bc.size = size[i];
                    if (cols[i] is CircleCollider2D cc) cc.radius = rad[i];
                }
                Physics2D.SyncTransforms();
            }
            bool any = false;
            foreach (Vector4 v in r) any |= v.y < 1e5f;
            if (any) tracks[key] = r;
            return r;
        }

        private static AnimationClip ClipNamed(Animator an, string name)
        {
            if (an == null || an.runtimeAnimatorController == null) return null;
            foreach (AnimationClip k in an.runtimeAnimatorController.animationClips)
                if (k != null && k.name.EndsWith(name, StringComparison.OrdinalIgnoreCase)) return k;
            return null;
        }

        private static bool Slaps(World w)
        {
            TrainLevelSkeleton sk = UnityEngine.Object.FindObjectOfType<TrainLevelSkeleton>();
            Co lc = sk == null || Session.Off("slapcode") ? null : Intent.Find(sk, "loop_cr");
            if (lc == null) return false;
            if (lc.pc < 1 || lc.pc > 3) return true;
            float left = lc.pc == 3 ? lc.pcSince - w.time : lc.WaitLeft;
            if (lc.pc == 1) left = (left < 0f ? 0.3f : left) + lc.L<float>("attackDelay");
            float hold = Intent.F(sk, "properties.CurrentState.skeleton.slapHoldTime");
            if (left < 0f && lc.pc != 3) return true;
            foreach (string side in new[] { "leftHand", "rightHand" })
            {
                var hand = Intent.Val(sk, side) as TrainLevelSkeletonHand;
                Animator an = hand != null ? hand.GetComponent<Animator>() : null;
                AnimationClip clip = ClipNamed(an, "Slap");
                if (clip == null) continue;
                Vector4[] tr = Track(an, clip);
                if (tr == null) continue;
                float rate = Math.Max(0.01f, an.speed), flip = Math.Sign(hand.transform.lossyScale.x) < 0 ? -1f : 1f;
                float at = Moves.Playing(an, clip);
                if (lc.pc == 3 && at >= 0f) left = -at / rate;
                Vector3 rp = hand.transform.position;
                for (int i = 0; i < Sim.N; i++)
                {
                    float s = i * Sim.Tick - left;
                    int k = Math.Min(tr.Length - 1, Mathf.FloorToInt(s * rate / Sim.Tick));
                    bool on = s >= 0f && s <= hold + 0.1f && tr[k].y < 1e5f;
                    gx[i] = on ? rp.x + tr[k].x * flip : 0f;
                    gy[i] = on ? rp.y + tr[k].y : 1e6f;
                    gw[i] = on ? tr[k].z : 0f;
                    gh[i] = on ? tr[k].w : 0f;
                }
                Swept(w, "TrainLevelSkeletonHand", "TrainLevelSkeletonHand");
            }
            return true;
        }

        private static void SkeletonHands(World w)
        {
            if (!(w.level is TrainLevel) || Slaps(w)) return;
            foreach (TrainLevelSkeletonHand s in UnityEngine.Object.FindObjectsOfType<TrainLevelSkeletonHand>())
            {
                if (s == null || !s.isActiveAndEnabled) continue;
                Animator an = s.GetComponent<Animator>();
                if (an == null || an.runtimeAnimatorController == null) continue;
                bool skip = false;
                foreach (AnimatorClipInfo ci in an.GetCurrentAnimatorClipInfo(0))
                    if (ci.clip != null && (ci.clip.name.IndexOf("Out", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                            ci.clip.name.IndexOf("Slap", StringComparison.OrdinalIgnoreCase) >= 0)) skip = true;
                if (skip) continue;
                Rect r = Rect.zero;
                bool any = false;
                foreach (AnimationClip clip in an.runtimeAnimatorController.animationClips)
                {
                    if (clip == null || clip.name.IndexOf("Slap", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Rect c = ClipReach(an, clip, false);
                    if (c.width <= 0f) continue;
                    r = any ? Rect.MinMaxRect(Math.Min(r.xMin, c.xMin), Math.Min(r.yMin, c.yMin), Math.Max(r.xMax, c.xMax), Math.Max(r.yMax, c.yMax)) : c;
                    any = true;
                }
                if (!any) continue;
                Vector3 root = s.transform.position;
                Zone(w, "(slap soon)", "TrainLevelSkeleton", root.x + r.xMin, root.x + r.xMax, root.y + r.yMin, root.y + r.yMax, 6, soft: true);
            }
        }

        private static void OrbLasers(World w)
        {
            if (!(w.level is RobotLevel)) return;
            foreach (RobotLevelOrb orb in UnityEngine.Object.FindObjectsOfType<RobotLevelOrb>())
            {
                if (orb == null || !orb.isActiveAndEnabled || orb.dead || !Get<bool>(orb, "activeShields")) continue;
                GameObject lasers = Get<GameObject>(orb, "lasers");
                if (lasers == null || lasers.activeInHierarchy) continue;
                Box ob = w.hazards.Find(e => e.comp == orb);
                float vx = ob != null ? ob.vx : 0f;
                foreach (Collider2D c in lasers.GetComponentsInChildren<Collider2D>(true))
                {
                    if (c == null || !World.ShapeBounds(c, out Bounds b)) continue;
                    Zone(w, "(orb laser soon)", "RobotLevelOrb", b.min.x, b.max.x, b.min.y, b.max.y, 0, vx);
                }
            }
        }

        private static void TombstoneSmash(World w)
        {
            if (!(w.level is SlimeLevel)) return;
            foreach (SlimeLevelTombstone s in Actors<SlimeLevelTombstone>(w.level, "tombStone"))
            {
                if (s == null || !s.isActiveAndEnabled) continue;
                Animator an = s.GetComponent<Animator>();
                if (an == null || an.runtimeAnimatorController == null) continue;
                AnimatorClipInfo[] now = an.GetCurrentAnimatorClipInfo(0);
                bool winding = false;
                foreach (AnimatorClipInfo ci in now)
                    if (ci.clip != null && ci.clip.name.IndexOf("Smash", StringComparison.OrdinalIgnoreCase) >= 0) winding = true;
                if (!winding && !Get<bool>(s, "wantsToSmash")) continue;
                Rect r = Rect.zero;
                bool any = false;
                foreach (AnimationClip clip in an.runtimeAnimatorController.animationClips)
                {
                    if (clip == null || clip.name.IndexOf("Smash", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Rect c = ClipReach(an, clip, false);
                    if (c.width <= 0f) continue;
                    r = any ? Rect.MinMaxRect(Math.Min(r.xMin, c.xMin), Math.Min(r.yMin, c.yMin), Math.Max(r.xMax, c.xMax), Math.Max(r.yMax, c.yMax)) : c;
                    any = true;
                }
                if (!any) continue;
                Vector3 root = s.transform.position;
                Zone(w, "(smash soon)", "SlimeLevelTombstone", root.x + r.xMin, root.x + r.xMax, root.y + r.yMin, root.y + r.yMax, winding ? 0 : 12);
            }
        }

        private static void BlimpDash(World w)
        {
            if (!(w.level is FlyingBlimpLevel)) return;
            foreach (FlyingBlimpLevelBlimpLady s in UnityEngine.Object.FindObjectsOfType<FlyingBlimpLevelBlimpLady>())
            {
                if (s == null || !s.isActiveAndEnabled || Convert.ToInt32(HarmonyLib.Traverse.Create(s).Property("state").GetValue()) != 2) continue;
                Collider2D c = s.GetComponent<Collider2D>();
                if (c == null || s.transform.position.x < -1280f) continue;
                Bounds b = c.bounds;
                Zone(w, "(dash row)", "FlyingBlimpLevelBlimpLady", w.left - 400f, b.max.x, b.min.y - 15f, b.max.y + 15f, 0);
            }
        }

        private static readonly int clownDashStart = Animator.StringToHash("Dash_Start");

        private static void DragonTailSoon(World w)
        {
            foreach (Co move in Intent.Active)
            {
                if (!(move.owner is DragonLevelTail tail) || tail == null || !move.on) continue;
                var child = Get<CollisionChild>(tail, "childCollider");
                Collider2D collider = child != null ? child.GetComponent<Collider2D>() : null;
                if (collider == null || !collider.enabled || w.hazards.Exists(e => e.col == collider)) continue;
                Bounds bounds = collider.bounds;
                float initialY = move.y[0];
                for (int i = 0; i < Sim.N; i++)
                {
                    float y = bounds.center.y + move.y[i] - initialY;
                    gx[i] = bounds.center.x;
                    gy[i] = y + bounds.extents.y >= w.pitY ? y : 1e6f;
                    gw[i] = bounds.size.x;
                    gh[i] = bounds.size.y;
                }
                Swept(w, "DragonLevelTail", "DragonLevelTail");
            }
        }

        private static void CatPaws(World w)
        {
            var cat = Get<MouseLevelCat>(w.level, "cat");
            if (cat == null || cat.state != MouseLevelCat.State.Claw) return;
            foreach (string side in new[] { "leftPaw", "rightPaw" })
            {
                var paw = Get<MouseLevelCatPaw>(cat, side);
                if (paw == null || paw.state != MouseLevelCatPaw.State.Attack) continue;
                Animator animator = paw.GetComponent<Animator>();
                AnimationClip windup = ClipNamed(animator, "paw_attack_start");
                float playing = Moves.Playing(animator, windup);
                if (playing < 0f)
                {
                    windup = ClipNamed(animator, "paw_attack_main");
                    playing = Moves.Playing(animator, windup);
                }
                if (playing < 0f || windup == null) continue;
                float rate = Math.Max(0.01f, animator.speed);
                float wait = Math.Max(0f, (windup.length - playing) / rate);
                if (wait > Sim.T[Sim.N - 1]) continue;
                var p = Get<LevelProperties.Mouse.Claw>(paw, "properties");
                AnimationClip hit = ClipNamed(animator, "paw_attack_hit");
                Vector4[] track = hit != null ? Track(animator, hit, "Collider") : null;
                if (p == null || track == null) continue;
                Vector3 pos = paw.transform.position;
                Transform parent = paw.transform.parent;
                float direction = parent != null ? parent.TransformVector(Vector3.right).x : 1f;
                pos.x += direction * p.moveSpeed * wait;
                float flip = Mathf.Sign(paw.transform.lossyScale.x);
                for (int i = 0; i < Sim.N; i++)
                {
                    float time = Sim.T[i] - wait;
                    int frame = Math.Min(track.Length - 1, Math.Max(0, Mathf.FloorToInt(time * rate / Sim.Tick)));
                    Vector4 pose = track[frame];
                    bool on = time >= 0f && time <= p.holdGroundTime && pose.y < 1e5f;
                    gx[i] = pos.x + pose.x * flip;
                    gy[i] = on ? pos.y + pose.y : 1e6f;
                    gw[i] = pose.z;
                    gh[i] = pose.w;
                }
                Swept(w, "(cat paw)", "MouseLevelCatPaw");
            }
        }

        private static void MouseCherryChildren(World w)
        {
            int count = w.hazards.Count;
            for (int j = 0; j < count; j++)
            {
                Box e = w.hazards[j];
                if (!(e.comp is MouseLevelCherryBombProjectile bomb) || bomb == null || e.piece && e.part != 0) continue;
                Animator animator = bomb.GetComponent<Animator>();
                float eventAt = Moves.Event(animator, "SpawnChildren", out AnimationClip clip);
                if (eventAt < 0f) continue;
                Vector3 pos = bomb.transform.position;
                int land = 0;
                var state = Get<MouseLevelCherryBombProjectile.State>(bomb, "state");
                if (state == MouseLevelCherryBombProjectile.State.Moving)
                {
                    Vector2 velocity = Get<Vector2>(bomb, "velocity");
                    float gravity = Get<float>(bomb, "gravity");
                    float floor = w.ground + 60f;
                    while (land < Sim.N && pos.y >= floor)
                    {
                        pos += (Vector3)(velocity * Sim.Tick);
                        velocity.y -= gravity * Sim.Tick;
                        land++;
                    }
                }
                else if (state == MouseLevelCherryBombProjectile.State.Dead)
                {
                    float current = Moves.Playing(animator, clip);
                    if (current > eventAt) continue;
                    eventAt -= Math.Max(0f, current);
                }
                else continue;
                int tick = land + Mathf.CeilToInt(eventAt / (Math.Max(0.01f, animator.speed) * Sim.Tick));
                if (tick >= Sim.N) continue;
                BasicProjectile child = Get<BasicProjectile>(bomb, "childProjectile");
                var collider = child != null ? child.GetComponent<BoxCollider2D>() : null;
                if (collider == null) continue;
                float speed = Get<float>(bomb, "childSpeed");
                Vector2 half = collider.size * 0.3f;
                float y = pos.y - 40f;
                Zone(w, "(cherry fragment)", "MouseLevelCherryBombProjectile",
                    pos.x - half.x, pos.x + half.x, y - half.y, y + half.y, tick, speed);
                Zone(w, "(cherry fragment)", "MouseLevelCherryBombProjectile",
                    pos.x - half.x, pos.x + half.x, y - half.y, y + half.y, tick, -speed);
            }
        }

        private static void TumblerSpray(World w)
        {
            Box body = w.shootable.Find(e => e.comp is DicePalaceBoozeLevelTumbler);
            if (body == null) return;
            Animator animator = body.comp.GetComponent<Animator>();
            float activate = Moves.Event(animator, "EnableSpray", out AnimationClip windup);
            float current = Moves.Playing(animator, windup);
            if (current < 0f || activate < current) return;
            float rate = Math.Max(0.01f, animator.speed), wait = (activate - current) / rate;
            if (wait > Sim.T[Sim.N - 1]) return;
            AnimationClip clip = ClipNamed(animator, "Attack_Spray");
            Vector4[] track = clip != null ? Track(animator, clip, "Spray") : null;
            if (track == null) return;
            Vector3 pos = animator.transform.position;
            float facing = Mathf.Sign(animator.transform.lossyScale.x);
            for (int i = 0; i < Sim.N; i++)
            {
                float t = (Sim.T[i] - wait) * rate;
                int frame = Mathf.FloorToInt(t / Sim.Tick);
                bool active = frame >= 0 && frame < track.Length && track[frame].y < 1e5f;
                Vector4 pose = active ? track[frame] : default(Vector4);
                gx[i] = pos.x + pose.x * facing;
                gy[i] = active ? pos.y + pose.y : 1e6f;
                gw[i] = pose.z;
                gh[i] = pose.w;
            }
            Swept(w, "(tumbler spray)", "DicePalaceBoozeLevelTumbler");
        }

        private static void CigarReturn(World w)
        {
            foreach (Co teleport in Intent.Active)
            {
                if (!(teleport.owner is DicePalaceCigarLevelCigar cigar) || cigar == null ||
                    teleport.name != "finish_teleport_cr" || teleport.pc != 1) continue;
                float wait = teleport.WaitLeft;
                if (wait < 0f || wait > Sim.T[Sim.N - 1]) continue;
                int start = Mathf.CeilToInt(wait / Sim.Tick);
                foreach (Collider2D col in cigar.GetComponentsInChildren<Collider2D>())
                {
                    if (col.enabled || (World.Classify(col) & Kind.Hazard) == 0 ||
                        !World.ShapeBounds(col, out Bounds bounds)) continue;
                    Zone(w, "(cigar return)", "DicePalaceCigarLevelCigar", bounds.min.x, bounds.max.x,
                        bounds.min.y, bounds.max.y, start);
                }
            }
        }

        private static void DiceChipsSoon(World w)
        {
            foreach (Co attack in Intent.Active)
            {
                if (!(attack.owner is DicePalaceChipsLevelChips chips) || chips == null ||
                    attack.name != "chipAttack_cr" || attack.pc != 6) continue;
                float wait = attack.WaitLeft;
                if (wait < 0f || wait > Sim.T[Sim.N - 1]) continue;
                string[] pattern = attack.L<string[]>("currentAttackChips");
                int next = attack.L<int>("i") + 1;
                var p = Intent.Val(chips, "properties.CurrentState.chips") as LevelProperties.DicePalaceChips.Chips;
                if (pattern == null || next >= pattern.Length || p == null) continue;
                bool right = attack.L<int>("dir") == 1;
                float start = Get<float>(chips, right ? "leftScreenXPos" : "rightScreenXPos");
                float end = Get<float>(chips, right ? "rightScreenXPos" : "leftScreenXPos");
                if (Get<bool>(chips, "firstTimeMoving")) start = Get<float>(chips, "rightScreenXPosStart");
                float speed = Math.Abs(end - start) * p.chipSpeedMultiplier * chips.GetComponent<Animator>().speed;
                foreach (string instruction in pattern[next].Split('-'))
                {
                    if (instruction.StartsWith("D"))
                    {
                        wait += Parser.FloatParse(instruction.Substring(1));
                        continue;
                    }
                    int tick = Mathf.CeilToInt(wait / Sim.Tick);
                    int index = Parser.IntParse(instruction) - 1;
                    if (tick >= Sim.N || index < 0 || index >= chips.transform.childCount) break;
                    Transform chip = chips.transform.GetChild(index);
                    Collider2D col = chip.GetComponent<Collider2D>();
                    if (col == null || !col.enabled) continue;
                    Bounds bounds = col.bounds;
                    float offset = bounds.center.x - chip.position.x;
                    Box ghost = Zone(w, "(chip soon)", "DicePalaceChipsLevelChips",
                        start + offset - bounds.extents.x, start + offset + bounds.extents.x, bounds.min.y, bounds.max.y, tick);
                    for (int i = tick; i < Sim.N; i++)
                        ghost.px[i] = Mathf.MoveTowards(start, end, speed * Sim.T[i - tick]) + offset;
                }
            }
        }

        private static void CoasterSoon(World w)
        {
            foreach (Co move in Intent.Active)
            {
                if (!(move.owner is ClownLevelCoaster coaster) || coaster == null ||
                    move.name != "move_coaster_front_cr" || Intent.Of(coaster.transform) != move) continue;
                Collider2D col = coaster.GetComponent<Collider2D>();
                if (col == null || !col.enabled || w.hazards.Exists(e => e.col == col)) continue;
                // The front car can reach the player before the camera query starts tracking it.
                Bounds bounds = col.bounds;
                float travel = move.x[Sim.N - 1] - move.x[0];
                if (bounds.min.x + travel > w.right + w.me.w || bounds.max.x < w.left) continue;
                Shapes.Split(col);
                foreach (Vector4 piece in Shapes.Pieces)
                {
                    Box ghost = Zone(w, "ClownLevelCoaster", "ClownLevelCoaster",
                        piece.x - piece.z / 2f, piece.x + piece.z / 2f,
                        piece.y - piece.w / 2f, piece.y + piece.w / 2f, 0);
                    for (int i = 0; i < Sim.N; i++) ghost.px[i] += move.x[i] - move.x[0];
                }
            }
        }

        private static void MouseFlamePath(World w, MouseLevelBrokenCanMouse mouse, Co attack)
        {
            var p = attack.L<LevelProperties.Mouse.BrokenCanFlame>("p");
            float wait = attack.WaitLeft;
            if (p == null || wait < 0f || attack.pc < 1 || attack.pc > 5) return;
            if (attack.pc <= 2 && attack.L<string>("instruction") == "BF") return;
            float chargeLeft = wait;
            if (attack.pc != 5)
            {
                chargeLeft += p.chargeTime;
                if (attack.pc == 1) chargeLeft += p.delayBeforeShot;
                if (attack.pc == 3) chargeLeft += p.delayAfterShot;
            }
            if (chargeLeft > Sim.T[Sim.N - 1]) return;
            Co move = Intent.Of(mouse.transform);
            foreach (string side in new[] { "leftFlame", "rightFlame" })
            {
                var flame = Get<MouseLevelFlame>(mouse, side);
                if (flame == null) continue;
                Vector3 root = flame.transform.position;
                float direction = side == "leftFlame" ? -1f : 1f;
                foreach (BoxCollider2D col in flame.GetComponents<BoxCollider2D>())
                {
                    if (col.enabled) continue;
                    for (int i = 0; i < Sim.N; i++)
                    {
                        float age = Sim.T[i] - chargeLeft;
                        float scale = Mathf.Clamp01(p.chargeTime + age);
                        float dx = move != null ? move.x[i] - move.x[0] : 0f;
                        gx[i] = root.x + dx + direction * scale * col.offset.x;
                        gy[i] = age < 0f || age > p.loopTime ? 1e6f : root.y + scale * col.offset.y;
                        gw[i] = scale * col.size.x;
                        gh[i] = scale * col.size.y;
                    }
                    Swept(w, "MouseLevelFlame", "MouseLevelBrokenCanMouse");
                }
            }
        }

        private static void ClownDash(World w)
        {
            if (!(w.level is ClownLevel)) return;
            foreach (ClownLevelClown s in UnityEngine.Object.FindObjectsOfType<ClownLevelClown>())
            {
                if (s == null || !s.isActiveAndEnabled) continue;
                Animator an = s.GetComponent<Animator>();
                if (an == null) continue;
                AnimatorStateInfo st = an.GetCurrentAnimatorStateInfo(0);
                bool winding = st.shortNameHash == clownDashStart;
                bool pending = !Get<bool>(s, "notDashing");
                if (!winding && !pending) continue;
                object props = HarmonyLib.Traverse.Create(s).Property("properties").Property("CurrentState").Field("bumperCar").GetValue();
                if (props == null) continue;
                float speed = Get<float>(props, "dashSpeed"), warn = Get<float>(props, "bumperDashWarning");
                float startLen = 0.3f;
                foreach (AnimationClip clip in an.runtimeAnimatorController.animationClips)
                    if (clip != null && clip.name.IndexOf("Dash_Start", StringComparison.OrdinalIgnoreCase) >= 0) startLen = clip.length;
                float left = (winding ? Math.Max(0f, (1f - st.normalizedTime) * st.length / Math.Max(st.speed * an.speed, 0.01f)) : startLen) + warn;
                Collider2D body = s.GetComponent<Collider2D>();
                if (!winding && body != null && Math.Abs(body.bounds.center.x - (body.bounds.center.x)) > 0f) continue;
                int start = Mathf.CeilToInt(left / Sim.Tick);
                if (start >= Sim.N) start = Sim.N - 1;
                float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                foreach (Collider2D c in s.GetComponentsInChildren<Collider2D>())
                {
                    if (c == null || !c.enabled || (World.Classify(c) & Kind.Hazard) == 0) continue;
                    Bounds b = c.bounds;
                    x0 = Math.Min(x0, b.min.x);
                    x1 = Math.Max(x1, b.max.x);
                    y0 = Math.Min(y0, b.min.y);
                    y1 = Math.Max(y1, b.max.y);
                }
                if (x1 <= x0) continue;
                float dir = w.me.x >= (x0 + x1) / 2 ? 1f : -1f;
                Zone(w, "(car dash)", "ClownLevelClown", x0, x1, y0, y1, start, dir * speed, w.left - 50f, w.right + 50f);
            }
        }

        private static int ghostUsed;
        private static readonly MethodInfo punchCheck = typeof(SlimeLevelSlime).GetMethod("inPunchPosition", Any);
        private static readonly Dictionary<AnimationClip, Rect> reach = new Dictionary<AnimationClip, Rect>();

        private static void SlimePunch(World w)
        {
            if (!(w.level is SlimeLevel) || punchCheck == null) return;
            foreach (SlimeLevelSlime s in Actors<SlimeLevelSlime>(w.level, "smallSlime", "bigSlime"))
            {
                if (s == null || !s.isActiveAndEnabled || Get<bool>(s, "inAir") || !(bool)punchCheck.Invoke(s, null)) continue;
                Animator an = s.GetComponent<Animator>();
                if (an == null || an.runtimeAnimatorController == null) continue;
                Rect r = Rect.zero;
                bool any = false;
                foreach (AnimationClip clip in an.runtimeAnimatorController.animationClips)
                {
                    if (clip == null || clip.name.IndexOf("Punch", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Rect c = ClipReach(an, clip);
                    if (c.width <= 0f) continue;
                    r = any ? Rect.MinMaxRect(Math.Min(r.xMin, c.xMin), Math.Min(r.yMin, c.yMin), Math.Max(r.xMax, c.xMax), Math.Max(r.yMax, c.yMax)) : c;
                    any = true;
                }
                if (!any) continue;
                Vector3 root = s.transform.position;
                float side = w.me.x >= root.x ? 1f : -1f, x0 = root.x + side * r.xMin, x1 = root.x + side * r.xMax;
                Box g = Ghost(ghostUsed++);
                g.x = (x0 + x1) / 2;
                g.y = root.y + r.center.y;
                g.w = Math.Abs(x1 - x0);
                g.h = r.height;
                g.cls = "(punch soon)";
                g.owner = "SlimeLevelSlime";
                g.aimAt = -1;
                for (int i = 0; i < Sim.N; i++)
                {
                    bool on = i >= 6;
                    g.px[i] = on ? g.x : 1e6f;
                    g.py[i] = on ? g.y : 1e6f;
                    g.pw[i] = g.w;
                    g.ph[i] = g.h;
                }
                w.hazards.Add(g);
                w.all.Add(g);
            }
        }

        private static readonly Dictionary<AnimationClip, Rect> reachAll = new Dictionary<AnimationClip, Rect>();

        private static Rect ClipReach(Animator an, AnimationClip clip, bool forward = true)
        {
            var cache = forward ? reach : reachAll;
            if (cache.TryGetValue(clip, out Rect r)) return r;
            Transform root = an.transform;
            Transform[] ts = an.GetComponentsInChildren<Transform>();
            var lp = new Vector3[ts.Length];
            var lr = new Quaternion[ts.Length];
            var ls = new Vector3[ts.Length];
            for (int i = 0; i < ts.Length; i++)
            {
                lp[i] = ts[i].localPosition;
                lr[i] = ts[i].localRotation;
                ls[i] = ts[i].localScale;
            }
            Collider2D[] cols = an.GetComponentsInChildren<Collider2D>(true);
            var en = new bool[cols.Length];
            for (int i = 0; i < cols.Length; i++) en[i] = cols[i].enabled;
            float flip = !forward || Math.Sign(root.lossyScale.x) == 0 ? 1f : Math.Sign(root.lossyScale.x);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            try
            {
                for (int k = 0; k <= 12; k++)
                {
                    clip.SampleAnimation(an.gameObject, clip.length * k / 12f);
                    foreach (Collider2D c in cols)
                    {
                        if (c == null || !c.enabled || (World.Classify(c) & Kind.Hazard) == 0 || !World.ShapeBounds(c, out Bounds b)) continue;
                        float a = (b.min.x - root.position.x) * flip, d = (b.max.x - root.position.x) * flip;
                        x0 = Math.Min(x0, Math.Min(a, d));
                        x1 = Math.Max(x1, Math.Max(a, d));
                        y0 = Math.Min(y0, b.min.y - root.position.y);
                        y1 = Math.Max(y1, b.max.y - root.position.y);
                    }
                }
            }
            finally
            {
                for (int i = 0; i < ts.Length; i++)
                {
                    ts[i].localPosition = lp[i];
                    ts[i].localRotation = lr[i];
                    ts[i].localScale = ls[i];
                }
                for (int i = 0; i < cols.Length; i++) cols[i].enabled = en[i];
            }
            r = x1 > x0 ? Rect.MinMaxRect(forward ? Math.Max(x0, 0f) : x0, y0, x1, y1) : Rect.zero;
            cache[clip] = r;
            return r;
        }

        private static Box Ghost(int k)
        {
            if (k < ghosts.Count) ghosts[k].soft = false;
            while (ghosts.Count <= k) ghosts.Add(new Box { id = int.MinValue + 2000000 + ghosts.Count, kind = Kind.Hazard | Kind.Projectile, arming = true, exact = true, ghost = true });
            return ghosts[k];
        }

        private static void MermaidYells(World w)
        {
            if (w.level != mermaidLevel)
            {
                mermaidLevel = w.level;
                mermaid = w.level is FlyingMermaidLevel ? UnityEngine.Object.FindObjectOfType<FlyingMermaidLevelMermaid>() : null;
            }
            if (mermaid == null || !mermaid.isActiveAndEnabled) return;
            Animator an = mermaid.GetComponent<Animator>();
            if (an == null) return;
            AnimatorStateInfo st = an.GetCurrentAnimatorStateInfo(0);
            if (st.shortNameHash != yellEnd || st.length <= 0f) return;
            float left = Math.Max(0f, (1f - st.normalizedTime) * st.length / Math.Max(st.speed * an.speed, 0.01f));
            int start = Mathf.CeilToInt(left / Sim.Tick) + 1;
            if (start >= Sim.N) return;
            object props = HarmonyLib.Traverse.Create(mermaid).Property("properties").Property("CurrentState").Field("yell").GetValue();
            if (props == null) return;
            int n = Get<int>(props, "numBullets");
            object spread = Get<object>(props, "spreadAngle");
            float lo = Get<float>(spread, "min"), hi = Get<float>(spread, "max"), bulletSpeed = Get<float>(props, "bulletSpeed");
            Component prefab = Get<Component>(mermaid, "yellProjectilePrefab");
            Transform rootT = Get<Transform>(mermaid, "projectileRoot");
            if (prefab == null || rootT == null) return;
            Collider2D pc = prefab.GetComponent<Collider2D>();
            Vector3 sc = prefab.transform.lossyScale;
            float bw = 60f, bh = 60f;
            if (pc is BoxCollider2D bc)
            {
                bw = Math.Abs(bc.size.x * sc.x);
                bh = Math.Abs(bc.size.y * sc.y);
            }
            else if (pc is CircleCollider2D cc) bw = bh = 2f * cc.radius * Math.Max(Math.Abs(sc.x), Math.Abs(sc.y));
            Vector3 r = rootT.position;
            for (int k = 0; k < n; k++)
            {
                float ang = n > 1 ? lo + (hi - lo) * k / (n - 1f) : lo;
                double rad = ang * Math.PI / 180.0;
                var dir = new Vector2((float)Math.Cos(rad), (float)Math.Sin(rad));
                Box g = Ghost(ghostUsed++);
                g.x = r.x;
                g.y = r.y;
                g.w = bw;
                g.h = bh;
                g.cls = "(yell soon)";
                g.owner = "FlyingMermaidLevelMermaid";
                YellPath(g, w, 0, 0f, r.x, r.y, dir, Get<float>(prefab, "launchSpeed"), Get<float>(prefab, "stopTime"),
                         Get<float>(prefab, "waitTime"), Get<float>(prefab, "attackEaseTime"), bulletSpeed, start, 0f, 0f);
                w.hazards.Add(g);
                w.all.Add(g);
            }
        }

        private static readonly float[] meX = new float[Sim.N], meY = new float[Sim.N];

        public static bool Dropper(Box e, World w)
        {
            var d = e.comp as TrainLevelEngineBossDropperProjectile;
            if (d == null || Session.Off("droppercode")) return false;
            Homer h = e.homer ?? (e.homer = new Homer());
            Vector3 p = d.transform.position;
            var vc = Get<CircleCollider2D>(d, "verticalCollider");
            var hc = Get<BoxCollider2D>(d, "horizontalCollider");
            h.dropper = true;
            h.x = p.x;
            h.y = p.y;
            h.offX = e.x - p.x;
            h.offY = e.y - p.y;
            h.vy = Get<Vector2>(d, "velocity").y;
            h.rot = Get<float>(d, "gravity");
            h.speed = Get<Vector2>(d, "velocity").x;
            h.falling = vc != null && vc.enabled;
            h.dir = d.transform.localScale.x > 0f ? -1 : 1;
            h.hw = e.w;
            h.hh = e.h;
            if (h.falling && hc != null && BoxOf(hc, out Vector2 ho, out Vector2 hs))
            {
                Vector3 s = d.transform.lossyScale;
                h.hw = hc.size.x * Math.Abs(s.x);
                h.hh = hc.size.y * Math.Abs(s.y);
            }
            for (int i = 0; i < Sim.N; i++)
            {
                meX[i] = w.me.x;
                meY[i] = w.me.y;
            }
            Home(e, meX, meY);
            return true;
        }

        private static void Drop(Box e, float[] tx, float[] ty)
        {
            Homer h = e.homer;
            float x = h.x, y = h.y, vy = h.vy, dt = Sim.Tick;
            bool falling = h.falling;
            int dir = h.dir;
            for (int i = 0; i < Sim.N; i++)
            {
                e.px[i] = x + (falling ? h.offX : 0f);
                e.py[i] = y + (falling ? h.offY : 0f);
                e.pw[i] = falling ? e.w : h.hw;
                e.ph[i] = falling ? e.h : h.hh;
                if (falling && y <= ty[i])
                {
                    falling = false;
                    dir = tx[i] > x ? 1 : -1;
                }
                if (falling)
                {
                    y += vy * dt;
                    vy -= h.rot * dt;
                }
                else x += dir * h.speed * dt;
            }
        }

        public static bool Homing(Box e, World w)
        {
            if (Dropper(e, w)) return true;
            var hp = e.comp as HomingProjectile;
            Co c = hp != null && !Session.Off("homing") ? Intent.Find(hp, "move_cr") : null;
            if (c == null)
            {
                e.homer = null;
                return false;
            }
            Homer h = e.homer ?? (e.homer = new Homer());
            h.dropper = false;
            Vector3 p = hp.transform.position;
            Vector2 d = Get<Vector2>(hp, "homingDirection");
            var pl = Get<AbstractPlayerController>(hp, "player");
            h.x = p.x;
            h.y = p.y;
            h.offX = e.x - p.x;
            h.offY = e.y - p.y;
            h.ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            h.launch = Get<Vector2>(hp, "launchVelocity");
            h.rot = Get<float>(hp, "rotationSpeed");
            h.speed = Get<float>(hp, "homingMoveSpeed");
            h.death = Get<float>(hp, "timeBeforeDeath");
            h.tb = Get<float>(hp, "timeBeforeHoming");
            h.ease = Get<float>(hp, "easeTime");
            h.ground = Get<bool>(hp, "trackGround");
            h.on = hp.HomingEnabled;
            h.alive = pl != null && !pl.IsDead;
            h.t = c.L<float>("t");
            h.boom = null;
            if (hp is RobotLevelHatchBombBot && !Session.Off("bombpair"))
            {
                Animator an = hp.GetComponent<Animator>();
                AnimationClip clip = ClipNamed(an, "Explode");
                if (clip != null) h.boom = Track(an, clip);
            }
            for (int i = 0; i < Sim.N; i++)
            {
                meX[i] = w.me.x;
                meY[i] = w.me.y;
            }
            Home(e, meX, meY);
            return true;
        }

        public static void Home(Box e, float[] tx, float[] ty)
        {
            Homer h = e.homer;
            if (h.dropper)
            {
                Drop(e, tx, ty);
                return;
            }
            float x = h.x, y = h.y, ang = h.ang, t = h.t, dt = Sim.Tick, end = h.death + h.ease + h.tb, ground = Level.Current != null ? Level.Current.Ground : 0f;
            bool gone = false;
            h.expiry = Sim.N;
            for (int i = 0; i < Sim.N; i++)
            {
                e.pw[i] = e.w;
                e.ph[i] = e.h;
                e.px[i] = gone ? 1e6f : x + h.offX;
                e.py[i] = gone ? 1e6f : y + h.offY;
                if (gone || !h.on) continue;
                if (t >= end)
                {
                    h.expiry = i;
                    gone = true;
                    continue;
                }
                t += dt;
                if (h.alive)
                {
                    float b = Mathf.Atan2((h.ground ? ground : ty[i]) - y, tx[i] - x) * Mathf.Rad2Deg;
                    ang += Mathf.DeltaAngle(ang, b) * Math.Min(1f, dt * h.rot);
                }
                Vector2 v = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad)) * h.speed;
                if (t < h.tb) v = h.launch;
                else if (t < h.tb + h.ease) v = Vector2.Lerp(h.launch, v, Mathf.Sin((t - h.tb) / h.ease * Mathf.PI / 2f));
                x += v.x * dt;
                y += v.y * dt;
            }
            if (h.expiry < Sim.N && h.boom != null && !Session.Off("robotexpiry"))
                BombExplosion(e, h.boom, h.expiry, x, y);
        }

        private static readonly List<int> bursts = new List<int>();

        public static void Burst(List<Box> hs)
        {
            bursts.Clear();
            for (int a = 0; a < hs.Count; a++)
            {
                int first = -1;
                for (int b = 0; b < hs.Count; b++)
                {
                    if (b == a) continue;
                    Box p = hs[a], q = hs[b];
                    float r = (p.w + q.w) / 2f;
                    int end = Math.Min(p.homer.expiry, q.homer.expiry);
                    for (int i = 0; i < end && (first < 0 || i < first); i++)
                    {
                        if (p.py[i] > 1e5f || q.py[i] > 1e5f) break;
                        float dx = p.px[i] - q.px[i], dy = p.py[i] - q.py[i];
                        if (dx * dx + dy * dy < r * r)
                        {
                            first = i;
                            break;
                        }
                    }
                }
                bursts.Add(first);
            }
            for (int a = 0; a < hs.Count; a++)
            {
                if (bursts[a] < 0) continue;
                Box e = hs[a];
                Vector4[] k = e.homer.boom;
                int i0 = bursts[a];
                float cx = e.px[i0] - e.homer.offX, cy = e.py[i0] - e.homer.offY;
                BombExplosion(e, k, i0, cx, cy);
            }
        }

        private static void BombExplosion(Box bomb, Vector4[] track, int start, float x, float y)
        {
            for (int i = start; i < Sim.N; i++)
            {
                int frame = i - start;
                bool on = frame < track.Length && track[frame].y < 1e5f;
                bomb.px[i] = on ? x + track[frame].x : 1e6f;
                bomb.py[i] = on ? y + track[frame].y : 1e6f;
                bomb.pw[i] = on ? track[frame].z : bomb.w;
                bomb.ph[i] = on ? track[frame].w : bomb.h;
            }
        }

        public static void AimAt(Box e, float tx, float ty)
        {
            if (e.aimMode == 1)
            {
                float x = Mathf.Clamp(tx + e.aimOffX, -620f, 620f) + e.aimOffY;
                for (int i = e.aimAt; i < Sim.N; i++) e.px[i] = x;
                return;
            }
            float dx = tx - (e.aimX0 - e.aimOffX), dy = ty - (e.aimY0 - e.aimOffY), n = (float)Math.Sqrt(dx * dx + dy * dy);
            if (n < 1e-3f) return;
            for (int i = e.aimAt; i < Sim.N; i++)
            {
                e.px[i] = e.aimX0 + dx / n * e.aimDist[i];
                e.py[i] = e.aimY0 + dy / n * e.aimDist[i];
            }
        }

        private static readonly float[] lurch = new float[Sim.N];

        public static List<Surface> Lurch(World w, List<Surface> surf)
        {
            if (Session.Off("lurch") || w.switches.Count == 0) return surf;
            int best = Sim.N;
            Box hit = null;
            foreach (Box e in w.hazards)
            {
                if (e.cls != "TrainLevelPumpkinProjectile" && e.cls != "TrainLevelGhostCannonGhostSkull") continue;
                foreach (Box sw in w.switches)
                    for (int i = 0; i < best; i++)
                        if (Math.Abs(e.px[i] - sw.x) <= (e.pw[i] + sw.w) / 2 && Math.Abs(e.py[i] - sw.y) <= (e.ph[i] + sw.h) / 2)
                        {
                            best = i;
                            hit = sw;
                            break;
                        }
            }
            if (hit == null || !CarMove(w, hit, out Box car, lurch, best)) return surf;
            return Sim.Surfaces(w, car, lurch);
        }

        public static bool PlatformPath(Box e, float[] dx, float[] dy)
        {
            if (Session.Off("exact")) return false;
            if (Level.Current is GraveyardLevel && !Session.Off("graveplatform") && e.col != null)
            {
                var platform = e.col.GetComponentInParent<GraveyardLevelPlatform>();
                if (platform == null) return false;
                float t = Get<float>(platform, "t"), speed = Get<float>(platform, "speed");
                float maxAngle = Get<float>(platform, "maxAngle"), radius = Get<float>(platform, "radius");
                Vector2 initialDirection = MathUtils.AngleToDirection(-90f + Mathf.Sin(t) * maxAngle);
                for (int i = 0; i < Sim.N; i++)
                {
                    Vector2 offset = MathUtils.AngleToDirection(-90f + Mathf.Sin(t + speed * Sim.T[i]) * maxAngle) - initialDirection;
                    dx[i] = offset.x * radius;
                    dy[i] = offset.y * radius;
                }
                return true;
            }
            if (e.cls != "TrainLevelPlatform" || e.comp == null) return false;
            Component c = e.comp;
            Array.Clear(dx, 0, dx.Length);
            if (!Get<bool>(c, "isMoving")) return true;
            int pos = Convert.ToInt32(Get<object>(c, "position"));
            float target = pos == 0 ? Get<float>(c, "leftPos") : pos == 2 ? Get<float>(c, "rightPos") : Get<float>(c, "middlePos");
            float x = c.transform.position.x;
            if (Math.Abs(target - x) < 0.5f) return true;
            float start = target - Math.Sign(target - x) * 390f, frac = Mathf.Clamp01((x - start) / (target - start));
            float u = 1f - Mathf.Pow(1f - frac, 1f / 3f);
            for (int i = 0; i < dx.Length; i++)
                dx[i] = EaseUtils.Ease(EaseUtils.EaseType.easeOutCubic, start, target, Math.Min(u + Sim.T[i] / 1.5f, 1f)) - x;
            return true;
        }

        public static bool CarMove(World w, Box sw, out Box car, float[] dx, int fromTick)
        {
            car = w.platforms.Find(p => p.cls == "TrainLevelPlatform" && p.comp != null);
            Array.Clear(dx, 0, dx.Length);
            if (car == null || Get<bool>(car.comp, "isMoving")) return false;
            Component c = car.comp;
            object right = Get<object>(c, "rightSwitch"), left = Get<object>(c, "leftSwitch");
            bool isLeft = left is Component l && l.GetComponent<Collider2D>() == sw.col;
            bool isRight = right is Component r && r.GetComponent<Collider2D>() == sw.col;
            if (!isLeft && !isRight) return false;
            int pos = Convert.ToInt32(Get<object>(c, "position"));
            int next = isLeft ? (pos == 2 ? 1 : 0) : (pos == 0 ? 1 : 2);
            if (next == pos) return false;
            float target = next == 0 ? Get<float>(c, "leftPos") : next == 2 ? Get<float>(c, "rightPos") : Get<float>(c, "middlePos");
            float from = c.transform.position.x;
            for (int i = fromTick; i < dx.Length; i++)
                dx[i] = EaseUtils.Ease(EaseUtils.EaseType.easeOutCubic, from, target, Math.Min((i - fromTick) * Sim.Tick / 1.5f, 1f)) - from;
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gatsby
{
    public sealed class Trace
    {
        public readonly float[] x = new float[Sim.N], y = new float[Sim.N], h = new float[Sim.N], feet = new float[Sim.N];
        public readonly bool[] grounded = new bool[Sim.N], ducking = new bool[Sim.N];
        internal readonly float[] carry = new float[Sim.N];
        private Trace lead, rest;
        internal Trace Lead => lead ?? (lead = new Trace());
        internal Trace Rest => rest ?? (rest = new Trace());
        public int pitTick = -1, parryTick = -1;
        public Box parryBox;

        public void Clear()
        {
            pitTick = -1;
            parryTick = -1;
            parryBox = null;
            Array.Clear(grounded, 0, Sim.N);
            Array.Clear(ducking, 0, Sim.N);
        }
    }

    public sealed class Surface
    {
        public float x0, x1, top;
        public float slope;
        public bool deck, cloud, attached;
        public int end = Sim.N;
        public bool pushesFromBelow;
        public float pushLeft, pushRight, pushTop;
        public readonly float[] dx = new float[Sim.N], dy = new float[Sim.N];

        public float TopAt(float x, int tick)
        {
            if (!deck) return top + dy[tick];
            float localX = Math.Max(x0, Math.Min(x1, x - dx[tick]));
            return top + dy[tick] + slope * (localX - (x0 + x1) / 2f);
        }
    }

    public sealed class PState
    {
        public float x, y, w, h, footY, vy, stone, tx, ty, fx, fy, offX, offY, speed, wallL, wallR, wallD, wallU;
        public int holdLeft, dashLeft, dashDir;
        public bool grounded, ducking, dashing, plane, falloff;

        public PState Clone() => (PState)MemberwiseClone();

        public static PState Of(Me m) => new PState
        {
            x = m.x, y = m.y, w = Math.Max(m.w, 1f), h = Math.Max(m.h, 1f), footY = m.footY, vy = m.vy, stone = m.stone,
            holdLeft = m.holdLeft, dashLeft = m.dashTicks, dashDir = m.dashDir, grounded = m.grounded, ducking = m.ducking,
            dashing = m.dashing, plane = m.plane, tx = m.planeTx, ty = m.planeTy, fx = m.footX, fy = m.footY,
            offX = m.planeOffX, offY = m.planeOffY, speed = m.planeSpeed, falloff = m.planeFalloff,
            wallL = m.wallL, wallR = m.wallR, wallD = m.wallD, wallU = m.wallU,
        };
    }

    public static class Sim
    {
        public const int N = 61;
        public const float Tick = 1f / 60f;
        public const float FeetGap = 10f, LandMargin = 12f, FootToBottom = 62f - 105f / 2f;
        public const float StandC = 62f - FootToBottom, StandH = 105f, AirC = 57f - FootToBottom, AirH = 50f, DuckC = 25f - FootToBottom, DuckH = 35f;
        public const float RunSpeed = 490f, DashSpeed = 1100f, DashTime = 0.3f, JumpSpeed = 1223f, JumpHoldMax = 0.16f;
        public const float Gravity = 5988f, MaxFall = 1620f, JumpHeld = JumpSpeed - Gravity * Tick, GrowTime = 0.25f, Falling = -300f, AccelTime = 0.3f;
        public const int DashMoveTicks = 17, JumpHeldTicks = 10;
        public const float ParrySpeed = JumpSpeed / 0.755f, ParryReach = 25f, ParryRadius = 70f;
        public static readonly List<Box> Pinks = new List<Box>(), Solids = new List<Box>();

        private static void Push(int i, ref float fx, ref float fy)
        {
            float ox = fx - 20f, oy = fy + 15f, lx = -1e9f, rx = 1e9f, uy = 1e9f, dy = -1e9f;
            foreach (Box s in Solids)
            {
                float bx = s.px[i], by = s.py[i], hw = s.pw[i] / 2, hh = s.ph[i] / 2;
                if (by > 1e5f) continue;
                if (s.layer == 18 && by - hh < oy + 50f && by + hh > oy - 50f)
                {
                    float re = bx + hw, le = bx - hw;
                    if (re <= ox && re >= ox - 50f && re > lx) lx = re;
                    if (le >= ox && le <= ox + 50f && le < rx) rx = le;
                }
                else if (s.layer == 19 && bx - hw < ox + 50f && bx + hw > ox - 50f && by - hh >= oy && by - hh <= oy + 50f && by - hh < uy) uy = by - hh;
                else if (s.layer == 20 && bx - hw < ox + 50f && bx + hw > ox - 50f && by + hh <= oy && by + hh >= oy - 50f && by + hh > dy) dy = by + hh;
            }
            if (lx > -1e8f) fx = lx + 70f;
            if (rx < 1e8f) fx = rx - 30f;
            if (uy < 1e8f) fy = uy - 65f;
            if (dy > -1e8f) fy = dy + 35f;
        }
        public static bool ParryOk, ParryLive, ParryFromLeft;
        public static int ParryUntil = N;

        private static bool PinkAt(Box b, int i, out float x, out float y)
        {
            if (b.Has(Kind.Hazard))
            {
                x = b.px[i];
                y = b.py[i];
            }
            else if (b.comp is MouseLevelSpring ms)
            {
                float t = T[i];
                Vector2 v = Exact.Get<Vector2>(ms, "velocity");
                bool flying = Exact.Get<bool>(ms, "isLaunched");
                float off = b.y - ms.transform.position.y, floor = Level.Current.Ground + Exact.Get<float>(ms, "offset") + off;
                x = b.x + (flying ? v.x * t : 0f);
                y = flying ? Math.Max(floor, b.y + v.y * t - 0.5f * Exact.Get<float>(ms, "gravity") * t * t) : b.y;
            }
            else
            {
                float t = T[i];
                x = b.x + (b.tickOk ? b.vx * t : 0f);
                y = b.y + (b.tickOk ? b.vy * t + 0.5f * b.ay * t * t : 0f);
            }
            return y < 1e5f;
        }

        public static bool ParryHits(Box b, float bx, float by, float bw, float bh, float x, float y, float w, float h)
        {
            float dx = Math.Abs(bx - x), dy = Math.Abs(by - y);
            if (Session.Off("parrycircle")) return dx <= (bw + w) / 2 + ParryReach && dy <= (bh + h) / 2 + ParryReach;
            if (b.col is CircleCollider2D)
            {
                float r = ParryRadius + Math.Max(bw, bh) / 2;
                return dx * dx + dy * dy <= r * r;
            }
            dx = Math.Max(0f, dx - bw / 2);
            dy = Math.Max(0f, dy - bh / 2);
            return dx * dx + dy * dy <= ParryRadius * ParryRadius;
        }

        public static readonly float[] T = MakeT();

        private static float[] MakeT()
        {
            var t = new float[N];
            for (int i = 0; i < N; i++) t[i] = i * Tick;
            return t;
        }

        public static void Offset(float v, float a, float[] o)
        {
            for (int i = 0; i < N; i++)
            {
                float t = T[i];
                if (Math.Abs(a) < 1f) o[i] = v * t;
                else if (a * v < 0f)
                {
                    float tc = Math.Min(t, -v / a);
                    o[i] = v * tc + 0.5f * a * tc * tc;
                }
                else
                {
                    float ta = Math.Min(t, AccelTime);
                    o[i] = v * ta + 0.5f * a * ta * ta + (v + a * AccelTime) * Math.Max(t - AccelTime, 0f);
                }
            }
        }

        public static List<Surface> Surfaces(World w, Box movedPlat = null, float[] moved = null)
        {
            var o = new List<Surface>(w.platforms.Count + 1);
            bool modelDeck = w.level is AirplaneLevel && !Session.Off("acesdeck");
            bool modelClouds = w.level is DragonLevel && !Session.Off("dragoncloud");
            bool modelMouseCart = w.level is MouseLevel && !Session.Off("mousepusher");
            foreach (Box e in w.platforms)
            {
                var s = new Surface { x0 = e.x - e.w / 2, x1 = e.x + e.w / 2, top = e.y + e.h / 2 + FeetGap };
                var cloud = modelClouds && e.col != null ? e.col.GetComponentInParent<DragonLevelCloudPlatform>() : null;
                if (modelDeck && e.col is BoxCollider2D box && box.GetComponentInParent<AirplaneLevelPlayerPlane>() != null)
                {
                    Vector2 top = box.offset + Vector2.up * (box.size.y / 2f);
                    Vector2 halfWidth = Vector2.right * (box.size.x / 2f);
                    Vector2 a = box.transform.TransformPoint(top - halfWidth);
                    Vector2 b = box.transform.TransformPoint(top + halfWidth);
                    if (Math.Abs(b.x - a.x) > 1f)
                    {
                        s.deck = true;
                        s.attached = w.player != null && w.player.transform.parent == box.transform;
                        s.x0 = Math.Min(a.x, b.x);
                        s.x1 = Math.Max(a.x, b.x);
                        s.top = (a.y + b.y) / 2f + FeetGap;
                        s.slope = (b.y - a.y) / (b.x - a.x);
                    }
                }
                if (cloud != null)
                {
                    s.cloud = true;
                    s.attached = w.player != null && w.player.transform.parent == cloud.transform;
                    float vx = -DragonLevel.SPEED * Exact.Get<float>(cloud, "speed");
                    float limit = Exact.Get<float>(cloud, vx < 0f ? "minX" : "maxX");
                    float x = cloud.transform.position.x;
                    for (int i = 1; i < N; i++)
                    {
                        s.dx[i] = vx * T[i];
                        if (s.end == N && (vx < 0f && x + s.dx[i] <= limit || vx > 0f && x + s.dx[i] >= limit))
                            s.end = i;
                    }
                }
                else if (!Exact.PlatformPath(e, s.dx, s.dy))
                {
                    Offset(e.vx, e.ax, s.dx);
                    if (s.deck || Math.Abs(e.vy) > 60f) Offset(e.vy, 0f, s.dy);
                }
                if (e == movedPlat && moved != null)
                    for (int i = 0; i < N; i++) s.dx[i] += moved[i];
                if (modelMouseCart && e.col != null && e.col.transform.parent != null)
                {
                    var pusher = e.col.transform.parent.GetComponentInChildren<MouseLevelCartPlatformPusher>();
                    var collider = pusher != null && pusher.transform.parent == e.col.transform.parent
                        ? pusher.GetComponent<Collider2D>() : null;
                    if (collider != null && collider.enabled)
                    {
                        Bounds bounds = collider.bounds;
                        s.pushesFromBelow = true;
                        s.pushLeft = bounds.min.x;
                        s.pushRight = bounds.max.x;
                        s.pushTop = bounds.max.y;
                    }
                }
                o.Add(s);
            }
            if (!w.hasPit) o.Add(new Surface { x0 = w.left - 5000f, x1 = w.right + 5000f, top = w.ground + FeetGap });
            return o;
        }

        public static float PitLine(PState p, World w) => w.hasPit ? w.pitY + (p.y - p.h / 2 - p.footY) : -1e9f;

        private static float HSpeed(string m) =>
            m == "run_left" || m == "jump_left" ? -RunSpeed : m == "run_right" || m == "jump_right" ? RunSpeed : 0f;

        private static float Moved(float t) => Math.Min(Math.Max(t - Tick, 0f), DashMoveTicks * Tick);

        private static int DirOf(string m) => m == "dash_left" ? -1 : m == "dash_right" ? 1 : 0;

        public static void Player(PState p, World w, List<Surface> surf, string first, string then, float sw, float hold, float delay, Trace o)
        {
            o.Clear();
            if (p.plane)
            {
                Plane(p, w, first, then, sw, o);
                return;
            }
            if (delay > 0f && (first.StartsWith("jump") || first.StartsWith("dash")))
            {
                string lead = first == "jump" ? "stay" : first.EndsWith("_left") ? "run_left" : "run_right";
                if (first.StartsWith("dash") && p.ducking && p.grounded) lead = "duck";
                Trace a = o.Lead;
                Player(p, w, surf, lead, lead, sw, hold, 0f, a);
                int k = Math.Min((int)Math.Round(delay / Tick), N - 1);
                float vk = a.grounded[k] ? 0f : (a.feet[k] - a.feet[k - 1]) / Tick;
                PState later = p.Clone();
                later.x = a.x[k];
                later.footY = a.feet[k] - FootToBottom;
                later.grounded = a.grounded[k];
                later.vy = vk;
                later.dashing = false;
                later.dashLeft = 0;
                Trace b = o.Rest;
                Player(later, w, surf, first, then, Math.Max(sw - delay, 0f), hold, 0f, b);
                for (int i = 0; i < N; i++)
                {
                    Trace s = i < k ? a : b;
                    int j = i < k ? i : i - k;
                    o.x[i] = s.x[j]; o.y[i] = s.y[j]; o.h[i] = s.h[j]; o.feet[i] = s.feet[j];
                    o.grounded[i] = s.grounded[j]; o.ducking[i] = s.ducking[j];
                }
                if (a.pitTick >= 0 && a.pitTick < k) o.pitTick = a.pitTick;
                else if (b.pitTick >= 0 && b.pitTick + k < N) o.pitTick = b.pitTick + k;
                return;
            }
            float lo = w.left + p.w / 2, hi = w.right - p.w / 2;
            int n = p.dashing ? p.dashLeft : 0;
            if (n > 0)
            {
                n = Math.Min(n, N - 2);
                Trace lead = o.Lead;
                lead.Clear();
                float[] x0 = lead.x, feet0 = lead.feet, carry0 = lead.carry;
                bool[] on0 = lead.grounded;
                for (int i = 0; i < N; i++) x0[i] = Clamp(p.x + p.dashDir * DashSpeed * Math.Min(T[i], n * Tick), lo, hi);
                Vertical(p, w, surf, x0, "stay", hold, false, lead, -1, 0, 1, n, feet0, carry0, on0);
                for (int i = 0; i < N; i++) x0[i] = Clamp(x0[i] + carry0[i], lo, hi);
                PState later = p.Clone();
                later.x = x0[n];
                later.y = feet0[n];
                later.footY = feet0[n] - FootToBottom;
                later.grounded = on0[n];
                later.vy = 0f;
                later.dashing = false;
                later.dashLeft = 0;
                Trace rest = o.Rest;
                string t2 = then == "" ? first : then;
                if (n * Tick >= sw - 1e-6f) Player(later, w, surf, t2, t2, 1e-6f, hold, 0f, rest);
                else Player(later, w, surf, first, then, sw - n * Tick, hold, 0f, rest);
                for (int i = 0; i < N; i++)
                {
                    if (i <= n)
                    {
                        o.x[i] = x0[i]; o.y[i] = feet0[i] + DuckC; o.h[i] = DuckH; o.feet[i] = feet0[i];
                        o.grounded[i] = on0[i]; o.ducking[i] = false;
                    }
                    else
                    {
                        int j = i - n;
                        o.x[i] = rest.x[j]; o.y[i] = rest.y[j]; o.h[i] = rest.h[j]; o.feet[i] = rest.feet[j];
                        o.grounded[i] = rest.grounded[j]; o.ducking[i] = rest.ducking[j];
                    }
                }
                if (lead.pitTick >= 0 && lead.pitTick <= n) o.pitTick = lead.pitTick;
                else if (rest.pitTick >= 0 && rest.pitTick + n < N) o.pitTick = rest.pitTick + n;
                return;
            }
            then = then == "" ? first : then;
            int dashDir = DirOf(first), thenDash = dashDir == 0 ? DirOf(then) : 0;
            int kSwitch = (int)Math.Round(sw / Tick);
            float v1 = HSpeed(first), v2 = HSpeed(then);
            float afterV = then.StartsWith("run") ? v2 : then == first ? dashDir * RunSpeed : 0f;
            for (int i = 0; i < N; i++)
            {
                float t = T[i], x;
                if (dashDir != 0) x = p.x + dashDir * DashSpeed * Moved(t) + afterV * Math.Max(t - Math.Max(DashTime, sw), 0f);
                else if (thenDash != 0)
                {
                    float after = Math.Max(t - sw, 0f);
                    x = p.x + v1 * Math.Min(t, sw) + thenDash * DashSpeed * Moved(after) + thenDash * RunSpeed * Math.Max(after - DashTime, 0f);
                }
                else x = p.x + v1 * Math.Min(t, sw) + v2 * Math.Max(t - sw, 0f);
                o.x[i] = Clamp(x, lo, hi);
            }
            bool thenJump = then.StartsWith("jump") && !first.StartsWith("jump");
            Vertical(p, w, surf, o.x, first, hold, dashDir != 0 || thenDash != 0, o, thenJump ? kSwitch : -1,
                      thenDash != 0 ? kSwitch : 0, 0, -1, o.feet, o.carry, o.grounded);
            int dashStart = dashDir == 0 && thenDash == 0 ? N + 1 : (thenDash != 0 ? kSwitch : 0) + 1;
            int dashEnd = dashStart + DashMoveTicks + 1;
            bool duckBeforeDash = dashDir != 0 ? p.ducking && p.grounded : first == "duck";
            for (int i = 0; i < N; i++)
            {
                o.x[i] = Clamp(o.x[i] + o.carry[i], lo, hi);
                bool duck = first == "duck" ? (then != "duck" ? T[i] < sw : true) : then == "duck" && T[i] >= sw;
                o.ducking[i] = duck && o.grounded[i];
                bool low = o.ducking[i] || i >= dashStart && i < dashEnd || i == dashStart - 1 && duckBeforeDash && o.grounded[i];
                o.y[i] = o.feet[i] + (low ? DuckC : o.grounded[i] ? StandC : AirC);
                o.h[i] = low ? DuckH : o.grounded[i] ? StandH : AirH;
            }
        }

        private static void Vertical(PState p, World w, List<Surface> surf, float[] x, string first, float hold, bool dash, Trace info,
                                     int jumpTick, int dashStart, int winLo, int winHi, float[] outF, float[] carry, bool[] onMask)
        {
            float half = p.w / 2, px = p.x, vy = p.vy, feet = p.footY + FootToBottom;
            bool grounded = p.grounded;
            for (int i = 0; i < N; i++)
            {
                outF[i] = feet;
                carry[i] = 0f;
                onMask[i] = false;
            }
            onMask[0] = grounded;
            int on = -1;
            if (grounded)
            {
                int best = -1;
                for (int i = 0; i < surf.Count; i++)
                {
                    Surface s = surf[i];
                    if (s.attached)
                    {
                        best = i;
                        break;
                    }
                    float distance = Math.Abs(s.TopAt(px, 0) - feet);
                    if (s.x0 - half <= px && px <= s.x1 + half && distance < 20f &&
                        (best < 0 || distance < Math.Abs(surf[best].TopAt(px, 0) - feet)))
                        best = i;
                }
                on = best >= 0 ? best : w.level is DragonLevel && !Session.Off("dragoncloud") ? -1 : -2;
                vy = 0f;
            }
            int jumpAt = first.StartsWith("jump") && grounded ? 1 : jumpTick;
            int jumpStart = -1, holdTicks = (int)Math.Round(hold / Tick);
            int heldNow = !grounded && !first.StartsWith("jump") ? p.holdLeft : 0;
            bool lagged = !Session.Off("parrylag");
            int de = Math.Max(1, Session.DecideEvery), parryFrom = !lagged ? 2 : ParryLive ? 1 : heldNow > 0 ? (heldNow + de - 1) / de * de + de + 1 : 1;
            int lo = winLo, hi = winHi;
            if (winHi < winLo && dash)
            {
                lo = dashStart + 2;
                hi = dashStart + 1 + DashMoveTicks;
            }
            else if (winHi < winLo)
            {
                lo = 1;
                hi = 0;
            }
            int dashFrom = lo <= hi ? lo - 1 : N + 1;
            float pitLevel = PitLine(p, w);
            bool pitOpen = info.pitTick < 0;
            float cx = 0f;
            Surface pusher = w.level is MouseLevel ? surf.Find(s => s.pushesFromBelow) : null;
            for (int i = 1; i < N; i++)
            {
                float xi = x[i] + cx;
                if (pusher != null && feet < pusher.pushTop + pusher.dy[i])
                {
                    float left = pusher.pushLeft + pusher.dx[i] - half, right = pusher.pushRight + pusher.dx[i] + half;
                    if (xi > left && xi < right)
                    {
                        float edge = xi < (left + right) / 2f ? left : right;
                        cx += edge - xi;
                        xi = edge;
                        carry[i] = cx;
                    }
                }
                if (on != -1 && i == jumpAt)
                {
                    on = -1;
                    vy = JumpHeld;
                    jumpStart = i;
                    if (lagged) parryFrom = Math.Max(parryFrom, (i - 1 + holdTicks + de - 1) / de * de + de + 1);
                }
                if (on != -1)
                {
                    if (on == -2)
                    {
                        carry[i] = cx;
                        onMask[i] = true;
                        continue;
                    }
                    Surface s = surf[on];
                    float travel = s.dx[i] - s.dx[i - 1];
                    float supportX = s.deck || s.cloud ? xi + travel : xi;
                    if (s.cloud) supportX = Clamp(supportX, w.left, w.right);
                    if (i < s.end && s.x0 + s.dx[i] - half <= supportX && supportX <= s.x1 + s.dx[i] + half)
                    {
                        feet = s.TopAt(supportX, i);
                        cx += s.cloud ? supportX - xi : travel;
                        carry[i] = cx;
                        outF[i] = feet;
                        onMask[i] = true;
                        if (pitOpen && feet < pitLevel)
                        {
                            info.pitTick = i;
                            pitOpen = false;
                        }
                        continue;
                    }
                    on = -1;
                    vy = 0f;
                }
                if (ParryOk && info.parryTick < 0 && i >= parryFrom && i <= ParryUntil && i < dashFrom)
                {
                    float cy = feet + AirC;
                    foreach (Box b in Pinks)
                        if (PinkAt(b, i, out float bx, out float by) &&
                            (!ParryFromLeft || xi <= bx - 10f && cy <= by + 5f) &&
                            ParryHits(b, bx, by, b.w, b.h, xi, cy, p.w, AirH))
                        {
                            info.parryTick = i;
                            info.parryBox = b;
                            vy = b.comp is MouseLevelSpring ms && !Session.Off("springkick") ? -ms.knockUpHeight * ParrySpeed : ParrySpeed;
                            jumpStart = -1;
                            heldNow = 0;
                            break;
                        }
                }
                if (((jumpStart >= 0 && i - jumpStart < holdTicks) || i <= heldNow) && i < dashFrom) vy = JumpHeld;
                else if (lo <= i && i <= hi) vy = 0f;
                else vy = Math.Max(vy - Gravity * Tick, -MaxFall);
                float nw = feet + Math.Min(vy, ParrySpeed) * Tick;
                if (vy < 0f)
                {
                    int landed = -1;
                    float bestTop = 0f;
                    for (int j = 0; j < surf.Count; j++)
                    {
                        Surface s = surf[j];
                        float topNow = s.TopAt(xi, i);
                        if (i < s.end && feet >= s.TopAt(x[i - 1] + cx, i - 1) - 1f && nw <= topNow &&
                            s.x0 + s.dx[i] - half + LandMargin <= xi && xi <= s.x1 + s.dx[i] + half - LandMargin &&
                            (landed < 0 || topNow > bestTop))
                        {
                            landed = j;
                            bestTop = topNow;
                        }
                    }
                    if (landed >= 0)
                    {
                        on = landed;
                        vy = 0f;
                        nw = bestTop;
                    }
                }
                feet = nw;
                carry[i] = cx;
                outF[i] = feet;
                onMask[i] = on != -1;
                if (pitOpen && feet < pitLevel)
                {
                    info.pitTick = i;
                    pitOpen = false;
                }
            }
        }

        public static readonly string[] PlaneDirs =
            { "fly", "fly_up", "fly_down", "fly_left", "fly_right", "fly_up_left", "fly_up_right", "fly_down_left", "fly_down_right" };

        public static void PlaneDir(string m, out int h, out int v)
        {
            h = m.EndsWith("left") ? -1 : m.EndsWith("right") ? 1 : 0;
            v = m.StartsWith("fly_up") ? 1 : m.StartsWith("fly_down") ? -1 : 0;
        }

        private static void Plane(PState p, World w, string first, string then, float sw, Trace o)
        {
            float tx = p.tx, ty = p.ty, fx = p.fx, fy = p.fy;
            int n1 = (int)Math.Round(sw / Tick);
            PlaneDir(first, out int h1, out int v1);
            PlaneDir(then == "" ? first : then, out int h2, out int v2);
            o.x[0] = p.x;
            o.y[0] = p.y;
            for (int i = 1; i < N; i++)
            {
                if (p.stone <= 0f)
                {
                    int h = i <= n1 ? h1 : h2, v = i <= n1 ? v1 : v2;
                    float s = p.speed * (h != 0 && v != 0 ? 0.75f : 1f);
                    tx += h * s * Tick;
                    ty += v * s * Tick;
                    if (p.falloff)
                    {
                        fx += (tx - fx) * 0.25f;
                        fy += (ty - fy) * 0.25f;
                    }
                    else
                    {
                        fx += h * s * Tick;
                        fy += v * s * Tick;
                    }
                    tx = Clamp(tx, w.left + 70f, w.right - 30f);
                    ty = Clamp(ty, w.ground + 35f, w.ceiling - 65f);
                    if (fx < p.wallL) fx = p.wallL;
                    if (fx > p.wallR) fx = p.wallR;
                    if (fy > p.wallU) fy = p.wallU;
                    if (fy < p.wallD) fy = p.wallD;
                    if (Solids.Count > 0) Push(i, ref fx, ref fy);
                }
                o.x[i] = fx + p.offX;
                o.y[i] = fy + p.offY;
            }
            for (int i = 0; i < N; i++)
            {
                o.h[i] = p.h;
                o.feet[i] = o.y[i];
            }
        }

        public static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}

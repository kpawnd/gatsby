using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gatsby
{
    public struct Buttons
    {
        public int h, v;
        public bool jump, dash, shoot, lck, ex;
    }

    public sealed class Planner
    {
        public static readonly string[] First =
            { "stay", "run_left", "run_right", "jump", "jump_left", "jump_right", "dash_left", "dash_right", "duck", "hop", "hop_left", "hop_right" };
        private static readonly string[] JumpFirst = { "jump", "jump_left", "jump_right" };
        private const float Switch = 0.27f, Early = 0.6f, Safety = 10f, TurnCost = 0.3f, HomingPad = 120f, BodyDistance = 150f;
        private const float ExLock = 0.8f, ExMargin = 100f, ParryWindow = 0.2f, ParryPad = 25f, PitCost = 1100f, Turning = 200f;
        private const float WallRoom = 150f, LowRoom = 250f, NoHitCost = 1.2f, SwitchPull = 1f, HopHold = 4f / 60f, BulletHalf = 5f, ShotRange = 3000f;
        private static readonly int[] AimTicks = { 4, 12, 20, 28, 40, 52 };
        private static readonly Dictionary<string, float[]> MuzzleGround = new Dictionary<string, float[]>
        {
            { "forward", new[] { 78f, 64f } }, { "forward_run", new[] { 70f, 46f } }, { "up", new[] { 27f, 158f } },
            { "up_diag", new[] { 71f, 107f } }, { "up_diag_run", new[] { 73f, 107f } }, { "duck", new[] { 102f, 24f } },
        };
        private static readonly Dictionary<string, float[]> MuzzleAir = new Dictionary<string, float[]>
        {
            { "forward", new[] { 78f, 64f } }, { "up", new[] { 0f, 158f } }, { "up_diag", new[] { 71f, 107f } },
            { "down", new[] { 0f, -11f } }, { "down_diag", new[] { 71f, 20f } },
        };
        private static readonly Dictionary<string, float> AimAngle = new Dictionary<string, float>
        {
            { "forward", 0f }, { "forward_run", 0f }, { "duck", 0f }, { "up", 90f }, { "up_diag", 45f }, { "up_diag_run", 45f },
            { "down", -90f }, { "down_diag", -45f },
        };
        private static readonly float[] Raises = { 0f, 20f, 40f }, RaiseShares = { 0.25f, 0.5f, 0.25f };

        public string first = "stay", then = "stay";
        public float at = Switch;
        private float sw = Switch;
        private float earlyHorizon, hitMargin, noHitCost;
        private static readonly string[] LateFirst = { "stay", "run_left", "run_right" }, LateThen = { "jump", "jump_left", "jump_right" };
        public float cost, clear, delay, invulnUntil, touchT = -1f;
        public string blocker = "";
        private int scoreTouch, scoreBlock, scorePit, scoreParry = -1;
        public readonly List<string> table = new List<string>(128);
        public Trace path = new Trace();
        public Box target, star, tide;
        public float[] aim;
        public bool stoneMash, stone, shrink;
        private bool passSmall;
        private float passExtra;
        private PState big, small;
        private const float SuperMax = 50f;
        private int targetId, lastSide;
        private bool jumpHeld, lastDash, lastEx, parryUsed;
        private float parryAt = -1f;
        private float jumpUntil;
        private World w;
        private Me me;
        private PState ps;
        private List<Surface> surf;
        private Surface acesDeck;
        private bool[] curving = new bool[0];
        private float[] hx0 = new float[0], hx1 = new float[0], hy0 = new float[0], hy1 = new float[0];
        private const float Cull = 300f;
        private readonly Trace scratch = new Trace(), moveScratch = new Trace();
        private readonly float[] moved = new float[Sim.N];
        private int[] live = new int[256];
        internal long SearchTicks { get; private set; }
        private readonly ParryObjective objectives = new ParryObjective();
        private readonly List<Box> defensiveParries = new List<Box>();
        private Box parryGoal;
        private Vector2 parryApproach;

        public void Reset()
        {
            targetId = 0;
            lastSide = 0;
            jumpHeld = lastDash = lastEx = parryUsed = stone = stoneMash = shrink = false;
            parryAt = -1f;
            jumpUntil = invulnUntil = cost = clear = delay = 0f;
            touchT = -1f;
            first = then = "stay";
            blocker = "";
            target = null;
            aim = null;
            objectives.Reset();
            parryGoal = null;
        }

        public Buttons Decide(World world, List<Surface> surfaces)
        {
            SearchTicks = 0;
            w = world;
            me = w.me;
            surf = surfaces;
            ps = PState.Of(me);
            big = small = null;
            if (me.plane && me.bigSize.x > 0f)
            {
                big = Sized(false);
                small = Sized(true);
            }
            bool chainParry = (w.level is DicePalaceMainLevel || w.level is ChessLevel) && !Session.Off("parryobjective");
            if (me.grounded || chainParry && me.parryReady && !me.parrying && !jumpHeld) parryUsed = false;
            var b = new Buttons { shoot = true };
            if (me.usingEx)
            {
                jumpHeld = lastDash = lastEx = false;
                b.h = b.v = 0;
                return b;
            }
            if (me.plane) return Plane(b);
            Plan();
            lastSide = first.EndsWith("_left") ? -1 : first.EndsWith("_right") ? 1 : lastSide;
            bool hop = first.StartsWith("hop");
            string mv = Unhop(first);
            float hold = hop ? HopHold : Sim.JumpHoldMax;
            Sim.Player(ps, w, surf, mv, then, at, hold, delay, path);
            Rehome();
            if (mv == "run_left" || mv == "jump_left" || mv == "dash_left") b.h = -1;
            else if (mv == "run_right" || mv == "jump_right" || mv == "dash_right") b.h = 1;
            if (mv.StartsWith("jump") && me.grounded && delay == 0f)
            {
                b.jump = true;
                jumpUntil = w.time + (hop ? 0.5f * DecisionTime : Sim.JumpHoldMax);
            }
            else if (jumpHeld && w.time < jumpUntil && me.jumpHolding) b.jump = true;
            bool parry = !me.grounded && me.parryReady && (!chainParry || !me.parrying) &&
                         !parryUsed && !jumpHeld && !b.jump && !me.dashing && !mv.StartsWith("dash")
                         && PinkSoon(mv, then, delay, hold);
            if (parry)
            {
                b.jump = true;
                parryUsed = true;
                parryAt = w.time;
            }
            if (mv.StartsWith("dash") && delay > 0f && me.grounded && me.ducking) b.v = -1;
            if (mv.StartsWith("dash") && delay == 0f && !parry) b.dash = true;
            Box threat = Session.Off("incoming") ? null : Incoming();
            Box aimAt = threat ?? target;
            aim = null;
            if (mv == "duck")
            {
                b.v = -1;
                b.h = aimAt != null ? (aimAt.x >= me.x ? 1 : -1) : 0;
            }
            else if (me.dashing)
            {
                if (mv == "stay" && aimAt != null) b.h = aimAt.x >= me.x ? 1 : -1;
            }
            else if (!mv.StartsWith("dash"))
            {
                Aim(delay == 0f ? mv : "stay", aimAt, me.grounded, out int ah, out int av, out bool al);
                if (mv == "stay" && me.grounded)
                {
                    b.h = ah;
                    b.v = av;
                    b.lck = al;
                }
                else b.v = av;
            }
            if (acesDeck != null && me.grounded && b.jump && b.v < 0)
                b.v = 0; // Down + jump drops through the plane instead of jumping.
            if (w.level is MouseLevel && !Session.Off("mousecartroom") && me.grounded && b.jump && b.v < 0 &&
                w.player != null && w.player.transform.parent != null &&
                w.player.transform.parent.GetComponent<LevelPlatform>() != null)
                b.v = 0;
            if (target != null && threat == null && me.canEx && !lastEx && !b.jump && mv == "stay" && me.grounded && aim != null && StaySafe())
                b.ex = true;
            if (w.level is GraveyardLevel && !Session.Off("gravebeam") && !me.dashing &&
                blocker == "GraveyardLevelSplitDevilBeam" && touchT >= 0f && touchT <= 0.2f)
            {
                // Changing facing turns the incoming devil's beam into harmless light.
                b.h = -me.face;
                b.v = 0;
                b.lck = me.grounded;
                b.dash = b.ex = false;
            }
            jumpHeld = b.jump;
            lastDash = b.dash;
            lastEx = b.ex;
            return b;
        }

        private static float DecisionTime => Session.DecideEvery * Sim.Tick;

        private static string Unhop(string m) => m == "hop" ? "jump" : m == "hop_left" ? "jump_left" : m == "hop_right" ? "jump_right" : m;

        private PState Sized(bool shrunk)
        {
            PState s = ps.Clone();
            Vector2 size = shrunk ? me.smallSize : me.bigSize, off = shrunk ? me.smallOff : me.bigOff;
            s.w = size.x;
            s.h = size.y;
            s.speed = shrunk ? me.smallSpeed : me.bigSpeed;
            s.offX = off.x;
            s.offY = off.y;
            s.x = me.footX + off.x;
            s.y = me.footY + off.y;
            return s;
        }

        private bool ExLine()
        {
            if (target == null || Session.Off("planeex")) return false;
            bool ahead = target.x + target.w / 2 > me.muzzle.x + 40f;
            return ahead && (Math.Abs(target.y - me.muzzle.y) < target.h / 2 + 10f || me.superMeter >= SuperMax - 10f);
        }

        private Buttons Plane(Buttons b)
        {
            stone = me.stone > 0f;
            if (stone)
            {
                stoneMash = !stoneMash;
                first = then = "stone";
                b.h = me.lookX == 1 ? -1 : 1;
                b.jump = stoneMash;
                b.dash = !stoneMash;
                jumpHeld = false;
                return b;
            }
            Plan();
            if (big != null) ps = shrink ? small : big;
            Sim.Player(ps, w, surf, first, then, Switch, Sim.JumpHoldMax, 0f, path);
            Rehome();
            Sim.PlaneDir(first, out b.h, out b.v);
            b.dash = shrink;
            if (!me.parrying) parryUsed = false;
            if (!shrink && !me.shrunk && !parryUsed && !jumpHeld && PinkSoon(first, then, 0f, Sim.JumpHoldMax))
            {
                b.jump = true;
                parryUsed = true;
            }
            if (!shrink && !me.shrunk && !me.exBusy && !me.parrying && me.canEx && me.superMeter < SuperMax && !lastEx && !b.jump && touchT < 0f && ExLine())
                b.ex = true;
            jumpHeld = b.jump;
            lastEx = b.ex;
            return b;
        }

        private void Plan()
        {
            long start = RunProfile.Now;
            Search();
            SearchTicks = RunProfile.Now - start;
        }

        private void Search()
        {
            float early = Session.Knob("early", Early), safety = Session.Knob("safety", Safety);
            earlyHorizon = float.IsNaN(early) ? Early : Mathf.Clamp(early, Sim.Tick, 1f);
            hitMargin = float.IsNaN(safety) || float.IsInfinity(safety) ? Safety : Math.Max(0f, safety);
            noHitCost = Session.Knob("nohit", w.level is RobotLevel ? 10f : NoHitCost);
            acesDeck = surf.Find(s => s.deck);
            target = PickTarget();
            parryGoal = objectives.Select(w);
            defensiveParries.Clear();
            bool queenWall = w.level is ChessQueenLevel && !Session.Off("queenwall");
            bool planeLaser = w.level is AirplaneLevel && !Session.Off("aceslaser");
            if (queenWall || planeLaser)
                foreach (Box e in w.hazards)
                    if (e.Has(Kind.Pink) && !e.arming && !e.ghost &&
                        (queenWall && e.cls == "ChessQueenLevelLightning" ||
                         planeLaser && e.col != null && e.col.GetComponent<AirplaneLevelLaser>() != null))
                        defensiveParries.Add(e);
            parryApproach = Vector2.zero;
            if (parryGoal != null && w.level is ChessRookLevel)
                parryApproach = Session.Off("rookaim") ? new Vector2(-50f, -40f) : objectives.RookApproach(w, parryGoal, GoalAt(12));
            Box meteor = SallyMeteor();
            if (meteor != null) target = meteor;
            targetId = target != null ? target.id : 0;
            Box shootAt = meteor ?? (Session.Off("incoming") ? null : Incoming()) ?? target;
            if (shootAt == null && w.level is RobotLevel && !Session.Off("heliaim"))
                shootAt = w.hazards.Find(e => e.ghost && e.cls == "RobotLevelHelihead");
            FindGaps();
            if (curving.Length < w.hazards.Count) curving = new bool[w.hazards.Count * 2];
            if (live.Length < w.hazards.Count) live = new int[w.hazards.Count * 2];
            if (hx0.Length < w.hazards.Count)
            {
                hx0 = new float[w.hazards.Count * 2];
                hx1 = new float[w.hazards.Count * 2];
                hy0 = new float[w.hazards.Count * 2];
                hy1 = new float[w.hazards.Count * 2];
            }
            for (int j = 0; j < w.hazards.Count; j++)
            {
                Box e = w.hazards[j];
                curving[j] = Curving(e);
                float pad = curving[j] ? HomingPad : 0f, a0 = 1e9f, a1 = -1e9f, b0 = 1e9f, b1 = -1e9f;
                for (int i = 0; i < Sim.N; i++)
                {
                    a0 = Math.Min(a0, e.px[i] - e.pw[i] / 2);
                    a1 = Math.Max(a1, e.px[i] + e.pw[i] / 2);
                    b0 = Math.Min(b0, e.py[i] - e.ph[i] / 2);
                    b1 = Math.Max(b1, e.py[i] + e.ph[i] / 2);
                }
                hx0[j] = a0 - pad;
                hx1[j] = a1 + pad;
                hy0[j] = b0 - pad;
                hy1[j] = b1 + pad;
            }
            Sim.Solids.Clear();
            if (me.plane && !Session.Off("solids"))
                foreach (Box e in w.hazards)
                    if (e.col != null && e.layer >= 18 && e.layer <= 20 && !e.ghost) Sim.Solids.Add(e);
            Sim.Pinks.Clear();
            Sim.ParryFromLeft = parryGoal != null && w.level is ChessRookLevel;
            float left = ParryWindow - (w.time - parryAt);
            Sim.ParryLive = !me.plane && me.parrying && parryAt >= 0f && left > 0f && !Session.Off("parrylag");
            Sim.ParryUntil = Sim.ParryLive ? (int)(left * 60) : Sim.N;
            Sim.ParryOk = !me.plane && (Sim.ParryLive || !me.parrying && (me.grounded || me.parryReady)) && !Session.Off("parrybounce");
            if (Sim.ParryOk)
            {
                Sim.Pinks.AddRange(defensiveParries);
                if (parryGoal != null)
                {
                    if (parryGoal.Has(Kind.Pink)) Sim.Pinks.Add(parryGoal);
                }
                else
                {
                    foreach (Box e in w.switches)
                        if (Math.Abs(e.x - me.x) < 700f && !Saved(e)) Sim.Pinks.Add(e);
                    if (Session.Switches.Contains("hazardbounce-on") ||
                        w.level is DicePalaceMainLevel && !Session.Off("parryobjective"))
                        foreach (Box e in w.hazards)
                            if (e.Has(Kind.Pink) && Math.Max(e.w, e.h) <= 160f && Math.Abs(e.x - me.x) < 700f) Sim.Pinks.Add(e);
                }
                if (Sim.Pinks.Count == 0) Sim.ParryOk = false;
            }
            cost = float.PositiveInfinity;
            shrink = passSmall = false;
            passExtra = 0f;
            if (big != null) ps = big;
            first = then = "stay";
            delay = 0f;
            keptBounce = false;
            at = sw = Switch;
            table.Clear();
            bool jumpForLift = acesDeck != null && me.jumpReady && !me.dashing && !jumpHeld && DeckLiftSoon();
            string[] firsts = me.plane ? Sim.PlaneDirs : jumpForLift ? JumpFirst : First;
            bool bounce = Sim.ParryOk;
            Sim.ParryOk = false;
            Pass(firsts, shootAt);
            if ((touchT >= 0f || parryGoal != null) && bounce)
            {
                Sim.ParryOk = true;
                Pass(firsts, shootAt);
            }
            if (small != null && !Session.Off("shrink") && !me.parrying && !me.exBusy && me.shrinkState != 2 && (touchT >= 0f || me.shrunk))
            {
                ps = small;
                passSmall = true;
                passExtra = Session.Knob("shrinkcost", 0.6f);
                Pass(firsts, shootAt);
                passSmall = false;
                passExtra = 0f;
                ps = big;
            }
            if (touchT < 0f || me.plane || !me.grounded || me.dashing || jumpForLift || Session.Off("latejump"))
            {
                Sim.ParryOk = keptBounce;
                return;
            }
            foreach (string f in LateFirst)
                foreach (string t in LateThen)
                    for (int k = 1; k <= 10; k++)
                    {
                        sw = Switch + k * 4 * Sim.Tick;
                        float c = Score(f, t, 0f, shootAt, out float cl);
                        if (scoreTouch < 0 || scoreParry >= 0) table.Add(f + ">" + t + "@" + k + " " + c.ToString("0") + (scoreParry >= 0 ? " par@" + scoreParry : "") +
                                                                       (scoreTouch >= 0 ? " hit@" + scoreTouch + ":" + w.hazards[scoreBlock].cls : ""));
                        Keep(f, t, 0f, c, cl);
                    }
            sw = Switch;
            Sim.ParryOk = keptBounce;
        }

        private bool keptBounce;

        private void Pass(string[] firsts, Box shootAt)
        {
            foreach (string f in firsts)
            {
                float d = Option(f);
                if (d < 0f) continue;
                foreach (string t in FollowUps(f))
                {
                    float c = Score(f, t, d, shootAt, out float cl);
                    table.Add((passSmall ? "~" : "") + f + ">" + t + " " + c.ToString("0") + (scorePit >= 0 ? " pit@" + scorePit : "") + (scoreParry >= 0 ? " par@" + scoreParry : "") +
                              (scoreTouch >= 0 ? " hit@" + scoreTouch + ":" + w.hazards[scoreBlock].cls : ""));
                    Keep(f, t, d, c, cl);
                }
            }
        }

        private void Keep(string f, string t, float d, float c, float cl)
        {
            if (c >= cost) return;
            keptBounce = Sim.ParryOk;
            shrink = passSmall;
            cost = c;
            first = f;
            then = t;
            delay = d;
            clear = cl;
            at = sw;
            touchT = scoreTouch >= 0 ? Sim.T[scoreTouch] : -1f;
            blocker = scoreBlock >= 0 ? w.hazards[scoreBlock].cls : "";
        }

        public readonly List<Vector2> gaps = new List<Vector2>();

        private void FindGaps()
        {
            gaps.Clear();
            if (!me.plane || Session.Off("gaps")) return;
            if (!Session.Off("orbgate"))
                foreach (Box e in w.hazards)
                    if (e.comp is RobotLevelOrb orb && e.x > me.x && Exact.Get<bool>(orb, "activeShields")) gaps.Add(new Vector2(e.x, e.y));
            var cols = new Dictionary<string, List<Box>>();
            foreach (Box e in w.hazards)
            {
                if (e.arming || e.ghost || e.vx > -50f || e.x < me.x) continue;
                string key = e.cls + "@" + Mathf.RoundToInt(e.x / 40f);
                if (!cols.TryGetValue(key, out var list)) cols[key] = list = new List<Box>();
                list.Add(e);
            }
            float need = me.h + 30f;
            foreach (var list in cols.Values)
            {
                if (list.Count < 3) continue;
                list.Sort((a, b) => a.y.CompareTo(b.y));
                float lo = w.ground, bestY = float.NaN, bestD = float.MaxValue;
                for (int i = 0; i <= list.Count; i++)
                {
                    float hi = i < list.Count ? list[i].y - list[i].h / 2 : w.ceiling;
                    if (hi - lo >= need)
                    {
                        float cy = (lo + hi) / 2, d = Math.Abs(cy - me.y);
                        if (d < bestD)
                        {
                            bestD = d;
                            bestY = cy;
                        }
                    }
                    if (i < list.Count) lo = Math.Max(lo, list[i].y + list[i].h / 2);
                }
                if (!float.IsNaN(bestY)) gaps.Add(new Vector2(list[0].x, bestY));
            }
        }

        private float Option(string m)
        {
            if (me.plane) return 0f;
            bool busy = me.dashing || me.usingEx;
            string mv = Unhop(m);
            if (mv.StartsWith("jump"))
            {
                if (!me.grounded || busy) return -1f;
                return jumpHeld ? DecisionTime : 0f;
            }
            if (mv.StartsWith("dash"))
            {
                if (busy || !me.dashReady) return -1f;
                int d = mv == "dash_left" ? -1 : 1;
                return d != me.face || lastDash ? DecisionTime : 0f;
            }
            return 0f;
        }

        private List<string> FollowUps(string f)
        {
            if (me.plane) return new List<string>(Sim.PlaneDirs);
            var o = new List<string> { "stay", "run_left", "run_right" };
            string mv = Unhop(f);
            if (mv.StartsWith("dash") && me.grounded)
            {
                o.Add("duck");
                return o;
            }
            if (mv.StartsWith("jump") || mv.StartsWith("dash")) return o;
            if (me.grounded) o.AddRange(new[] { "jump", "jump_left", "jump_right", "duck" });
            if (!me.dashing && me.dashReady)
            {
                int face = f == "run_left" ? -1 : f == "run_right" ? 1 : me.face;
                o.Add(face < 0 ? "dash_left" : "dash_right");
            }
            return o;
        }

        private float Score(string f, string t, float d, Box shootAt, out float minGap)
        {
            bool hop = f.StartsWith("hop");
            string mv = Unhop(f);
            float hold = hop ? HopHold : Sim.JumpHoldMax, pw = ps.w;
            Trace p = scratch;
            Sim.Player(ps, w, surf, mv, t, sw, hold, d, p);
            List<Surface> surfUsed = surf;
            if (w.switches.Count > 0 && !me.plane && !Session.Off("switchmove"))
            {
                List<Surface> alt = SwitchMove(mv, t, d, p);
                if (alt != null)
                {
                    Sim.Player(ps, w, alt, mv, t, sw, hold, d, moveScratch);
                    p = moveScratch;
                    surfUsed = alt;
                }
            }
            float inv = Session.Off("exactinv") ? Math.Max(0f, invulnUntil - w.time) : me.invLeft;
            const int N = Sim.N;
            float px0 = 1e9f, px1 = -1e9f, py0 = 1e9f, py1 = -1e9f;
            for (int i = 0; i < N; i++)
            {
                px0 = Math.Min(px0, p.x[i] - pw / 2);
                px1 = Math.Max(px1, p.x[i] + pw / 2);
                py0 = Math.Min(py0, p.y[i] - p.h[i] / 2);
                py1 = Math.Max(py1, p.y[i] + p.h[i] / 2);
            }
            int nLive = 0;
            for (int j = 0; j < w.hazards.Count; j++)
            {
                Box e = w.hazards[j];
                if (e.aimAt >= 0)
                {
                    Exact.AimAt(e, p.x[e.aimAt], p.y[e.aimAt]);
                    live[nLive++] = j;
                    continue;
                }
                if (e.homer != null)
                {
                    Exact.Home(e, p.x, p.y);
                    if (e.homer.boom != null) bombs.Add(e);
                    live[nLive++] = j;
                    continue;
                }
                bool far = hx0[j] > px1 + Cull || hx1[j] < px0 - Cull || hy0[j] > py1 + Cull || hy1[j] < py0 - Cull;
                if (!far) live[nLive++] = j;
            }
            Bombs();
            int parryAt = ParryGate(p, pw, nLive);
            scoreParry = p.parryTick;
            int early = (int)(earlyHorizon * 60) + 1, firstTouch = -1, earlyTicks = 0, block = -1, inside = 0, escape = -1, again = -1, soft = 0;
            float margin = 0f;
            float duckFlameAllowance = w.level is MouseLevel && !Session.Off("mouseflameclearance") ? Math.Max(0f, hitMargin - 3f) : 0f;
            minGap = 1e6f;
            for (int i = 0; i < N; i++)
            {
                float g = float.PositiveInfinity;
                int gj = -1;
                bool softIn = false;
                if (Sim.T[i] >= inv)
                    for (int q = 0; q < nLive; q++)
                    {
                        int j = live[q];
                        Box e = w.hazards[j];
                        if (parryAt >= 0 && i >= parryAt && gated[j]) continue;
                        if (p.ducking[i] && e.cls == "PirateLevelBoatBeam") continue;
                        float pad = curving[j] ? HomingPad * Sim.T[i] : 0f;
                        float gx = Math.Max(0f, Math.Abs(e.px[i] - p.x[i]) - (e.pw[i] + pw) / 2f - pad);
                        float gy = Math.Max(0f, Math.Abs(e.py[i] - p.y[i]) - (e.ph[i] + p.h[i]) / 2f - pad);
                        float gap = (float)Math.Sqrt(gx * gx + gy * gy);
                        // The low flame clears a grounded duck by less than the usual safety margin.
                        if (duckFlameAllowance > 0f && p.ducking[i] && e.cls == "MouseLevelFlame")
                            gap += duckFlameAllowance;
                        if ((e.arming && !e.ghost || e.soft) && !Session.Off("soft"))
                        {
                            if (gap <= 0f) softIn = true;
                            continue;
                        }
                        if (gap < g)
                        {
                            g = gap;
                            gj = j;
                        }
                    }
                if (softIn) soft++;
                g -= hitMargin;
                if (g < minGap) minGap = g;
                if (g <= 0f)
                {
                    if (firstTouch < 0)
                    {
                        firstTouch = i;
                        block = gj;
                    }
                    if (i < early) earlyTicks++;
                    if (escape < 0) inside++;
                    else if (again < 0) again = i;
                }
                else if (firstTouch == 0 && escape < 0) escape = i;
                if (i < early) margin += (float)Math.Exp(-(float.IsInfinity(g) ? 1e6f : g) / 40f);
            }
            scoreTouch = firstTouch;
            scoreBlock = block;
            scorePit = p.pitTick;
            float c = 0f;
            if (firstTouch > 0 || firstTouch == 0 && (Session.Off("inside") || me.shrunk && !passSmall))
            {
                float th = Sim.T[Math.Max(firstTouch, 1)];
                c += (th <= earlyHorizon ? 1000f : 200f) * (1.5f - th) + 20f * earlyTicks;
            }
            else if (firstTouch == 0)
            {
                c += 600f + 30f * inside;
                if (again > 0) c += (Sim.T[again] <= earlyHorizon ? 1000f : 200f) * (1.5f - Sim.T[again]);
            }
            c += 3f * margin / early + Session.Knob("soft", 8f) * soft;
            if (p.pitTick >= 0)
            {
                int k = Math.Min(p.pitTick, N - 1);
                float near = 1000f;
                foreach (Surface s in surfUsed) near = Math.Min(near, Math.Max(Math.Max(s.x0 + s.dx[k] - p.x[k], p.x[k] - (s.x1 + s.dx[k])), 0f));
                float pitCost = acesDeck != null ? 2f * PitCost : PitCost;
                // On Grim's clouds, a dash away from a projectile can commit the player
                // to a pit well before the next decision has a reachable landing.
                if (w.level is DragonLevel && !Session.Off("dragonpit")) pitCost = 2.5f * PitCost;
                c += pitCost + 2f * near;
            }
            int km = Math.Min(N - 1, (int)(sw * 60));
            if (parryGoal != null)
            {
                float reach = float.PositiveInfinity;
                for (int i = 0; i < N; i++)
                {
                    Vector2 goal = GoalAt(i) + parryApproach;
                    float dx = goal.x - p.x[i], dy = goal.y - p.y[i];
                    float distance = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (!me.plane && p.grounded[i] && parryGoal.Has(Kind.Pink)) distance += 90f;
                    reach = Math.Min(reach, distance + 2f * i);
                }
                Vector2 next = GoalAt(km) + parryApproach;
                float remainX = next.x - p.x[km], remainY = next.y - p.y[km];
                c += 0.1f * reach + 0.02f * (float)Math.Sqrt(remainX * remainX + remainY * remainY);
                if (p.parryBox == parryGoal) c -= 10f;
            }
            else if (target != null)
            {
                c += noHitCost * (1f - PlanShare(p, mv, t, shootAt ?? target));
                float gapX = Math.Abs(p.x[km] - target.x) - (target.w + pw) / 2, gapY = Math.Abs(p.y[km] - target.y) - (target.h + p.h[km]) / 2;
                if (gapX < BodyDistance && gapY < BodyDistance) c += 2f * (1f - Math.Max(gapX, 0f) / BodyDistance);
                if (w.level is MouseLevel && target.owner == nameof(MouseLevelBrokenCanMouse) && !Session.Off("mouselowroute"))
                {
                    // Prefer the lower lane: the upper platform sits at flamethrower height.
                    float high = Math.Max(p.feet[km], p.feet[N - 1]) - (w.ground + 175f);
                    c += 16f * Mathf.Clamp01(high / 125f);
                }
            }
            else if (shootAt != null && shootAt.ghost && shootAt.cls == "RobotLevelHelihead")
            {
                c += noHitCost * (1f - PlanShare(p, mv, t, shootAt));
            }
            else if (w.switches.Count > 0 &&
                (!(w.level is ChessKnightLevel) || Session.Off("parryobjective") || Session.Off("knightwindow")))
            {
                float reach = float.PositiveInfinity;
                foreach (Box e in w.switches)
                    for (int i = 0; i < N; i++)
                    {
                        float gx = Math.Max(0f, Math.Abs(e.x - p.x[i]) - (e.w + pw) / 2f), gy = Math.Max(0f, Math.Abs(e.y - p.y[i]) - (e.h + p.h[i]) / 2f);
                        reach = Math.Min(reach, (float)Math.Sqrt(gx * gx + gy * gy));
                    }
                c += SwitchPull * reach / 100f;
            }
            else if (w.level is ChessRookLevel && !Session.Off("parryobjective"))
            {
                // Intercept incoming heads nearer the Rook, so a return has less ground to cover.
                c += 0.025f * Math.Abs(p.x[km] - (w.right - 300f));
            }
            if (star != null) c += Session.Knob("starpull", 1f) * Math.Abs(p.x[N - 1] - star.x) / 100f;
            if (tide != null && firstTouch < 0)
            {
                float dir = Math.Sign(tide.px[N - 1] - tide.px[0]), back = tide.px[N - 1] - dir * tide.pw[N - 1] / 2;
                if (dir != 0f && (p.x[N - 1] - back) * dir >= -pw / 2) c += Session.Knob("wavedoom", 200f);
            }
            if (w.hasPit && !me.plane)
            {
                float above = p.feet[N - 1] - Sim.PitLine(ps, w);
                if (above < LowRoom) c += 2f * (1f - Math.Max(above, 0f) / LowRoom);
                if (w.level is AirplaneLevel && !Session.Off("deckcenter") && surfUsed.Count == 1)
                {
                    Surface deck = surfUsed[0];
                    float middle = (deck.x0 + deck.x1) / 2f;
                    float allowance = (deck.x1 - deck.x0) / 4f;
                    c += 0.02f * Math.Max(0f, Math.Abs(p.x[km] - middle - deck.dx[km]) - allowance);
                }
                if (acesDeck != null && p.pitTick < 0)
                    for (int i = 1; i < N; i++)
                    {
                        if (!p.grounded[i] || p.grounded[i - 1]) continue;
                        float xOnDeck = p.x[i] - acesDeck.dx[i];
                        float edgeRoom = Math.Min(xOnDeck - acesDeck.x0, acesDeck.x1 - xOnDeck);
                        c += 0.25f * Math.Max(0f, pw - edgeRoom);
                        break;
                    }
            }
            foreach (var gp in gaps)
            {
                float urgency = Mathf.Clamp01(1f - (gp.x - p.x[N - 1]) / 1400f);
                float off = 0f;
                for (int i = 0; i < N; i++) off += Math.Abs(p.y[i] - gp.y);
                c += 3f * urgency * off / N / 100f;
            }
            float room = Math.Min(Math.Min(p.x[km] - w.left, w.right - p.x[km]), Math.Min(p.x[N - 1] - w.left, w.right - p.x[N - 1])) - pw / 2;
            float wallRoom = Session.Knob("wallroom", WallRoom);
            if (room < wallRoom) c += Session.Knob("wall", 1.5f) * (1f - Math.Max(room, 0f) / wallRoom);
            if (me.plane && !Session.Off("planeroom"))
            {
                float lo = Math.Max(w.ground + 35f, me.wallD), hi = Math.Min(w.ceiling - 65f, me.wallU), roomY = float.MaxValue, yRoom = Session.Knob("yroom", 150f);
                bool up = target != null && target.y > hi - yRoom && !Session.Off("edgetarget"), down = target != null && target.y < lo + yRoom && !Session.Off("edgetarget");
                for (int i = km; i < N; i += N - 1 - km) roomY = Math.Min(roomY, Math.Min(down ? float.MaxValue : p.y[i] - lo, up ? float.MaxValue : hi - p.y[i]));
                if (roomY < yRoom) c += Session.Knob("ywall", 1.5f) * (1f - Math.Max(roomY, 0f) / yRoom);
            }
            if (mv.StartsWith("jump") || mv.StartsWith("dash")) c += 0.3f;
            else if (mv != "stay" && mv != "fly") c += 0.1f;
            int side = mv.EndsWith("_left") ? -1 : mv.EndsWith("_right") ? 1 : 0;
            if (side != 0 && lastSide != 0 && side != lastSide) c += TurnCost;
            if (t.StartsWith("jump") || t.StartsWith("dash"))
            {
                c += 0.2f;
                if (!mv.StartsWith("jump") && !mv.StartsWith("dash")) c += 0.6f;
            }
            else if (t != "stay" && t != "fly") c += 0.05f;
            return c + passExtra;
        }

        private List<Surface> SwitchMove(string mv, string t, float d, Trace p)
        {
            int earliest = ParryEarliest(mv, t, d);
            if (earliest < 0) return null;
            int best = -1;
            Box hit = null;
            foreach (Box sw in w.switches)
                for (int i = earliest; i < Sim.N && (best < 0 || i < best); i++)
                {
                    if (p.grounded[i]) continue;
                    if (Math.Abs(sw.x - p.x[i]) <= (sw.w + ps.w) / 2 + ParryPad && Math.Abs(sw.y - p.y[i]) <= (sw.h + p.h[i]) / 2 + ParryPad)
                    {
                        best = i;
                        hit = sw;
                    }
                }
            if (hit == null || !Exact.CarMove(w, hit, out Box car, moved, best)) return null;
            return Sim.Surfaces(w, car, moved);
        }

        private int ParryEarliest(string mv, string t, float d)
        {
            if (parryUsed || mv.StartsWith("dash") || t.StartsWith("dash") || me.dashing) return -1;
            int hold = (int)Math.Round(Sim.JumpHoldMax / Sim.Tick), press = Session.DecideEvery;
            if (!me.grounded) return me.parryReady ? (jumpHeld ? press : 0) : -1;
            if (mv.StartsWith("jump")) return (int)Math.Round(d / Sim.Tick) + 1 + hold + press;
            if (t.StartsWith("jump")) return (int)Math.Round(Switch / Sim.Tick) + hold + press;
            return -1;
        }

        private void Rehome()
        {
            foreach (Box e in w.hazards)
                if (e.homer != null)
                {
                    Exact.Home(e, path.x, path.y);
                    if (e.homer.boom != null) bombs.Add(e);
                }
            Bombs();
        }

        private readonly List<Box> bombs = new List<Box>();

        private void Bombs()
        {
            if (bombs.Count > 1) Exact.Burst(bombs);
            bombs.Clear();
        }

        private bool[] gated = new bool[0];

        private int ParryGate(Trace p, float pw, int nLive)
        {
            if (!me.plane)
            {
                if (p.parryTick < 0 || p.parryBox == null || !p.parryBox.Has(Kind.Hazard)) return -1;
                if (gated.Length < w.hazards.Count) gated = new bool[w.hazards.Count * 2];
                Transform pr = p.parryBox.comp != null ? p.parryBox.comp.transform : p.parryBox.col != null ? p.parryBox.col.transform : null;
                for (int j = 0; j < w.hazards.Count; j++)
                {
                    Box e = w.hazards[j];
                    gated[j] = e == p.parryBox || pr != null && e.col != null && e.col.transform.IsChildOf(pr);
                }
                return p.parryTick;
            }
            if (Session.Off("parrygate") || passSmall) return -1;
            int lo = me.parrying ? 0 : me.parryReady ? 2 : 20, hi = me.parrying ? 12 : Sim.N;
            int at = -1, pj = -1;
            for (int q = 0; q < nLive; q++)
            {
                Box e = w.hazards[live[q]];
                if (!e.Has(Kind.Pink) || Math.Max(e.w, e.h) > 160f) continue;
                for (int i = 0; i < Sim.N && (at < 0 || i < at); i++)
                    if (Math.Abs(e.px[i] - p.x[i]) - (e.pw[i] + pw) / 2 - ParryPad <= 0f && Math.Abs(e.py[i] - p.y[i]) - (e.ph[i] + p.h[i]) / 2 - ParryPad <= 0f)
                    {
                        at = i;
                        pj = live[q];
                        break;
                    }
            }
            if (at < lo || at > hi) return -1;
            if (gated.Length < w.hazards.Count) gated = new bool[w.hazards.Count * 2];
            Box g = w.hazards[pj];
            Transform root = g.comp != null ? g.comp.transform : g.col != null ? g.col.transform : null;
            for (int j = 0; j < w.hazards.Count; j++)
            {
                Box e = w.hazards[j];
                gated[j] = j == pj || root != null && e.col != null && e.col.transform.IsChildOf(root) ||
                           e.ghost && e.owner == g.cls && Math.Abs(e.x - g.x) < 80f;
            }
            return at;
        }

        private bool PinkSoon(string mv, string t, float d, float hold)
        {
            if (parryGoal == null && defensiveParries.Count == 0 && w.switches.Count == 0 && !w.hazards.Exists(e => e.Has(Kind.Pink))) return false;
            bool goalReady = parryGoal != null && (!(w.level is ChessQueenLevel) || QueenCannonOnTarget(parryGoal));
            // Check the activation window along the path before any simulated bounce.
            bool bounce = Sim.ParryOk;
            if (defensiveParries.Count > 0) Sim.ParryOk = false;
            try { Sim.Player(ps, w, surf, mv, t, Switch, hold, d, scratch); }
            finally { Sim.ParryOk = bounce; }
            int lag = Session.Off("parrylag") ? 0 : 1, n = Math.Min(Sim.N, lag + (int)(Session.Knob("parrywin", Session.Off("parrylag") ? ParryWindow : 0.15f) * 60));
            float pw = ps.w;
            for (int i = lag; i < n; i++)
            {
                foreach (Box threat in defensiveParries)
                    if (Sim.ParryHits(threat, threat.px[i], threat.py[i], threat.pw[i], threat.ph[i], scratch.x[i], scratch.y[i], pw, ps.h))
                        return true;
                if (parryGoal != null)
                {
                    if (!goalReady) continue;
                    Vector2 goal = GoalAt(i);
                    if (w.level is ChessRookLevel && (scratch.x[i] > goal.x - 10f || scratch.y[i] > goal.y + 5f))
                        continue;
                    if (parryGoal.Has(Kind.Pink) && Sim.ParryHits(parryGoal, goal.x, goal.y, parryGoal.w, parryGoal.h, scratch.x[i], scratch.y[i], pw, ps.h))
                        return objectives.DiceParryReady(w, parryGoal, i);
                    continue;
                }
                if (w.level is DicePalaceFlyingMemoryLevel && !Session.Off("parryobjective")) return false;
                foreach (Box e in w.switches)
                    if (!Saved(e) && Sim.ParryHits(e, e.x, e.y, e.w, e.h, scratch.x[i], scratch.y[i], pw, ps.h)) return true;
                foreach (Box e in w.hazards)
                {
                    if (!e.Has(Kind.Pink) || Math.Max(e.w, e.h) > 160f) continue;
                    if (Sim.ParryHits(e, e.px[i], e.py[i], e.pw[i], e.ph[i], scratch.x[i], scratch.y[i], pw, ps.h)) return true;
                }
            }
            return false;
        }

        private bool DeckLiftSoon()
        {
            if (Session.Off("aceslift") || !(w.level is AirplaneLevel airplane) || !airplane.Rotating ||
                airplane.leader == null || airplane.leader.camRotatedHorizontally) return false;
            Animator animator = Exact.Get<Animator>(airplane, "leaderAnimator");
            if (animator == null) return false;
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.IsName("Rotate_Mid_ToVer")) return state.normalizedTime < 0.15f;
            if (!state.IsName("Rotate_Start_ToVer")) return false;
            float speed = state.speed * state.speedMultiplier * animator.speed;
            return speed > 0f && (1f - state.normalizedTime) * state.length / speed <= 0.18f;
        }

        private static bool QueenCannonOnTarget(Box goal)
        {
            var cannon = goal.col != null ? goal.col.GetComponentInParent<ChessQueenLevelCannon>() : null;
            if (cannon == null) return true;
            var queen = Exact.Get<ChessQueenLevelQueen>(cannon, "queen");
            Transform muzzle = Exact.Get<Transform>(cannon, "bulletSpawnPoint");
            Transform barrel = Exact.Get<Transform>(cannon, "barrelTransform");
            if (queen == null || muzzle == null || barrel == null) return true;
            var collider = queen.GetComponent<Collider2D>();
            if (collider == null || !collider.enabled) return true;
            Bounds bounds = collider.bounds;
            Vector3 origin = muzzle.position, direction = barrel.up;
            Slab(origin.x, direction.x, bounds.center.x, bounds.extents.x + 25f, out float left, out float right);
            Slab(origin.y, direction.y, bounds.center.y, bounds.extents.y + 25f, out float near, out float far);
            return Math.Max(left, near) <= Math.Min(right, far);
        }

        private Vector2 GoalAt(int tick)
        {
            if (parryGoal.Has(Kind.Hazard))
                return new Vector2(parryGoal.px[tick], parryGoal.py[tick]);
            float time = Math.Min(Sim.T[tick], 0.3f);
            return new Vector2(parryGoal.x + parryGoal.vx * time, parryGoal.y + parryGoal.vy * time);
        }

        private bool StaySafe()
        {
            Sim.Player(ps, w, surf, "stay", "stay", Switch, Sim.JumpHoldMax, 0f, scratch);
            int n = (int)(ExLock * 60) + 1;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < w.hazards.Count; j++)
                {
                    Box e = w.hazards[j];
                    float pad = curving[j] ? HomingPad * Sim.T[i] : 0f;
                    float gx = Math.Max(0f, Math.Abs(e.px[i] - scratch.x[i]) - (e.pw[i] + ps.w) / 2f - pad);
                    float gy = Math.Max(0f, Math.Abs(e.py[i] - scratch.y[i]) - (e.ph[i] + scratch.h[i]) / 2f - pad);
                    if (Math.Sqrt(gx * gx + gy * gy) <= ExMargin) return false;
                }
            return true;
        }

        private static bool Curving(Box e)
        {
            if (!e.Has(Kind.Projectile) || e.exact) return false;
            if (!e.tickOk) return true;
            float speed = (float)Math.Sqrt(e.vx * e.vx + e.vy * e.vy);
            return speed >= 1f && Math.Abs(e.vx * e.ay - e.vy * e.ax) / speed > Turning;
        }

        private bool Saved(Box e) => tide == null && w.level is SallyStagePlayLevel && e.col != null && !Session.Off("starsave") && e.col.GetComponentInParent<SallyStagePlayLevelMeteor>() != null;

        private SallyStagePlayLevelAngel angel;
        private Level angelLevel;

        private Box SallyMeteor()
        {
            star = tide = null;
            if (!(w.level is SallyStagePlayLevel) || Session.Off("meteortarget")) return null;
            if (angelLevel != w.level || angel == null && Time.frameCount % 30 == 0)
            {
                angelLevel = w.level;
                angel = UnityEngine.Object.FindObjectOfType<SallyStagePlayLevelAngel>();
            }
            if (angel == null || !angel.isActiveAndEnabled) return null;
            bool wave = Exact.Get<int>(angel, "nextAttack") == 2 || Intent.Val(angel, "state") is SallyStagePlayLevelAngel.State st && st == SallyStagePlayLevelAngel.State.Wave;
            if (!wave) return null;
            Box best = null;
            float d = float.MaxValue;
            foreach (Box e in w.switches)
                if (e.col != null && e.col.GetComponentInParent<SallyStagePlayLevelMeteor>() != null && Math.Abs(e.x - me.x) < d)
                {
                    d = Math.Abs(e.x - me.x);
                    best = e;
                }
            if (best != null)
            {
                if (Session.Off("staranchor")) return null;
                star = best;
                if (!Session.Off("wavedoom")) tide = w.hazards.Find(e => e.cls == "SallyStagePlayLevelWave");
                return null;
            }
            foreach (Box e in w.hazards)
                if (e.comp is SallyStagePlayLevelMeteor m && m.state == SallyStagePlayLevelMeteor.State.Meteor && Math.Abs(e.x - me.x) < d)
                {
                    d = Math.Abs(e.x - me.x);
                    best = e;
                }
            return best;
        }

        private static bool Immune(Box e)
        {
            if (Session.Off("immune")) return false;
            Component c = e.comp;
            if (c == null && e.col != null) c = e.col.GetComponentInParent<RobotLevelRobotBodyPart>();
            return c is RobotLevelRobotBodyPart bp && Convert.ToInt32(Exact.Get<object>(bp, "current")) != 0;
        }

        private Box PickTarget()
        {
            if (w.level is DicePalaceBoozeLevel && !Session.Off("boozetumbler"))
            {
                Box tumbler = w.shootable.Find(e => e.comp is DicePalaceBoozeLevelTumbler);
                if (tumbler != null) return tumbler;
            }
            if (w.level is RobotLevel && !Session.Off("robotorder"))
            {
                // Clear the antenna before turning the hatch into a homing-bomb launcher.
                Box antenna = null, chest = null;
                foreach (Box e in w.shootable)
                {
                    if (Immune(e)) continue;
                    if (e.comp is RobotLevelRobotHead) antenna = e;
                    else if (e.comp is RobotLevelRobotChest) chest = e;
                }
                if (antenna != null || chest != null) return antenna ?? chest;
            }
            bool tagged = w.shootable.Exists(e => e.bossPart);
            Box best = null;
            float area = 0f;
            foreach (Box e in w.shootable)
            {
                if (tagged && !e.bossPart || Immune(e)) continue;
                if (e.id == targetId) return e;
                if (e.w * e.h > area)
                {
                    best = e;
                    area = e.w * e.h;
                }
            }
            return best;
        }

        private Box Incoming()
        {
            Box best = null;
            float dist = 450f;
            foreach (Box e in w.hazards)
            {
                if (!e.Has(Kind.Damageable) || e.bossPart) continue;
                float dx = e.x - me.x, dy = e.y - me.y, d = (float)Math.Sqrt(dx * dx + dy * dy);
                float closing = -(dx * e.vx + dy * e.vy) / (d + 1e-6f);
                bool resting = e.Has(Kind.Projectile) && Math.Sqrt(e.vx * e.vx + e.vy * e.vy) < 30f, hunt = me.plane && e.homer != null && !e.ghost && !Session.Off("huntbomb");
                float rank = hunt ? d - 1000f : d;
                if (rank < dist && (hunt || closing > 50f || resting))
                {
                    best = e;
                    dist = rank;
                }
            }
            return best;
        }

        private static void Slab(float m, float d, float c, float half, out float lo, out float hi)
        {
            if (Math.Abs(d) < 1e-9f)
            {
                bool inside = Math.Abs(m - c) <= half;
                lo = inside ? 0f : 1f;
                hi = inside ? ShotRange : 0f;
                return;
            }
            float a = (c - half - m) / d, b = (c + half - m) / d;
            lo = Math.Max(0f, Math.Min(a, b));
            hi = Math.Min(ShotRange, Math.Max(a, b));
        }

        public static float ShotShare(float fx, float fy, int face, string aimName, bool grounded, Box t, float half = BulletHalf)
        {
            var table = grounded ? MuzzleGround : MuzzleAir;
            if (t == null || !table.TryGetValue(aimName, out float[] mz)) return 0f;
            double ang = AimAngle[aimName] * Math.PI / 180.0;
            Slab(fx + mz[0] * face, (float)Math.Cos(ang) * face, t.x, t.w / 2 + half, out float lx, out float hx);
            float s = 0f;
            for (int k = 0; k < 3; k++)
            {
                Slab(fy + mz[1] + Raises[k], (float)Math.Sin(ang), t.y, t.h / 2 + half, out float ly, out float hy);
                if (Math.Max(lx, ly) <= Math.Min(hx, hy)) s += RaiseShares[k];
            }
            return s;
        }

        private static List<KeyValuePair<string, int>> AimsFor(string m, bool grounded)
        {
            var o = new List<KeyValuePair<string, int>>();
            void Add(int f, params string[] names) { foreach (string a in names) o.Add(new KeyValuePair<string, int>(a, f)); }
            if (m == "duck") Add(0, "duck");
            else if (!grounded || m.StartsWith("jump"))
            {
                if (m == "jump_left" || m == "jump_right") Add(m == "jump_left" ? -1 : 1, "forward", "up_diag", "down_diag");
                else Add(0, "forward", "up", "up_diag", "down", "down_diag");
            }
            else if (m == "stay") Add(0, "forward", "up", "up_diag");
            else if (m.StartsWith("run")) Add(m == "run_left" ? -1 : 1, "forward_run", "up_diag_run");
            else Add(m == "dash_left" ? -1 : 1, "forward");
            return o;
        }

        private static bool CanTurnInPlace(string m, bool grounded) => grounded && (m == "stay" || m == "duck");

        private float PlanShare(Trace p, string mv, string t, Box tg)
        {
            if (me.plane)
            {
                float hits = 0f;
                bool heli = !Session.Off("heliaim") && tg.cls == "RobotLevelHelihead";
                bool ahead = heli && tg.exact || tg.homer != null && !Session.Off("aimahead");
                foreach (int k in AimTicks)
                {
                    float tx = ahead ? tg.px[k] : tg.x, ty = ahead ? tg.py[k] : tg.y, tw = ahead ? tg.pw[k] : tg.w, th = ahead ? tg.ph[k] : tg.h;
                    if (ty > 1e5f) continue;
                    float horizontal = tx + tw / 2 - (p.x[k] + me.w / 2);
                    float vertical = Math.Abs(ty - p.feet[k]) - th / 2 - BulletHalf;
                    if (heli)
                        hits += Mathf.Clamp01(1f + horizontal / 200f) * Mathf.Clamp01(1f - vertical / 200f);
                    else if (horizontal > 0f && vertical <= 0f) hits++;
                }
                return hits / AimTicks.Length;
            }
            int sw = (int)Math.Round(Switch * 60);
            int faceFirst = mv.EndsWith("_left") ? -1 : mv.EndsWith("_right") ? 1 : me.face;
            int faceThen = t.EndsWith("_left") ? -1 : t.EndsWith("_right") ? 1 : faceFirst;
            float total = 0f;
            foreach (int k in AimTicks)
            {
                bool ducking = p.ducking[k];
                if (Math.Abs(p.h[k] - Sim.DuckH) < 0.5f && !ducking) continue;
                string m = ducking ? "duck" : k < sw ? mv : t;
                bool g = p.grounded[k];
                int faceK = k < sw ? faceFirst : faceThen, toward = tg.x >= p.x[k] ? 1 : -1;
                float fx = me.footX + p.x[k] - me.x, fy = p.feet[k] - Sim.FootToBottom, best = 0f;
                foreach (var a in AimsFor(m, g))
                {
                    int fc = a.Value;
                    if (fc == 0 && !CanTurnInPlace(m, g)) fc = faceK;
                    int f = fc == 0 ? toward : fc;
                    best = Math.Max(best, ShotShare(fx, fy, f, a.Key, g, tg));
                }
                total += best;
            }
            return total / AimTicks.Length;
        }

        private void Aim(string mv, Box tg, bool grounded, out int h, out int v, out bool lck)
        {
            h = v = 0;
            lck = false;
            if (tg == null) return;
            int toward = tg.x >= me.x ? 1 : -1, face = me.face;
            string bestAim = null;
            int bestF = 0;
            float bestS = 0f;
            foreach (var a in AimsFor(mv, grounded))
            {
                int fc = a.Value;
                if (fc == 0 && !CanTurnInPlace(mv, grounded)) fc = face;
                int f = fc == 0 ? toward : fc;
                float s = ShotShare(me.footX, me.footY, f, a.Key, grounded, tg);
                if (s > bestS)
                {
                    bestS = s;
                    bestAim = a.Key;
                    bestF = f;
                }
            }
            if (bestAim == null) return;
            float[] mz = (grounded ? MuzzleGround : MuzzleAir)[bestAim];
            double ang = AimAngle[bestAim] * Math.PI / 180.0;
            float mx = me.footX + mz[0] * bestF, my = me.footY + mz[1];
            aim = new[] { mx, my, mx + (float)Math.Cos(ang) * bestF * 1500f, my + (float)Math.Sin(ang) * 1500f };
            if (mv == "stay" && grounded)
            {
                if (bestAim == "forward")
                {
                    if (bestF != face) h = bestF;
                    lck = bestF != face;
                    return;
                }
                if (bestAim == "up")
                {
                    v = 1;
                    if (bestF != face)
                    {
                        h = bestF;
                        lck = true;
                    }
                    return;
                }
                h = bestF;
                v = 1;
                lck = true;
                return;
            }
            if (bestAim == "up_diag_run" || bestAim == "up_diag" || bestAim == "up") v = 1;
            else if (bestAim == "down" || bestAim == "down_diag") v = -1;
        }
    }
}

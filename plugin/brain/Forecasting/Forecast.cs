using System;
using System.Collections.Generic;

namespace Gatsby
{
    public static class Forecast
    {
        public static void All(World w, List<Surface> surf) => All(w, surf, null);

        internal static void All(World w, List<Surface> surf, RunProfile profile)
        {
            long stamp = profile == null ? 0 : RunProfile.Now;
            Intent.Update(w);
            if (profile != null) stamp = RunProfile.Lap(stamp, ref profile.Intent);
            foreach (Box e in w.hazards)
            {
                e.aimAt = -1;
                e.aimMode = 0;
                e.intent = false;
                e.exact = Exact.Try(e, w);
                if (!e.exact) e.exact = Exact.Homing(e, w);
                else e.homer = null;
            }
            if (profile != null) stamp = RunProfile.Lap(stamp, ref profile.Models);
            Exact.Spawns(w);
            if (profile != null) stamp = RunProfile.Lap(stamp, ref profile.Spawns);
            Exact.Animated(w);
            if (profile != null) stamp = RunProfile.Lap(stamp, ref profile.Animation);
            foreach (Box e in w.hazards)
            {
                if (e.peeked)
                {
                    Kinematic(e, w, surf, e.kx, e.ky, e.kw, e.kh);
                    bool kin = UseKinematic(e);
                    Array.Copy(kin ? e.kx : e.qx, e.px, Sim.N);
                    Array.Copy(kin ? e.ky : e.qy, e.py, Sim.N);
                    Array.Copy(kin ? e.kw : e.qw, e.pw, Sim.N);
                    Array.Copy(kin ? e.kh : e.qh, e.ph, Sim.N);
                    e.exact = !kin;
                    if (kin ? Clock.Of(e) == Clock.Frame : Clock.Animated(e)) Clock.Step(e);
                }
                else if (!e.exact)
                {
                    Co c = e.ghost || e.col == null ? null : Intent.Of(e.col.transform);
                    if (c == null) Kinematic(e, w, surf, e.px, e.py, e.pw, e.ph);
                    else Rigid(e, c);
                    if ((c == null ? Clock.Of(e) : Clock.Of(c)) == Clock.Frame) Clock.Step(e);
                }
            }
            if (profile != null) RunProfile.Lap(stamp, ref profile.Extrapolation);
        }

        private static void Rigid(Box e, Co c)
        {
            for (int i = 0; i < Sim.N; i++)
            {
                e.px[i] = e.x + c.x[i] - c.x[0];
                e.py[i] = e.y + c.y[i] - c.y[0];
                e.pw[i] = e.w;
                e.ph[i] = e.h;
            }
            e.exact = e.intent = true;
        }

        private static bool UseKinematic(Box e)
        {
            if (e.intent || Session.Off("choose")) return false;
            var errs = Tracker.Current?.errors;
            if (errs != null && errs.TryGetValue(e.cls, out var k) && errs.TryGetValue("*" + e.cls, out var q) && k[1].n >= 20 && q[1].n >= 20)
                return k[1].sum / k[1].n < q[1].sum / q[1].n;
            return e.rootSpeed > 30f;
        }

        private static void Kinematic(Box e, World w, List<Surface> surf, float[] px, float[] py, float[] pw, float[] ph)
        {
            const int N = Sim.N;
            bool fastGrow = Math.Abs(e.gw) > 300f || Math.Abs(e.gh) > 300f;
            for (int i = 0; i < N; i++)
            {
                float t = Sim.T[i], tm = fastGrow ? Math.Min(t, Sim.GrowTime) : t, tg = Math.Min(t, Sim.GrowTime);
                pw[i] = Math.Max(e.w + e.gw * tg, 1f);
                ph[i] = Math.Max(e.h + e.gh * tg, 1f);
                px[i] = e.x + e.vx * tm + 0.5f * e.ax * tm * tm;
                py[i] = e.y + e.vy * tm + 0.5f * e.ay * tm * tm;
            }
            if (e.vy < -1f || e.ay < Sim.Falling)
            {
                float bottom0 = e.y - e.h / 2;
                bool stops = e.Has(Kind.Damageable) && !e.Has(Kind.Projectile);
                int stopAt = -1;
                for (int i = 0; i < N; i++)
                {
                    float floor = -1e9f;
                    foreach (Surface s in surf)
                    {
                        float top = s.TopAt(px[i], i) - Sim.FeetGap;
                        if (px[i] >= s.x0 + s.dx[i] && px[i] <= s.x1 + s.dx[i] &&
                            bottom0 >= s.TopAt(px[0], 0) - Sim.FeetGap - 5f) floor = Math.Max(floor, top);
                    }
                    if (floor <= -1e8f) continue;
                    if (stops && stopAt < 0 && py[i] <= floor + ph[i] / 2) stopAt = i;
                    py[i] = Math.Max(py[i], floor + ph[i] / 2);
                }
                if (stopAt >= 0)
                    for (int i = stopAt + 1; i < N; i++) px[i] = px[stopAt];
            }
            if (!e.Has(Kind.Damageable)) return;
            float lo0 = w.left + pw[0] / 2, hi0 = w.right - pw[0] / 2;
            if (!(e.x >= lo0 && e.x <= hi0 && lo0 < hi0)) return;
            for (int side = 0; side < 2; side++)
            {
                int first = -1;
                for (int i = 0; i < N; i++)
                {
                    float edge = side == 0 ? w.right - pw[i] / 2 : w.left + pw[i] / 2;
                    bool beyond = side == 0 ? px[i] > edge : px[i] < edge;
                    if (!beyond) continue;
                    if (first < 0) first = i;
                    bool falling = e.vy + e.ay * Sim.T[first] < 0f;
                    px[i] = falling ? edge : 2 * edge - px[i];
                }
            }
        }
    }

    public sealed class Tracker
    {
        private struct Guess
        {
            public int due, id, horizon;
            public float x, y;
            public string cls;
        }

        public sealed class Err
        {
            public int n;
            public float sum, max, dx, dy;
            public readonly List<float> all = new List<float>();
        }

        public static readonly int[] Horizons = { 16, 32, 60 };
        public static Tracker Current;
        private readonly List<Guess> pending = new List<Guess>(4096);
        public readonly Dictionary<string, Err[]> errors = new Dictionary<string, Err[]>();
        private readonly Dictionary<int, Box> now = new Dictionary<int, Box>();

        public void Reset()
        {
            pending.Clear();
            errors.Clear();
            Current = this;
        }

        public void Check(World w, int tick, Trace mine, Me me)
        {
            now.Clear();
            foreach (Box e in w.hazards) now[e.id] = e;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                Guess g = pending[i];
                if (g.due > tick) continue;
                pending.RemoveAt(i);
                float ax, ay;
                if (g.id == 0)
                {
                    ax = me.x;
                    ay = me.y;
                }
                else if (now.TryGetValue(g.id, out Box b))
                {
                    ax = b.x;
                    ay = b.y;
                }
                else continue;
                if (g.due != tick || g.x > 1e5f) continue;
                float d = (float)Math.Sqrt((g.x - ax) * (g.x - ax) + (g.y - ay) * (g.y - ay));
                if (!errors.TryGetValue(g.cls, out Err[] row))
                {
                    errors[g.cls] = row = new Err[Horizons.Length];
                    for (int k = 0; k < row.Length; k++) row[k] = new Err();
                }
                Err r = row[g.horizon];
                r.n++;
                r.sum += d;
                r.dx += g.x - ax;
                r.dy += g.y - ay;
                r.max = Math.Max(r.max, d);
                if (r.all.Count < 5000) r.all.Add(d);
            }
            foreach (Box e in w.hazards)
            {
                if (e.arming) continue;
                for (int k = 0; k < Horizons.Length; k++)
                {
                    int h = Horizons[k];
                    if (e.peeked)
                    {
                        pending.Add(new Guess { due = tick + h, id = e.id, horizon = k, x = e.kx[h], y = e.ky[h], cls = e.cls });
                        pending.Add(new Guess { due = tick + h, id = e.id, horizon = k, x = e.qx[h], y = e.qy[h], cls = "*" + e.cls });
                    }
                    else pending.Add(new Guess { due = tick + h, id = e.id, horizon = k, x = e.px[h], y = e.py[h], cls = (e.exact ? "*" : "") + e.cls });
                }
            }
            if (mine != null)
                pending.Add(new Guess { due = tick + Session.DecideEvery, id = 0, horizon = 0, x = mine.x[Session.DecideEvery], y = mine.y[Session.DecideEvery], cls = "(cuphead)" });
        }
    }
}

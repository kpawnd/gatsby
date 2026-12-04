using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Gatsby
{
    public sealed class Session
    {
        public static int DecideEvery = 1, SampleEvery = 1, Gap = 1;
        public static readonly HashSet<string> Switches = new HashSet<string>();
        public static bool Off(string k) => Switches.Contains(k);
        public static readonly Dictionary<string, float> Knobs = new Dictionary<string, float>();
        public static float Knob(string k, float d) => Knobs.TryGetValue(k, out float v) ? v : d;
        public static int PendingSeed;
        public static bool Seeded;

        private enum Mode { Idle, Loading, Fighting }

        private sealed class HitRec
        {
            public float t, cost;
            public string cls, owner, plan, blocker;
            public float touch;
            public bool pit, foreseen;
        }

        private sealed class FightRec
        {
            public string result;
            public float time, bossLeft, full;
            public int seed, ex, shrunk;
            public bool lastEx;
            public readonly List<HitRec> hits = new List<HitRec>();
        }

        private Mode mode = Mode.Idle;
        private readonly World world = new World();
        private readonly Planner planner = new Planner();
        private readonly Tracker tracker = new Tracker();
        private readonly List<FightRec> fights = new List<FightRec>();
        private readonly Dictionary<Camera, int> masks = new Dictionary<Camera, int>();
        private FightRec cur;
        private Levels level;
        private Level oldLevel, diceStage;
        private float diceTime, diceStageTime, diceLoadStart = -1f;
        private bool diceStageWon;
        private int loggedDiceTurn;
        private string difficulty = "Normal", logDir, status = "idle";
        private int count, practice, skipPhases, seed, first, tick, hitsAtStart, lastHits, savedRate = 60, savedVSync, decidedTick, decidedFrame = -1, tickFrame = -1;
        private float hpFrac = 1f, seconds = 600f, loadStart, loadIssuedAt, speed, lastCost, frameClock, gameClock, gameRate;
        public int Steps = 1;
        private bool loadIssued, controlling, replying, trace, traceAll, untilWin;
        private int frames, ringAt;
        private readonly string[] ring = new string[32];
        private RunProfile profile = new RunProfile(false);
        private Json.Raw runSettings;

        private object Cost() => profile.Cost(fights.Sum(x => x.time));
        private float fps;
        public bool Render = true, Hud = true;

        public string Status => Json.O("mode", mode.ToString().ToLowerInvariant(), "status", status, "level", mode == Mode.Idle ? "" : level.ToString(),
            "fight", fights.Count, "of", count, "tick", tick, "fps", fps, "game_speed_x", gameRate, "steps", Steps, "decide_every", DecideEvery, "render", Render, "hud", Hud,
            "in_game", PlayerData.inGame, "cost", Cost(), "scene", UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, "off", Switches.ToList());

        public void Run(Args a)
        {
            if (mode != Mode.Idle) Stop("restarted", false);
            if (!PlayerData.inGame)
            {
                Host.Done(Json.O("error", "no save loaded: start Cuphead, pick a save slot and wait for the world map"));
                return;
            }
            try
            {
                level = (Levels)Enum.Parse(typeof(Levels), a.Str("level", "Veggies"), true);
            }
            catch (Exception)
            {
                Host.Done(Json.O("error", "unknown level " + a.Str("level", "")));
                return;
            }
            difficulty = a.Str("difficulty", "Normal");
            count = a.Int("fights", 1);
            untilWin = a.Bool("untilwin", false);
            practice = a.Int("practice", 0);
            skipPhases = a.Int("phase", 0);
            hpFrac = a.Float("hp", 1f);
            seed = a.Int("seed", 1);
            trace = a.Int("trace", 0) >= 1;
            traceAll = a.Int("trace", 0) >= 2;
            first = a.Int("first", 1);
            seconds = a.Float("seconds", 600f);
            speed = a.Float("speed", 0f);
            Steps = Math.Max(1, Math.Min(6, a.Int("steps", Steps)));
            SampleEvery = Steps;
            DecideEvery = Math.Max(1, a.Int("every", 1));
            DecideEvery = (DecideEvery + Steps - 1) / Steps * Steps;
            if (a.Has("render")) Render = a.Bool("render", true);
            if (a.Has("hud")) Hud = a.Bool("hud", true);
            fights.Clear();
            tracker.Reset();
            Harmless.Clear();
            profile = new RunProfile();
            runSettings = new Json.Raw(Json.O("difficulty", difficulty, "fights", count, "untilwin", untilWin, "practice", practice, "phase", skipPhases,
                "hp", hpFrac, "seed", seed, "first", first, "seconds", seconds, "speed", speed, "steps", Steps,
                "decide_every", DecideEvery, "render", Render, "hud", Hud, "trace", traceAll ? 2 : trace ? 1 : 0,
                "off", Switches.OrderBy(x => x, StringComparer.Ordinal).ToList(),
                "tune", Knobs.ToDictionary(kv => kv.Key, kv => (object)kv.Value)));
            logDir = Path.Combine(Path.Combine(BepInEx.Paths.BepInExRootPath, "gatsby"), Path.Combine("runs", DateTime.Now.ToString("MMdd-HHmmss") + "-" + level));
            Directory.CreateDirectory(logDir);
            replying = true;
            Host.Reply(Json.O("run", level.ToString(), "fights", count, "practice", practice, "seed", seed, "first", first, "log", logDir.Replace("\\", "/")));
            BeginLoad();
        }

        public void Stop(string why, bool reply = true)
        {
            bool was = mode != Mode.Idle;
            mode = Mode.Idle;
            Seeded = false;
            PendingSeed = 0;
            status = why;
            Release();
            if (was) profile.Finish();
            if (was && replying)
            {
                replying = false;
                Host.Done(Summary(why));
            }
            else if (reply) Host.Done(Json.O("stopped", why));
        }

        private void Release()
        {
            InputOverride.Neutral();
            InputOverride.Active = false;
            Host.Practice = false;
            foreach (var kv in masks)
                if (kv.Key != null) kv.Key.cullingMask = kv.Value;
            masks.Clear();
            if (!controlling) return;
            controlling = false;
            Time.timeScale = 1f;
            Time.captureFramerate = 0;
            Application.targetFrameRate = savedRate;
            QualitySettings.vSyncCount = savedVSync;
        }

        private void BeginLoad()
        {
            if (!controlling)
            {
                savedRate = Application.targetFrameRate > 0 ? Application.targetFrameRate : 60;
                savedVSync = QualitySettings.vSyncCount;
                controlling = true;
            }
            try
            {
                Level.SetCurrentMode((Level.Mode)Enum.Parse(typeof(Level.Mode), difficulty, true));
            }
            catch (Exception)
            {
            }
            oldLevel = Level.Current;
            PendingSeed = seed > 0 ? seed * 1000 + first + fights.Count : 0;
            loadIssued = false;
            profile.BeginLoad();
            loadStart = Time.realtimeSinceStartup;
            Host.Practice = false;
            InputOverride.Target = PlayerManager.GetPlayerInput(PlayerId.PlayerOne);
            InputOverride.Active = true;
            InputOverride.Neutral();
            mode = Mode.Loading;
            status = "loading " + level;
        }

        public void Update()
        {
            if (mode == Mode.Idle)
            {
                UpdateFrame();
                return;
            }
            long start = RunProfile.Now;
            try { UpdateFrame(); }
            finally { RunProfile.Lap(start, ref profile.Update); }
        }

        private void UpdateFrame()
        {
            frames++;
            if (Time.realtimeSinceStartup - frameClock >= 1f)
            {
                float lt = Level.Current != null ? Level.Current.LevelTime : 0f;
                fps = frames / (Time.realtimeSinceStartup - frameClock);
                gameRate = mode == Mode.Fighting && lt > gameClock ? (lt - gameClock) / (Time.realtimeSinceStartup - frameClock) : 0f;
                gameClock = lt;
                frames = 0;
                frameClock = Time.realtimeSinceStartup;
            }
            if (mode == Mode.Loading) TickLoading();
            if (mode == Mode.Idle || !controlling) return;
            Time.captureFramerate = Mathf.Max(1, 60 / Steps);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = speed <= 0f ? -1 : Mathf.Max(1, Mathf.RoundToInt(60f * speed));
            Time.timeScale = 1f;
            Application.runInBackground = true;
            if (Render)
            {
                foreach (var kv in masks)
                    if (kv.Key != null) kv.Key.cullingMask = kv.Value;
                masks.Clear();
            }
            else
                foreach (Camera cam in Camera.allCameras)
                {
                    if (cam == null || cam.cullingMask == 0) continue;
                    masks[cam] = cam.cullingMask;
                    cam.cullingMask = 0;
                }
        }

        private void TickLoading()
        {
            float now = Time.realtimeSinceStartup;
            if (now - loadStart > 90f)
            {
                Stop("level did not start within 90 s");
                return;
            }
            if (!loadIssued)
            {
                if (SceneLoader.CurrentlyLoading) return;
                SceneLoader.LoadLevel(level, SceneLoader.Transition.Fade, SceneLoader.Icon.None);
                loadIssued = true;
                loadIssuedAt = now;
                return;
            }
            Level lvl = Level.Current;
            if (!SceneLoader.CurrentlyLoading && ReferenceEquals(lvl, oldLevel) && now - loadIssuedAt > 3f)
            {
                loadIssued = false;
                return;
            }
            if (lvl == null || ReferenceEquals(lvl, oldLevel) || lvl.CurrentLevel != level || SceneLoader.CurrentlyLoading || !lvl.Started) return;
            AbstractPlayerController p = PlayerManager.GetPlayer(PlayerId.PlayerOne);
            if (p == null || p.IsDead) return;
            if (skipPhases > 0) BossInfo.SkipPhases(lvl, skipPhases);
            else if (hpFrac > 0f && hpFrac < 0.999f) BossInfo.ReduceToFraction(lvl, hpFrac);
            InputOverride.Target = PlayerManager.GetPlayerInput(PlayerId.PlayerOne);
            InputOverride.Neutral();
            world.Reset();
            planner.Reset();
            Exact.Reset();
            Moves.Reset();
            Clock.Reset();
            tick = decidedTick = 0;
            decidedFrame = -1;
            hitsAtStart = lastHits = Host.PlayerHits;
            Host.Practice = practice > 0;
            Host.OnHit = OnHit;
            cur = new FightRec { seed = PendingSeed };
            Seeded = PendingSeed != 0;
            if (PendingSeed != 0) UnityEngine.Random.InitState(unchecked(PendingSeed * 31 + 7));
            PendingSeed = 0;
            fights.Add(cur);
            diceStage = lvl;
            diceTime = diceStageTime = 0f;
            diceLoadStart = -1f;
            diceStageWon = false;
            profile.EndLoad();
            mode = Mode.Fighting;
            status = "fighting " + level + " " + fights.Count + "/" + count;
        }

        public void FixedStep()
        {
            if (mode != Mode.Fighting) return;
            long start = RunProfile.Now;
            string end;
            try { end = StepFight(); }
            finally { RunProfile.Lap(start, ref profile.Fixed); }
            if (end != null) EndFight(end);
        }

        private string StepFight()
        {
            Level lvl = Level.Current;
            AbstractPlayerController p = PlayerManager.GetPlayer(PlayerId.PlayerOne);
            bool dice = level == Levels.DicePalaceMain;
            if (dice)
            {
                if (SceneLoader.CurrentlyLoading)
                {
                    if (diceLoadStart < 0f) diceLoadStart = Time.realtimeSinceStartup;
                    InputOverride.Neutral();
                    return Time.realtimeSinceStartup - diceLoadStart >= 90f ? "transition timeout" : null;
                }
                diceLoadStart = -1f;
                if (lvl == null || lvl.CurrentLevel != level && Array.IndexOf(Level.world4MiniBossLevels, lvl.CurrentLevel) < 0)
                    return "left level";
                if (!lvl.Started) return null;
                if (lvl != diceStage)
                {
                    diceTime += diceStageTime;
                    diceStage = lvl;
                    diceStageWon = false;
                    loggedDiceTurn = DicePalaceMainLevelGameInfo.TURN_COUNTER;
                    InputOverride.Target = PlayerManager.GetPlayerInput(PlayerId.PlayerOne);
                    InputOverride.Neutral();
                    world.Reset();
                    planner.Reset();
                    Exact.Reset();
                    Moves.Reset();
                    Clock.Reset();
                }
                diceStageTime = lvl.LevelTime;
                if (lvl.CurrentLevel == level && loggedDiceTurn != DicePalaceMainLevelGameInfo.TURN_COUNTER)
                {
                    loggedDiceTurn = DicePalaceMainLevelGameInfo.TURN_COUNTER;
                    var die = UnityEngine.Object.FindObjectOfType<DicePalaceMainLevelDice>();
                    if (die != null)
                        File.AppendAllText(Path.Combine(logDir, "parry.jsonl"), Json.O("f", fights.Count, "ev", "dice_roll",
                            "t", diceStageTime, "tile", DicePalaceMainLevelGameInfo.PLAYER_SPACES_MOVED, "roll", (int)die.roll + 1) + "\n");
                }
                if (Level.Won && lvl.CurrentLevel != level)
                {
                    if (!diceStageWon)
                    {
                        diceStageWon = true;
                        string result = Json.O("fight", fights.Count, "segment", lvl.CurrentLevel.ToString(), "result", "win",
                            "time", lvl.LevelTime, "seed", cur.seed);
                        File.AppendAllText(Path.Combine(logDir, "segments.jsonl"), result + "\n");
                    }
                    InputOverride.Neutral();
                    return null;
                }
            }
            tick++;
            Clock.Phase = Time.frameCount == tickFrame ? Clock.Phase + 1 : 0;
            tickFrame = Time.frameCount;
            if (cur.seed != 0 && !Session.Off("tickseed")) UnityEngine.Random.InitState(unchecked(cur.seed * 7919 + tick * 104729));
            if (tick % SampleEvery == 0)
            {
                long start = RunProfile.Now;
                world.SampleTick();
                RunProfile.Lap(start, ref profile.Sample);
                profile.Samples++;
            }
            int hits = Host.PlayerHits - hitsAtStart;
            string end = null;
            if (Level.Won && lvl != null && lvl.CurrentLevel == level) end = "win";
            else if (p == null || p.IsDead || practice > 0 && hits >= practice) end = "dead";
            else if (!dice && (lvl == null || lvl.CurrentLevel != level)) end = "left level";
            else if ((dice ? diceTime + diceStageTime : lvl.LevelTime) >= seconds) end = "timeout";
            if (end != null) return end;
            long stamp = RunProfile.Now;
            if (p is LevelPlayerController lp && lp.motor != null && lp.motor.Parrying)
                foreach (Collider2D pc in lp.GetComponentsInChildren<Collider2D>())
                    if (pc.enabled && pc.CompareTag("Parry"))
                    {
                        Bounds pb = pc.bounds;
                        Box sw = world.switches.OrderBy(e => Math.Abs(e.x - pb.center.x)).FirstOrDefault();
                        File.AppendAllText(Path.Combine(logDir, "parry.jsonl"), Json.O("f", fights.Count, "ev", "box", "tick", tick, "t", lvl.LevelTime, "parry", new[] { pb.center.x, pb.center.y, pb.size.x },
                            "sw", sw != null && sw.col != null && sw.col.enabled ? new[] { sw.col.bounds.center.x, sw.col.bounds.center.y, sw.col.bounds.size.x } : null, "swc", sw != null && sw.col != null ? sw.col.GetType().Name : "") + "\n");
                    }
            RunProfile.Lap(stamp, ref profile.ParryLog);
            if (Off("framealign") ? tick % DecideEvery != 0 : Time.frameCount == decidedFrame || tick - decidedTick < DecideEvery - Steps + 1) return null;
            decidedFrame = Time.frameCount;
            Gap = Math.Max(1, tick - decidedTick);
            decidedTick = tick;
            stamp = RunProfile.Now;
            world.Read();
            if (!world.me.alive) return null;
            if (Host.PlayerHits != lastHits)
            {
                lastHits = Host.PlayerHits;
                planner.invulnUntil = world.time + 2f;
            }
            Harmless.Observe(world, !world.me.invincible && world.time >= planner.invulnUntil);
            Harmless.Filter(world);
            stamp = RunProfile.Lap(stamp, ref profile.Read);
            List<Surface> surf = Sim.Surfaces(world);
            stamp = RunProfile.Lap(stamp, ref profile.Surfaces);
            Forecast.All(world, surf, profile);
            stamp = RunProfile.Lap(stamp, ref profile.Forecast);
            surf = Exact.Lurch(world, surf);
            stamp = RunProfile.Lap(stamp, ref profile.Lurch);
            Buttons b = planner.Decide(world, surf);
            stamp = RunProfile.Lap(stamp, ref profile.Plan);
            profile.Search += planner.SearchTicks;
            ApplyButtons(b);
            stamp = RunProfile.Lap(stamp, ref profile.Input);
            if (cur != null)
            {
                if (b.ex && !cur.lastEx) cur.ex++;
                cur.lastEx = b.ex;
                if (world.me.superMeter >= 50f) cur.full += DecideEvery * Sim.Tick;
                if (world.me.plane && world.me.shrunk) cur.shrunk++;
            }
            if (traceAll)
            {
                long hz = 17;
                foreach (Box e in world.hazards)
                    foreach (float v in new[] { e.x, e.y, e.w, e.h, e.px[16], e.py[16], e.px[60], e.py[60] })
                        hz = hz * 31 + (long)Math.Round(v * 10f);
                long ps = 17;
                foreach (string row in planner.table) ps = ps * 31 + row.GetHashCode();
                File.AppendAllText(Path.Combine(logDir, "decide.jsonl"), Json.O("tick", tick, "me", new[] { world.me.x, world.me.y, world.me.vy }, "n", world.hazards.Count,
                    "hz", hz, "hzs", world.hazards.Select(e => e.cls + (e.exact ? "*" : "") + (e.peeked ? "^" : "") + " " + e.x.ToString("0.0") + "," + e.y.ToString("0.0") + " " + e.w.ToString("0") + "x" + e.h.ToString("0") +
                        " ->" + e.px[16].ToString("0.0") + "," + e.py[16].ToString("0.0") + " " + e.px[60].ToString("0.0") + "," + e.py[60].ToString("0.0")).ToList(), "plans", ps, "best", planner.first + ">" + planner.then, "cost", planner.cost, "btn", b.h + "," + b.v + "," + b.jump + "," + b.dash) + "\n");
            }
            if (b.jump && !world.me.grounded && !world.me.jumpHolding && world.me.parryReady)
                File.AppendAllText(Path.Combine(logDir, "parry.jsonl"), Json.O("f", fights.Count, "ev", "press", "tick", tick, "t", world.time, "me", new[] { world.me.x, world.me.y }, "plan", planner.path.parryTick) + "\n");
            if (trace && tick % 15 == 0)
                File.AppendAllText(Path.Combine(logDir, "trace.jsonl"), Json.O("f", fights.Count, "tick", tick, "t", world.time, "frame", Time.frameCount,
                    "rng", JsonUtility.ToJson(UnityEngine.Random.state), "me", new[] { world.me.x, world.me.y }, "boss", world.boss.hp, "btn", b.h + "," + b.v + "," + b.jump + "," + b.dash + "," + b.shoot,
                    "hz", world.hazards.Where(e => !e.ghost).OrderBy(e => e.cls).ThenBy(e => e.x).Take(6).Select(e => e.cls + " " + e.x.ToString("0.0") + "," + e.y.ToString("0.0")).ToList()) + "\n");
            stamp = RunProfile.Lap(stamp, ref profile.DecisionLog);
            tracker.Check(world, tick, planner.stone ? null : planner.path, world.me);
            stamp = RunProfile.Lap(stamp, ref profile.Tracking);
            lastCost = planner.cost;
            Me mm = world.me;
            string surfs = string.Join(" ", surf.Select(s => s.x0.ToString("0") + ".." + s.x1.ToString("0") + "@" + s.top.ToString("0")).ToArray());
            ring[ringAt++ % ring.Length] = Json.O("t", world.time, "me", new[] { mm.x, mm.y, mm.footY, mm.vy, mm.w, mm.h }, "grounded", mm.grounded, "shrink", planner.shrink, "meter", mm.superMeter, "walls", new[] { mm.wallL, mm.wallR, mm.wallD, mm.wallU, world.left, world.right, world.ground, world.ceiling },
                "hold", mm.holdLeft, "dash", mm.dashTicks, "pit", world.hasPit ? world.pitY : 0f, "pitline", Sim.PitLine(PState.Of(mm), world),
                "surfaces", surfs, "best", planner.first + ">" + planner.then, "plans", planner.table,
                "gaps", planner.gaps.Select(g => g.x.ToString("0") + "," + g.y.ToString("0")).ToList(),
                "pinks", Sim.Pinks.Select(e => e.cls + " " + e.x.ToString("0") + "," + e.y.ToString("0") + " " + e.w.ToString("0") + "x" + e.h.ToString("0") +
                    " v" + e.vx.ToString("0") + "," + e.vy.ToString("0")).ToList(), "parry", planner.path.parryTick, "target", planner.target != null ? planner.target.cls + "/" + planner.target.owner + " " + planner.target.x.ToString("0") + "," + planner.target.y.ToString("0") + " " + planner.target.w.ToString("0") + "x" + planner.target.h.ToString("0") : "", "star", planner.star != null ? planner.star.x.ToString("0") + "," + planner.star.y.ToString("0") : "",
                "bosshp", world.boss.hp,
                "near", world.hazards.Where(e => Math.Abs(e.x - mm.x) < 500f + e.w / 2 && Math.Abs(e.y - mm.y) < 500f + e.h / 2)
                    .Select(e => e.cls + (e.arming ? "(off)" : "") + (e.exact ? "*" : "") + (e.layer >= 18 && e.layer <= 20 ? "L" + e.layer : "") + " " + e.x.ToString("0") + "," + e.y.ToString("0") + " " +
                                 e.w.ToString("0") + "x" + e.h.ToString("0") + " ->" + e.px[16].ToString("0") + "," + e.py[16].ToString("0")).ToList());
            RunProfile.Lap(stamp, ref profile.HitContext);
            profile.Decisions++;
            return null;
        }

        private void ApplyButtons(Buttons buttons)
        {
            int h = buttons.h, v = buttons.v;
            if (world.level is AirplaneLevel && !Off("acesinput") && (h != 0 || v != 0))
            {
                Camera camera = Camera.main;
                if (camera != null)
                {
                    Quaternion rotation = camera.transform.rotation;
                    if (SettingsData.Data.rotateControlsWithCamera || Math.Abs(rotation.eulerAngles.z - 180f) <= 1f)
                    {
                        bool duck = world.me.grounded && !buttons.lck && !world.me.usingEx;
                        CupheadAxes.ForCamera(rotation, h, v, duck, world.me.grounded && buttons.jump, out h, out v);
                    }
                }
            }
            InputOverride.Apply(h, v, buttons.jump, buttons.dash, buttons.shoot, buttons.lck, buttons.ex, false);
        }

        private void OnHit(Vector2 origin, string source)
        {
            if (mode != Mode.Fighting || cur == null) return;
            long stamp = RunProfile.Now;
            Me m = world.me;
            Box near = null;
            float best = float.PositiveInfinity;
            foreach (Box e in world.hazards)
            {
                float gx = Math.Max(0f, Math.Abs(e.x - m.x) - (e.w + m.w) / 2), gy = Math.Max(0f, Math.Abs(e.y - m.y) - (e.h + m.h) / 2);
                float d = gx * gx + gy * gy;
                if (d < best)
                {
                    best = d;
                    near = e;
                }
            }
            bool pit = world.hasPit && m.footY <= world.pitY + 5f;
            var h = new HitRec
            {
                t = world.time, cost = lastCost, pit = pit, foreseen = lastCost >= 200f, plan = planner.first + ">" + planner.then,
                blocker = planner.blocker, touch = planner.touchT,
                cls = pit ? "(pit)" : Toucher() ?? (near != null ? near.cls : source), owner = near != null ? near.owner : "",
            };
            cur.hits.Add(h);
            if (logDir != null)
            {
                var lines = new List<string>();
                for (int i = 0; i < ring.Length; i++)
                {
                    string r = ring[(ringAt + i) % ring.Length];
                    if (r != null) lines.Add(r);
                }
                File.AppendAllText(Path.Combine(logDir, "hits.jsonl"), Json.O("fight", fights.Count, "hit", cur.hits.Count, "t", h.t, "cause", h.cls,
                    "origin", new[] { origin.x, origin.y }, "source", source, "touching", Touching(),
                    "before", lines.Select(x => (object)new Json.Raw(x)).ToList()) + "\n");
            }
            if (replying) Host.Reply(Json.O("hit", cur.hits.Count, "t", h.t, "cause", h.cls, "owner", h.owner, "plan", h.plan, "cost", h.cost, "foreseen", h.foreseen,
                "blocker", h.blocker, "touch_in", h.touch, "me", new[] { m.x, m.y }, "grounded", m.grounded));
            RunProfile.Lap(stamp, ref profile.HitLog);
        }

        private static string Toucher()
        {
            AbstractPlayerController p = PlayerManager.GetPlayer(PlayerId.PlayerOne);
            if (p == null || p.collider == null) return null;
            Bounds b = p.collider.bounds;
            bool q = Physics2D.queriesHitTriggers;
            Physics2D.queriesHitTriggers = true;
            Collider2D[] cols = Physics2D.OverlapBoxAll(b.center, (Vector2)b.size + new Vector2(30f, 30f), 0f, ~0);
            Physics2D.queriesHitTriggers = q;
            Collider2D best = null;
            float d = float.MaxValue;
            foreach (Collider2D c in cols)
            {
                if (c == null || c.GetComponentInParent<AbstractPlayerController>() != null || (World.Classify(c) & Kind.Hazard) == 0) continue;
                float e = ((Vector2)(c.bounds.ClosestPoint(b.center) - b.center)).sqrMagnitude;
                if (e < d)
                {
                    d = e;
                    best = c;
                }
            }
            if (best == null) return null;
            for (Transform t = best.transform; t != null; t = t.parent)
                foreach (MonoBehaviour m in t.GetComponents<MonoBehaviour>())
                {
                    string n = m != null ? m.GetType().Name : "";
                    if (n.Contains("Level") && n != "LevelPlatform" && !n.StartsWith("LevelPlayer") || n.EndsWith("Projectile") || n == "BasicDamageDealingObject") return n;
                }
            return best.name;
        }

        private static List<string> Touching()
        {
            var o = new List<string>();
            AbstractPlayerController p = PlayerManager.GetPlayer(PlayerId.PlayerOne);
            if (p == null || p.collider == null) return o;
            Bounds b = p.collider.bounds;
            bool q = Physics2D.queriesHitTriggers;
            Physics2D.queriesHitTriggers = true;
            Collider2D[] cols = Physics2D.OverlapBoxAll(b.center, (Vector2)b.size + new Vector2(30f, 30f), 0f, ~0);
            Physics2D.queriesHitTriggers = q;
            foreach (Collider2D c in cols)
            {
                if (c == null || c.GetComponentInParent<AbstractPlayerController>() != null) continue;
                GameObject go = c.gameObject;
                string comps = string.Join(",", go.GetComponents<MonoBehaviour>().Where(m => m != null).Select(m => m.GetType().Name).ToArray());
                Transform par = go.transform.parent;
                o.Add(go.name + " [" + go.tag + "] kind=" + World.Classify(c) + " " + c.GetType().Name + " " + c.bounds.center.x.ToString("0") + "," +
                      c.bounds.center.y.ToString("0") + " " + c.bounds.size.x.ToString("0") + "x" + c.bounds.size.y.ToString("0") + " {" + comps + "} parent=" +
                      (par != null ? par.name : ""));
            }
            return o;
        }

        private void EndFight(string result)
        {
            long start = RunProfile.Now;
            world.Read();
            cur.result = result;
            cur.time = level == Levels.DicePalaceMain ? diceTime + diceStageTime : world.time;
            cur.bossLeft = world.boss.hp_max > 0 ? world.boss.hp / world.boss.hp_max : 0f;
            if (result == "win") cur.bossLeft = 0f;
            InputOverride.Neutral();
            Host.Practice = false;
            string line = Json.O("fight", fights.Count, "result", result, "time", cur.time, "boss_left", cur.bossLeft, "hits", cur.hits.Count, "seed", cur.seed, "ex", cur.ex, "full", cur.full, "shrunk", cur.shrunk * DecideEvery * Sim.Tick);
            Host.Reply(line);
            File.AppendAllText(Path.Combine(logDir, "fights.jsonl"), line + "\n");
            RunProfile.Lap(start, ref profile.FightResult);
            if (fights.Count < count && !(untilWin && result == "win"))
            {
                BeginLoad();
                return;
            }
            mode = Mode.Idle;
            Seeded = false;
            status = "done";
            Release();
            profile.Finish();
            string s = Summary("done");
            File.WriteAllText(Path.Combine(logDir, "summary.json"), s);
            replying = false;
            Host.Done(s);
        }

        private string Summary(string why)
        {
            var done = fights.Where(f => f.result != null).ToList();
            var causes = new Dictionary<string, object>();
            foreach (var g in done.SelectMany(f => f.hits).GroupBy(h => h.cls).OrderByDescending(g => g.Count()))
                causes[g.Key] = new Json.Raw(Json.O("n", g.Count(), "foreseen", g.Count(h => h.foreseen)));
            float minutes = done.Sum(f => f.time) / 60f;
            var fc = new List<object>();
            foreach (var kv in tracker.errors.OrderByDescending(kv => kv.Value[1].n > 0 ? kv.Value[1].sum / kv.Value[1].n : 0f).Where((kv, i) => i < 14 || kv.Key.StartsWith("*")))
            {
                var e = kv.Value;
                fc.Add(new Json.Raw(Json.O("cls", kv.Key, "n", e[0].n, "e16", Mean(e[0]), "e32", Mean(e[1]), "e60", Mean(e[2]), "p90_32", P90(e[1]),
                    "bias16", new[] { e[0].n > 0 ? e[0].dx / e[0].n : 0f, e[0].n > 0 ? e[0].dy / e[0].n : 0f })));
            }
            return Json.O("summary", why, "level", level.ToString(), "fights", done.Count, "wins", done.Count(f => f.result == "win"),
                "boss_left", done.Count > 0 ? done.Average(f => f.bossLeft) : 0f, "survived", done.Count > 0 ? done.Average(f => f.time) : 0f,
                "hits", done.Sum(f => f.hits.Count), "hits_per_min", minutes > 0 ? done.Sum(f => f.hits.Count) / minutes : 0f,
                "causes", causes, "harmless_kinds", Harmless.Known, "cost", Cost(),
                "build_id", typeof(Session).Module.ModuleVersionId.ToString(), "settings", runSettings,
                "forecast_error", fc, "log", (logDir ?? "").Replace("\\", "/"));
        }

        private static float Mean(Tracker.Err e) => e.n > 0 ? e.sum / e.n : 0f;

        private static float P90(Tracker.Err e)
        {
            if (e.all.Count == 0) return 0f;
            var s = e.all.OrderBy(x => x).ToList();
            return s[(int)(0.9f * (s.Count - 1))];
        }

        public void OnGUI()
        {
            if (mode == Mode.Idle) return;
            if (!Render) Overlay.Blackout(status + "   fps " + fps.ToString("0") + "   " + (fps / 60f).ToString("0.0") + "x");
            else if (Hud && mode == Mode.Fighting) Overlay.Draw(world, planner, status);
        }

        public string Fore(string cls)
        {
            world.Read();
            Forecast.All(world, Sim.Surfaces(world));
            var rows = world.hazards.Where(e => e.cls.Contains(cls)).Select(e => (object)new Json.Raw(Json.O("id", e.id, "cls", e.cls,
                "comp", e.comp != null ? e.comp.GetType().Name : "", "exact", e.exact, "peeked", e.peeked, "tick", e.tickOk, "x", e.x, "y", e.y,
                "v", new[] { e.vx, e.vy }, "p16", new[] { e.px[16], e.py[16] }, "p32", new[] { e.px[32], e.py[32] }))).ToList();
            return Json.O("time", world.time, "arena", new[] { world.left, world.right, world.ground, world.ceiling }, "gaps", planner.gaps.Select(g => g.x + "," + g.y).ToList(), "hazards", rows);
        }

        public string Scene()
        {
            world.Read();
            var rows = world.all.Select(e => (object)new Json.Raw(Json.O("id", e.id, "cls", e.cls, "owner", e.owner, "kind", e.kind, "x", e.x, "y", e.y,
                "w", e.w, "h", e.h, "vx", e.vx, "vy", e.vy, "boss", e.bossPart, "anim", e.animHash, "ai", e.ai))).ToList();
            Me m = world.me;
            return Json.O("time", world.time, "me", Json.O("x", m.x, "y", m.y, "vy", m.vy, "grounded", m.grounded, "plane", m.plane, "hold_left", m.holdLeft,
                "dash_ticks", m.dashTicks, "dash_ready", m.dashReady, "jump_ready", m.jumpReady, "parry_ready", m.parryReady, "stone", m.stone),
                "pit", world.hasPit ? world.pitY : 0f, "boss", Json.O("hp", world.boss.hp, "max", world.boss.hp_max, "phase", world.boss.phase_name), "objects", rows);
        }
    }
}

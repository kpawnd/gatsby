using System.Diagnostics;

namespace Gatsby
{
    internal sealed class RunProfile
    {
        private readonly long started = Now;
        private long finished, loadStarted;

        public long Fixed, Update, Load, FightResult, Sample, Read, Surfaces, Forecast, Lurch, Plan, Search, Input;
        public long Intent, Models, Spawns, Animation, Extrapolation;
        public long ParryLog, DecisionLog, Tracking, HitContext, HitLog;
        public int Samples, Decisions;

        public static long Now => Stopwatch.GetTimestamp();

        public RunProfile(bool running = true)
        {
            if (!running) finished = started;
        }

        public static long Lap(long from, ref long total)
        {
            long now = Now;
            total += now - from;
            return now;
        }

        public void BeginLoad() => loadStarted = Now;

        public void EndLoad()
        {
            if (loadStarted == 0) return;
            Lap(loadStarted, ref Load);
            loadStarted = 0;
        }

        public void Finish()
        {
            EndLoad();
            finished = Now;
        }

        public object Cost(float gameSeconds)
        {
            long end = finished == 0 ? Now : finished;
            double wallSeconds = (end - started) / (double)Stopwatch.Frequency;
            double ms = 1000.0 / Stopwatch.Frequency;
            double perDecision = ms / System.Math.Max(1, Decisions);
            long forecast = Surfaces + Forecast + Lurch;
            long diagnostics = ParryLog + DecisionLog + HitContext + HitLog;
            long measuredFixed = Sample + Read + forecast + Plan + Input + ParryLog + DecisionLog + Tracking + HitContext;
            return new Json.Raw(Json.O(
                "read_ms", Read * perDecision, "forecast_ms", forecast * perDecision,
                "plan_ms", (Plan + Input + DecisionLog) * perDecision,
                "decisions", Decisions, "speed_x", wallSeconds > 0 ? gameSeconds / wallSeconds : 0,
                "wall_s", wallSeconds, "load_s", (Load + (loadStarted == 0 ? 0 : end - loadStarted)) * ms / 1000,
                "samples", Samples, "sample_ms", Sample * ms / System.Math.Max(1, Samples),
                "decision_detail_ms", new Json.Raw(Json.O(
                    "surfaces", Surfaces * perDecision, "intent", Intent * perDecision,
                    "hazard_models", Models * perDecision, "spawns", Spawns * perDecision,
                    "animation", Animation * perDecision, "extrapolation", Extrapolation * perDecision,
                    "lurch", Lurch * perDecision, "planner", Plan * perDecision, "search", Search * perDecision,
                    "input", Input * perDecision, "tracking", Tracking * perDecision,
                    "decision_log", DecisionLog * perDecision, "hit_context", HitContext * perDecision)),
                "work_s", new Json.Raw(Json.O(
                    "fixed", Fixed * ms / 1000, "fixed_other", (Fixed - measuredFixed) * ms / 1000,
                    "update", Update * ms / 1000, "fight_result", FightResult * ms / 1000,
                    "diagnostics", diagnostics * ms / 1000, "parry_log", ParryLog * ms / 1000,
                    "hit_callback", HitLog * ms / 1000))));
        }
    }
}

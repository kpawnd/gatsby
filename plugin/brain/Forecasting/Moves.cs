using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gatsby
{
    public static class Moves
    {
        private static int Frame => Math.Max(1, Session.SampleEvery);

        public static float OnFrame(float dt) => Session.Off("eventframe") ? dt : Mathf.Ceil(dt / (Frame * Sim.Tick) - 0.001f) * Frame * Sim.Tick;

        private static void Hold(Co c, int from, float x, float y)
        {
            for (int i = from; i < Sim.N; i++)
            {
                c.x[i] = x;
                c.y[i] = y;
            }
        }

        public static bool QueenLightning(Co c, World w)
        {
            if (Session.Off("queenwall") || c.pc < 1 || c.pc > 3) return false;
            var wall = c.owner as ChessQueenLevelLightning;
            var properties = Exact.Get<LevelProperties.ChessQueen.Lightning>(wall, "properties");
            if (wall == null || wall.dead || wall.isGone || properties == null) return false;
            Vector3 position = wall.transform.position;
            float delay = c.pc == 3 ? 0f : c.WaitLeft;
            if (delay < 0f) return false;
            if (c.pc == 1) delay += Math.Max(0f, properties.lightningDelayTime - 13f / 24f);
            float speed = c.pc == 3 ? Exact.Get<float>(wall, "speed") : -Math.Sign(position.x) * properties.lightningSweepSpeed;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = position.x + speed * Math.Max(0f, Sim.T[i] - delay);
                c.y[i] = position.y;
            }
            return true;
        }

        public static bool Lime(Co c, World w)
        {
            if (Session.Off("limecode") || !c.Fresh || c.pc < 1 || c.pc > 5) return false;
            var properties = Exact.Get<LevelProperties.Saltbaker.Limes>(c.owner, "properties");
            if (properties == null || properties.angleLerpTime <= 0f) return false;
            float direction = Exact.Get<bool>(c.owner, "onLeft") ? 1f : -1f;
            float heightSign = Exact.Get<bool>(c.owner, "isHigh") ? 1f : -1f;
            Vector3 pos = c.owner.transform.position;
            float x = pos.x, y = pos.y, speed = c.L<float>("speed");
            float pivotX = c.L<float>("pivotX"), pivotY = c.L<float>("pivotY");
            float radiusX = c.L<float>("loopSizeX"), radiusY = c.L<float>("loopSizeY");
            float elapsed = c.L<float>("t"), angle = c.L<float>("angle");
            float exit = direction > 0 ? w.left - 300f : w.right + 300f;
            int phase = c.pc <= 2 ? 0 : c.pc == 3 ? 1 : 2;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = x;
                c.y[i] = y;
                if (phase == 0 && direction * (x - pivotX) < 0f)
                {
                    x += direction * speed * Sim.Tick;
                    continue;
                }
                if (phase <= 1 && angle < Mathf.PI)
                {
                    phase = 1;
                    elapsed += Sim.Tick;
                    angle += Mathf.Lerp(properties.angleSpeedToLerp.min, properties.angleSpeedToLerp.max,
                        elapsed / properties.angleLerpTime) * Sim.Tick;
                    x = pivotX + direction * Mathf.Sin(angle) * radiusX;
                    y = pivotY + heightSign * Mathf.Cos(angle) * radiusY;
                    continue;
                }
                if (phase < 2)
                {
                    phase = 2;
                    speed = properties.straightSpeed;
                }
                if (direction * (x - exit) > 0f)
                {
                    speed += properties.straightGravity * Sim.Tick;
                    x -= direction * speed * Sim.Tick;
                }
            }
            return true;
        }

        public static bool SallyDive(Co c, World w)
        {
            if (!c.Fresh || !c.L<bool>("attacking")) return false;
            Component s = c.owner;
            Vector3 p = s.transform.position;
            Vector2 dir = c.L<Vector2>("direction");
            float sp = Intent.F(s, "properties.CurrentState.diveKick.DiveSpeed");
            float half = Intent.Val(s, "bounds") is Vector2 b ? b.x / 2 : 0f, gy = Intent.Val(s, "ground") is Vector3 g ? g.y : -1e9f;
            float x = p.x, y = p.y, dt = Sim.Tick;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = x;
                c.y[i] = y;
                if (y <= gy) continue;
                if (dir.x > 0f ? x + half < w.right : x - half > w.left) x += dir.x * sp * dt;
                y += Mathf.Sign(dir.y) * sp * dt;
            }
            return true;
        }

        public static bool SallyRise(Co c, World w)
        {
            if (c.pc != 5 || !c.Fresh) return false;
            Vector3 a = c.L<Vector3>("start"), b = c.L<Vector3>("end"), p = c.owner.transform.position;
            float tp = c.L<float>("timePassed");
            c.x[0] = p.x;
            c.y[0] = p.y;
            for (int i = 1; i < Sim.N; i++)
            {
                Vector3 q = a + (b - a) * Math.Min((tp + i * Sim.Tick) / 0.1665f, 1f);
                c.x[i] = q.x;
                c.y[i] = q.y;
            }
            return true;
        }

        public static bool SallyRoll(Co c, World w)
        {
            if (c.pc != 2 || !c.Fresh) return false;
            Vector3 a = c.L<Vector3>("start"), b = c.L<Vector3>("end"), p = c.owner.transform.position;
            float pct = c.L<float>("pct"), dur = Intent.F(c.owner, "properties.CurrentState.jumpRoll.JumpRollDuration");
            c.x[0] = p.x;
            c.y[0] = p.y;
            for (int i = 1; i < Sim.N; i++)
            {
                Vector3 q = a + (b - a) * Math.Min(pct + i * Sim.Tick, dur);
                c.x[i] = q.x;
                c.y[i] = q.y;
            }
            return true;
        }

        public static bool SallyFall(Co c, World w)
        {
            if (c.pc != 1 || !c.Fresh) return false;
            Vector3 p = c.owner.transform.position;
            float speed = c.L<float>("speed"), off = c.L<float>("offset"), acc = Intent.F(c.owner, "properties.CurrentState.teleport.acceleration");
            int it = c.L<int>("iteration"), f = Frame;
            float y = p.y;
            for (int i = 0; i < Sim.N; i++)
            {
                if (i > 0 && i % f == 0 && y > off)
                {
                    y = Math.Max(y - speed * f * Sim.Tick, off);
                    speed += acc * it;
                    it++;
                }
                c.x[i] = p.x;
                c.y[i] = y;
            }
            return true;
        }

        public static bool DragonTail(Co c, World w)
        {
            if (Session.Off("dragontail") || c.pc != 2 && c.pc != 3 && c.pc != 4 && c.pc != 5) return false;
            Vector3 pos = c.owner.transform.position;
            float warn = c.pc == 2 ? c.WaitLeft : 0f;
            float rise = c.L<float>("inTime"), hold = c.pc == 4 ? c.WaitLeft : c.L<float>("holdTime");
            float fall = c.L<float>("outTime");
            if (warn < 0f || hold < 0f) return false;
            float yOut = DragonLevelTail.OUT_Y, yIn = DragonLevelTail.IN_Y, yStart = DragonLevelTail.START_Y;
            float elapsed = -warn;
            if (c.pc == 3)
                elapsed = rise * 2f / Mathf.PI * Mathf.Acos(1f - Mathf.InverseLerp(yStart, yIn, pos.y));
            else if (c.pc == 4)
                elapsed = rise;
            else if (c.pc == 5)
                elapsed = rise + hold + fall * 2f / Mathf.PI * Mathf.Acos(1f - Mathf.InverseLerp(yIn, yOut, pos.y));
            for (int i = 0; i < Sim.N; i++)
            {
                float t = elapsed + Sim.T[i];
                c.x[i] = pos.x;
                if (i == 0) c.y[i] = pos.y;
                else if (t <= 0f) c.y[i] = yStart;
                else if (t < rise) c.y[i] = EaseUtils.Ease(EaseUtils.EaseType.easeInSine, yStart, yIn, t / rise);
                else if (t <= rise + hold) c.y[i] = yIn;
                else c.y[i] = fall <= 0f ? yOut : EaseUtils.Ease(EaseUtils.EaseType.easeInSine, yIn, yOut, Mathf.Clamp01((t - rise - hold) / fall));
            }
            return true;
        }

        public static bool DragonMeteor(Co c, World w)
        {
            if (Session.Off("dragonmeteor") || c.pc != 1 && c.pc != 2) return false;
            var p = Exact.Get<DragonLevelMeteor.Properties>(c.owner, "properties");
            if (p == null || p.timeY <= 0f) return false;
            Vector3 pos = c.owner.transform.position;
            float start = c.L<Vector2>("start").y, end = c.L<Vector2>("end").y;
            bool opening = c.pc == 1;
            float duration = opening ? p.timeY / 2f : p.timeY;
            float fraction = start == end ? 0f : Mathf.Clamp01((pos.y - start) / (end - start));
            // Invert the current easing curve so the path starts at the observed height.
            float progress = opening ? 2f * Mathf.Asin(fraction) / Mathf.PI : Mathf.Acos(1f - 2f * fraction) / Mathf.PI;
            float elapsed = progress * duration;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = pos.x - p.speedX * Sim.T[i];
                c.y[i] = i == 0 ? pos.y : EaseUtils.Ease(opening ? EaseUtils.EaseType.easeOutSine : EaseUtils.EaseType.easeInOutSine,
                    start, end, Mathf.Clamp01(elapsed / duration));
                elapsed += Sim.Tick;
                if (elapsed <= duration) continue;
                elapsed -= duration;
                duration = p.timeY;
                start = end;
                end = -end;
                opening = false;
            }
            return true;
        }

        public static bool FireMarcher(Co c, World w)
        {
            if (Session.Off("dragonmarch") || c.pc < 3 || c.pc > 5) return false;
            var p = Exact.Get<LevelProperties.Dragon.FireMarchers>(c.owner, "properties");
            if (p == null) return false;
            float delay = c.pc == 3 ? c.WaitLeft : 0f;
            if (delay < 0f) return false;
            bool jumping = c.pc == 5;
            Vector2 velocity = c.L<Vector2>(jumping ? "velocity" : "bestLaunchVelocity");
            if (!jumping) velocity.x *= c.owner.transform.localScale.x;
            float elapsed = jumping ? c.L<float>("t") : 0f;
            Vector3 pos = c.owner.transform.position;
            for (int i = 0; i < Sim.N; i++)
            {
                float t = Math.Max(0f, Sim.T[i] - delay);
                c.x[i] = pos.x + velocity.x * t;
                c.y[i] = pos.y + (velocity.y - p.gravity * (elapsed + t / 2f)) * t;
            }
            return true;
        }

        public static bool Roulette(Co c, World w)
        {
            if (Session.Off("dicetwirl") || c.pc != 1 && c.pc != 2 || !c.Fresh) return false;
            var p = c.L<LevelProperties.DicePalaceRoulette.Twirl>("p");
            if (p == null) return false;
            Vector3 pos = c.owner.transform.position;
            float speed = Exact.Get<float>(c.owner, "speed");
            bool slow = Exact.Get<bool>(c.owner, "slowDown"), stop = Exact.Get<bool>(c.owner, "stopTwirl");
            int remaining = Mathf.CeilToInt(c.L<float>("twirlAmount")) - c.L<int>("i");
            float target = c.pc == 1 ? -630f : 490f;
            float stopDist = c.L<float>("stopDist"), increment = p.movementSpeed / 50f;
            int frame = Frame;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = pos.x;
                c.y[i] = pos.y;
                if (i % frame != 0 || remaining <= 0 || stop) continue;
                if (Math.Abs(target - pos.x) < stopDist) slow = true;
                pos.x = Mathf.MoveTowards(pos.x, target, speed * frame * Sim.Tick);
                if (slow && speed > 50f) speed -= increment;
                else if (slow) slow = false;
                else if (speed < p.movementSpeed) speed += increment;
                if (pos.x != target) continue;
                remaining--;
                target = target < 0f ? 490f : -630f;
                slow = false;
            }
            return true;
        }

        public static bool DiceChip(Co c, World w)
        {
            if (Session.Off("dicechips") || c.pc != 1 || !c.Fresh) return false;
            Transform chip = c.L<Transform>("chip");
            if (chip == null) return false;
            var p = Intent.Val(c.owner, "properties.CurrentState.chips") as LevelProperties.DicePalaceChips.Chips;
            Animator animator = c.owner.GetComponent<Animator>();
            if (p == null || animator == null) return false;
            c.root = chip;
            float end = c.L<float>("end"), start = c.L<float>("start");
            Vector3 pos = chip.position;
            float speed = Math.Abs(end - start) * p.chipSpeedMultiplier * animator.speed;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = Mathf.MoveTowards(pos.x, end, speed * Sim.T[i]);
                c.y[i] = pos.y;
            }
            return true;
        }

        public static bool MouseCanDash(Co c, World w)
        {
            if (Session.Off("mousecartroom") || c.pc != 2 || !c.Fresh) return false;
            Animator animator = c.owner.GetComponent<Animator>();
            float trigger = Event(animator, "StartDashMove", out AnimationClip clip);
            float playing = Playing(animator, clip, 1);
            var p = c.L<LevelProperties.Mouse.CanDash>("dashProperties");
            if (trigger < 0f || playing < 0f || p == null || p.time <= 0f) return false;
            float wait = Math.Max(0f, trigger - playing) / Math.Max(0.01f, animator.speed);
            Vector3 pos = c.owner.transform.position;
            float end = c.L<Vector2>("end").x;
            for (int i = 0; i < Sim.N; i++)
            {
                float progress = Mathf.Clamp01((Sim.T[i] - wait) / p.time);
                c.x[i] = EaseUtils.Ease(EaseUtils.EaseType.easeInSine, pos.x, end, progress);
                c.y[i] = pos.y;
            }
            return true;
        }

        public static bool MouseTween(Co c, World w)
        {
            if (Session.Off("mouseflames") || c.pc != 1 || !c.Fresh) return false;
            float duration = c.L<float>("time");
            if (duration <= 0f) return false;
            Vector2 start = c.L<Vector2>("start"), end = c.L<Vector2>("end");
            var ease = c.L<EaseUtils.EaseType>("ease");
            float elapsed = c.L<float>("t") - Frame * Sim.Tick;
            Vector3 position = c.owner.transform.position;
            float origin = EaseUtils.Ease(ease, start.x, end.x, Mathf.Clamp01(elapsed / duration));
            for (int i = 0; i < Sim.N; i++)
            {
                float fraction = Mathf.Clamp01((elapsed + Sim.T[i]) / duration);
                c.x[i] = position.x + EaseUtils.Ease(ease, start.x, end.x, fraction) - origin;
                c.y[i] = position.y;
            }
            return true;
        }

        public static bool ClownDuck(Co c, World w)
        {
            if (Session.Off("clownducks") || c.pc != 1 && c.pc != 2 || !c.Fresh) return false;
            var p = Exact.Get<LevelProperties.Clown.Duck>(c.owner, "properties");
            if (p == null) return false;
            float top = 360f, bottom = top - Exact.Get<float>(c.owner, "maxYPos");
            float end = c.L<float>("endPos");
            float speed = Exact.Get<float>(c.owner, "speedY"), original = Exact.Get<float>(c.owner, "originalSpeed");
            bool slow = Exact.Get<bool>(c.owner, "slowDown");
            Vector3 pos = c.owner.transform.position;
            int frame = Frame;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = pos.x;
                c.y[i] = pos.y;
                if (i % frame != 0) continue;
                if (slow && speed > original / 3f) speed -= 4f;
                else if (slow) slow = false;
                else speed = Math.Min(speed + 4f, original);
                if (pos.y == end)
                {
                    end = end == top ? bottom : top;
                    continue;
                }
                if (Math.Abs(pos.y - end) < 100f) slow = true;
                pos.x -= p.duckXMovementSpeed * frame * Sim.Tick;
                pos.y = Mathf.MoveTowards(pos.y, end, speed * frame * Sim.Tick);
            }
            return true;
        }

        public static bool Coaster(Co c, World w)
        {
            if (Session.Off("coasterpath") || c.pc != 1 && c.pc != 2) return false;
            var properties = Exact.Get<LevelProperties.Clown.Coaster>(c.owner, "properties");
            float wait = c.pc == 1 ? c.WaitLeft : 0f;
            if (properties == null || wait < 0f) return false;
            Vector3 pos = c.owner.transform.position;
            Vector3 velocity = -c.owner.transform.right * properties.coasterSpeed;
            for (int i = 0; i < Sim.N; i++)
            {
                float moving = Math.Max(0f, Sim.T[i] - wait);
                c.x[i] = pos.x + velocity.x * moving;
                c.y[i] = pos.y + velocity.y * moving;
            }
            return true;
        }

        public static bool Bumper(Co c, World w)
        {
            Component o = c.owner;
            object p = c.L<object>("p");
            string[] pat = c.L<string[]>("movementPattern");
            if (p == null || pat == null || pat.Length == 0 || !c.Fresh && c.pc != 2 && c.pc != 5 && c.pc != 8 && c.pc != 10) return false;
            float ms = Intent.F(p, "movementSpeed"), dur = Intent.F(p, "movementDuration"), delay = Intent.F(p, "movementDelay");
            float ds = Intent.F(p, "dashSpeed"), warn = Intent.F(p, "bumperDashWarning");
            bool flip = c.L<bool>("isFlipped"), notDashing = Intent.Val(o, "notDashing") is bool nd && nd;
            Co timer = Intent.Find(o, "dash_timer_cr");
            float tl = timer != null ? timer.WaitLeft : -1f;
            float fire = !notDashing ? w.time : timer == null ? float.MaxValue : tl >= 0f ? w.time + tl : timer.t0 + timer.L<float>("waitTime");
            bool creep = Session.Off("stillcar");
            int idx = c.L<int>("movementIndex");
            float t = c.L<float>("t"), x = o.transform.position.x, y = o.transform.position.y, dt = Sim.Tick, until = 0f;
            float lo = Level.Current.Left + 150f, hi = Level.Current.Right - 150f, end = flip ? Level.Current.Right - 250f : Level.Current.Left + 250f;
            bool back = c.pc == 3 || c.pc == 4, inc = c.pc != 6 && c.pc != 11;
            Animator an = o.GetComponent<Animator>();
            float rate = an != null ? Math.Max(0.01f, an.speed) : 1f, evA = Event(an, "MoveAStop", out AnimationClip ca) / rate, evB = Event(an, "MoveBStop", out AnimationClip cb) / rate;
            float stopAt = float.MaxValue;
            if (c.pc == 1 || c.pc == 3 || c.pc == 4)
            {
                float ev = back ? evB : evA, at = Playing(an, back ? cb : ca);
                if (ev >= 0f) stopAt = w.time + (at >= 0f ? Math.Max(0f, ev - at / rate) : ev);
                if (!creep || Intent.Val(o, "stop") is bool st && st) stopAt = w.time;
            }
            float vx = (flip ? ms : -ms) * (back ? -1f : 1f);
            int phase = c.pc == 1 || c.pc == 3 || c.pc == 4 || c.pc == 7 ? 0 : c.pc == 2 || c.pc == 5 ? 1 : c.pc == 8 ? 3 : c.pc == 9 ? 4 : c.pc == 10 ? 5 : 2;
            if (phase == 1) until = c.pcSince + delay;
            if (phase == 3) until = c.pcSince + warn;
            for (int i = 0; i < Sim.N; i++)
            {
                float now = w.time + i * dt;
                c.x[i] = x;
                c.y[i] = y;
                if (phase == 0)
                {
                    if (now >= fire) phase = 2;
                    else
                    {
                        if (!back || x >= lo && x <= hi)
                        {
                            x += vx * dt;
                            t += dt;
                        }
                        if (t >= dur || now >= stopAt)
                        {
                            phase = 1;
                            until = now + delay;
                            stopAt = float.MaxValue;
                        }
                    }
                }
                else if (phase == 1 && now >= until) phase = 2;
                else if (phase == 3 && now >= until) phase = 4;
                else if (phase == 4)
                {
                    x = Mathf.MoveTowards(x, end, ds * dt);
                    if (x == end) phase = 5;
                }
                if (phase != 2) continue;
                if (now >= fire)
                {
                    phase = 3;
                    until = now + warn;
                    continue;
                }
                if (inc) idx = (idx + 1) % pat.Length;
                inc = true;
                t = 0f;
                back = pat[idx].Length > 0 && pat[idx][0] == 'B';
                vx = (flip ? ms : -ms) * (back ? -1f : 1f);
                float evn = back ? evB : evA;
                stopAt = !creep ? now : evn >= 0f ? now + evn : float.MaxValue;
                phase = 0;
            }
            return true;
        }

        private static readonly Dictionary<string, float> clips = new Dictionary<string, float>();

        public static void Reset()
        {
            clips.Clear();
            events.Clear();
        }

        private static float ClipLength(Component o, string name, float d)
        {
            Animator an = o.GetComponent<Animator>();
            if (an == null || an.runtimeAnimatorController == null) return d;
            string key = an.runtimeAnimatorController.name + "|" + name;
            if (!clips.TryGetValue(key, out float len))
            {
                len = d;
                foreach (AnimationClip k in an.runtimeAnimatorController.animationClips)
                    if (k != null && k.name.EndsWith(name))
                    {
                        len = k.length;
                        break;
                    }
                clips[key] = len;
            }
            return len / Math.Max(an.speed, 0.01f);
        }

        public static bool Goopy(Co c, World w)
        {
            Component o = c.owner;
            object p = c.L<object>("p");
            string[] pat = c.L<string[]>("pattern");
            if (p == null || pat == null || pat.Length == 0) return false;
            float g, vy, sx, wait = 0f;
            bool up = true, left;
            if (c.pc == 4)
            {
                if (!c.Fresh) return false;
                vy = Intent.F(o, "velocityY");
                g = Intent.F(o, "gravity");
                sx = c.L<float>("speedX");
                up = c.L<bool>("goingUp");
                left = c.L<object>("moveDir")?.ToString() == "Left";
            }
            else if (c.pc == 2 || c.pc == 3)
            {
                string k = pat[Math.Max(0, Math.Min(c.L<int>("i"), pat.Length - 1))];
                bool high = k.Length > 0 && (k[0] == 'H' || k[0] == 'R');
                vy = Intent.F(p, high ? "highJumpVerticalSpeed" : "lowJumpVerticalSpeed");
                sx = Intent.F(p, high ? "highJumpHorizontalSpeed" : "lowJumpHorizontalSpeed");
                g = Intent.F(p, high ? "highJumpGravity" : "lowJumpGravity");
                left = Intent.Val(o, "facingDirection")?.ToString() == "Left";
                if (c.pc == 2) wait = Math.Max(0f, c.L<float>("delay") - (w.time - c.pcSince));
            }
            else return false;
            float maxX = Intent.F(o, "maxX"), gy = Intent.F(o, "onGroundY"), dt = Sim.Tick;
            Vector3 pos = o.transform.position;
            float x = pos.x, y = pos.y;
            bool landed = false;
            for (int n = 0; n < Sim.N; n++)
            {
                c.x[n] = x;
                c.y[n] = y;
                if (landed || n * dt < wait) continue;
                vy -= g * dt;
                x += (left ? -sx : sx) * dt;
                y += vy * dt;
                if (vy < 0f) up = false;
                if (left ? x < -maxX : x > maxX)
                {
                    x = left ? -maxX : maxX;
                    left = !left;
                    if (!up) sx = 0f;
                }
                if (!up && y <= gy)
                {
                    y = gy;
                    landed = true;
                }
            }
            return true;
        }

        public static bool HildaLoop(Co c, World w)
        {
            Component o = c.owner;
            Transform piv = Intent.Val(o, "pivotPoint") as Transform;
            if (!c.Fresh || piv == null || !(Intent.Val(o, "moving") is bool mv) || !mv) return false;
            float ang = Intent.F(o, "angle"), sp = Intent.F(o, "movementSpeed"), size = Intent.F(o, "loopSize"), two = Mathf.PI * 2f;
            bool inv = Intent.Val(o, "invert") is bool b && b;
            Vector3 off = Intent.Val(o, "pivotOffset") is Vector3 v ? v : Vector3.zero, p = o.transform.position;
            c.x[0] = p.x;
            c.y[0] = p.y;
            for (int i = 1; i < Sim.N; i++)
            {
                ang += sp * Sim.Tick;
                if (ang > two)
                {
                    inv = !inv;
                    ang -= two;
                }
                if (ang < 0f) ang += two;
                Vector3 bp = inv ? piv.position + off : piv.position;
                c.x[i] = bp.x - Mathf.Sin(ang) * size;
                c.y[i] = bp.y + Mathf.Cos(ang) * (inv ? -1f : 1f) * size;
            }
            return true;
        }

        public static bool HildaDash(Co c, World w)
        {
            Component o = c.owner;
            object p = c.L<object>("p");
            string[] pat = c.L<string[]>("pattern");
            if (p == null || pat == null || Intent.Val(o, "moving") is bool mv && mv) return false;
            if ((c.pc == 6 || c.pc == 8) && !c.Fresh) return false;
            float hold = Intent.F(p, "hold"), ds = Intent.F(p, "dashSpeed"), re = Intent.F(p, "reeentryDelay"), ss = Intent.F(p, "summonSpeed");
            Vector3 pos = o.transform.position, start = Intent.Val(o, "startPos") is Vector3 s0 ? s0 : pos;
            float rx = o.transform.right.x, anim = ClipLength(o, "Dash_Start", 0.5f), since = w.time - c.pcSince, dt = Sim.Tick;
            int k = c.L<int>("i");
            float wait = -1f;
            if (c.pc == 1) wait = k + 1 < pat.Length && pat[k + 1].Length > 0 && pat[k + 1][0] != 'D' ? c.L<float>("waitTime") - since + 0.1f + anim + hold + 0.2f : float.MaxValue;
            else if (c.pc == 2) wait = 0.1f - since + anim + hold + 0.2f;
            else if (c.pc == 3) wait = anim - since + hold + 0.2f;
            else if (c.pc == 4) wait = hold - since + 0.2f;
            else if (c.pc == 5) wait = 0.2f - since;
            else if (c.pc == 6) wait = 0f;
            else if (c.pc != 7 && c.pc != 8) return false;
            float x = pos.x, y = pos.y;
            bool gem = Intent.Val(o, "constellation") is object cs && cs.ToString() == "Gemini";
            float endX = start.x + (gem ? 100f : 0f), back = c.pc == 7 ? re - since : 0f;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = x;
                c.y[i] = y;
                float t = i * dt;
                if (wait >= 0f)
                {
                    if (t >= wait && x >= -1280f) x -= rx * ds * dt;
                }
                else if (t >= back)
                {
                    y = start.y;
                    if (x <= endX) x += rx * ss * dt;
                }
            }
            return true;
        }

        private static readonly Dictionary<string, KeyValuePair<AnimationClip, float>> events = new Dictionary<string, KeyValuePair<AnimationClip, float>>();

        public static float Event(Animator an, string fn, out AnimationClip clip)
        {
            clip = null;
            if (an == null || an.runtimeAnimatorController == null) return -1f;
            string key = an.runtimeAnimatorController.name + "|" + fn;
            if (!events.TryGetValue(key, out var ev))
            {
                ev = new KeyValuePair<AnimationClip, float>(null, -1f);
                foreach (AnimationClip k in an.runtimeAnimatorController.animationClips)
                    foreach (AnimationEvent e in k != null ? k.events : new AnimationEvent[0])
                        if (e.functionName == fn && ev.Key == null) ev = new KeyValuePair<AnimationClip, float>(k, e.time);
                events[key] = ev;
            }
            clip = ev.Key;
            return ev.Value;
        }

        public static float Playing(Animator an, AnimationClip clip, int layer = 0)
        {
            if (an == null || clip == null || layer >= an.layerCount || an.IsInTransition(layer)) return -1f;
            foreach (AnimatorClipInfo ci in an.GetCurrentAnimatorClipInfo(layer))
                if (ci.clip == clip)
                {
                    AnimatorStateInfo st = an.GetCurrentAnimatorStateInfo(layer);
                    float t = st.normalizedTime * clip.length;
                    return clip.isLooping ? t % clip.length : t;
                }
            return -1f;
        }

        public static float ArmX(float s, float a, float b, float sp, float back)
        {
            if (s < 0f || s >= back + sp) return float.NaN;
            if (s < sp) return Mathf.Lerp(a, b, s / sp);
            if (s < back) return b;
            return Mathf.Lerp(b, a, (s - back) / sp);
        }

        public static float ArmBack(DevilLevelDevilArm arm, float s, float sp, bool clapping = false)
        {
            Animator an = arm.GetComponent<Animator>();
            float ev = Event(an, "MoveAway", out AnimationClip clip);
            if (ev < 0f) return Math.Max(s, sp) + 0.35f;
            float rate = Math.Max(0.01f, an.speed);
            float now = Playing(an, clip);
            if (now >= 0f) return s + OnFrame(Math.Max(0f, ev - now) / rate);
            AnimatorStateInfo st = an.GetCurrentAnimatorStateInfo(0);
            float len = Math.Max(0.01f, st.length), trig = clapping ? s : Math.Max(s, Mathf.Ceil(0.85f * sp / Sim.Tick) * Sim.Tick);
            float nt = st.normalizedTime + (trig - s) / len, wait = (Mathf.Ceil(nt) - st.normalizedTime) * len + ev / rate;
            return s + (Session.Off("eventframe") ? wait + 0.5f * Frame * Sim.Tick : OnFrame(wait));
        }

        public static bool DevilArm(Co c, World w)
        {
            var arm = c.owner as DevilLevelDevilArm;
            if (arm == null || arm.state == DevilLevelDevilArm.State.Idle || Intent.Find(arm, "move_away_cr") != null) return false;
            float sp = c.L<float>("speed"), a = Intent.F(arm, "startX"), b = Intent.Val(arm, "endPos") is Transform e ? e.position.x : a;
            if (sp <= 0f) return false;
            float s = c.done ? sp + w.time - c.pcSince : c.L<float>("t"), back = ArmBack(arm, s, sp, c.done || c.L<bool>("isClapping")), y = arm.transform.position.y;
            for (int i = 0; i < Sim.N; i++)
            {
                float x = ArmX(s + i * Sim.Tick, a, b, sp, back);
                c.x[i] = float.IsNaN(x) ? a : x;
                c.y[i] = float.IsNaN(x) && i > 0 ? 1e6f : y;
            }
            return true;
        }

        public static bool DevilArmBack(Co c, World w)
        {
            if (c.pc != 1) return false;
            float a = c.L<float>("currentPos"), b = Intent.F(c.owner, "startX"), mt = c.L<float>("moveTime"), t = c.L<float>("t"), y = c.owner.transform.position.y;
            if (mt <= 0f) return false;
            for (int i = 0; i < Sim.N; i++)
            {
                float u = (t + i * Sim.Tick) / mt;
                c.x[i] = Mathf.Lerp(a, b, Math.Min(u, 1f));
                c.y[i] = u > 1f + Sim.Tick / mt && i > 0 ? 1e6f : y;
            }
            return true;
        }

        public static bool RibbyRoll(Co c, World w)
        {
            if (c.pc < 2 || c.pc > 6 || c.pc == 5 && !c.Fresh) return false;
            float a = c.L<float>("startX"), b = c.L<float>("endX"), time = Intent.F(c.L<object>("p"), "time"), y = c.owner.transform.position.y;
            if (time <= 0f) return false;
            float left = Math.Max(0f, c.WaitLeft);
            float s = c.pc == 2 ? -(left + 1f) : c.pc == 3 ? -left : c.pc == 4 ? 0f : c.pc == 5 ? c.L<float>("t") : time;
            for (int i = 0; i < Sim.N; i++)
            {
                float u = s + i * Sim.Tick;
                c.x[i] = u <= 0f ? a : u >= time ? b : a + (b - a) * (1f - Mathf.Cos(u / time * Mathf.PI / 2f));
                c.y[i] = y;
            }
            return true;
        }

        public static bool SallySlide(Co c, World w)
        {
            if (c.pc != 1 || !c.Fresh) return false;
            float a = c.L<float>("startPos"), b = c.L<float>("endPos"), t = c.L<float>("t"), time = c.L<float>("time"), ft = c.L<float>("frameTime");
            Vector3 p = c.owner.transform.position;
            float x = p.x;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = x;
                c.y[i] = p.y;
                if (t >= time) continue;
                t += Sim.Tick;
                ft += Sim.Tick;
                if (ft <= 1f / 24f) continue;
                ft -= 1f / 24f;
                x = Mathf.Lerp(a, b, (1f - Mathf.Cos(Mathf.PI * t / time)) / 2f);
            }
            return true;
        }

        public static bool SallyDrop(Co c, World w)
        {
            if (c.pc != 1 || !c.Fresh) return false;
            Vector3 p = c.owner.transform.position;
            float gy = Intent.Val(c.owner, "ground") is Vector3 g ? g.y : p.y, y = p.y;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = p.x;
                c.y[i] = y;
                y = Math.Max(gy, y - 700f * Sim.Tick);
            }
            return true;
        }

        public static bool DogBalloon(Co c, World w)
        {
            if (c.pc != 1 && c.pc != 2 || c.pc == 2 && !c.Fresh) return false;
            Vector3 p = c.owner.transform.position, d = Intent.Val(c.owner, "pointAtPlayer") is Vector3 v ? v : Vector3.zero;
            float sp = Intent.F(c.owner, "velocity"), left = c.pc == 1 ? Math.Max(0f, c.WaitLeft) : 0f;
            for (int i = 0; i < Sim.N; i++)
            {
                float s = Math.Max(0f, i * Sim.Tick - left) * sp;
                c.x[i] = p.x + d.x * s;
                c.y[i] = p.y + d.y * s;
            }
            return true;
        }

        public static bool SpiderDrop(Co c, World w)
        {
            if (c.pc < 1 || c.pc > 3 || !c.Fresh && c.pc != 2) return false;
            float y0 = c.L<float>("startY"), dy = Intent.F(c.owner, "moveDistanceY"), mt = c.L<float>("moveTime"), t = c.L<float>("t"), x = c.owner.transform.position.x;
            if (mt <= 0f) return false;
            for (int i = 0; i < Sim.N; i++)
            {
                float u = Math.Min(1f, (t + i * Sim.Tick) / mt);
                c.x[i] = x;
                c.y[i] = c.pc == 1 ? y0 + dy * Mathf.Sin(u * Mathf.PI / 2f) : c.pc == 2 ? y0 + dy : y0 + dy - dy * (1f - Mathf.Cos(u * Mathf.PI / 2f));
            }
            return true;
        }

        private static float OutSine(float a, float b, float v) => a + (b - a) * Mathf.Sin(Mathf.Clamp01(v) * Mathf.PI / 2f);

        private static float SawX(float s, float idle, float a, float b, float delay, float at)
        {
            if (s < delay) return OutSine(idle, a, s / delay);
            float u = s - delay;
            if (u >= at) return idle;
            float pr = u / at * 2f;
            return pr <= 1f ? OutSine(a, b, pr) : OutSine(idle, b, 2f - pr);
        }

        public static bool SawBlade(Co c, World w)
        {
            if (c.pc != 1 && c.pc != 2 || !c.Fresh) return false;
            Component o = c.owner;
            object p = c.L<object>("p");
            float idle = Intent.F(o, "idleX"), a = Intent.F(o, "attackMinX"), b = Intent.F(o, "attackMaxX"), delay = Intent.F(p, "delayBeforeAttack"), sp = Intent.F(p, "speed");
            if (delay <= 0f || sp <= 0f) return false;
            float at = 2f * Math.Abs(b - a) / sp, s = (c.pc == 1 ? 0f : delay) + c.L<float>("t");
            Transform par = o.transform.parent;
            float scale = par != null ? par.lossyScale.x : 1f, now = SawX(s, idle, a, b, delay, at);
            Vector3 q = o.transform.position;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = q.x + (SawX(s + i * Sim.Tick, idle, a, b, delay, at) - now) * scale;
                c.y[i] = q.y;
            }
            return true;
        }

        private static float Ball(float s, bool up)
        {
            while (s >= 0.5f)
            {
                s -= 0.5f;
                up = !up;
            }
            float v = s / 0.5f * Mathf.PI / 2f;
            return up ? 500f * Mathf.Sin(v) : 500f * Mathf.Cos(v);
        }

        public static bool TigerBall(Co c, World w)
        {
            if (c.pc != 1 && c.pc != 2 || !c.Fresh || !(c.owner is FrogsLevelTigerBullet tb) || tb.bullet == null) return false;
            c.root = tb.bullet.transform;
            float t = c.L<float>("t"), sp = Intent.F(tb, "speed"), sy = c.root.lossyScale.y, now = Ball(t, c.pc == 1);
            Vector3 q = c.root.position;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = q.x - sp * i * Sim.Tick;
                c.y[i] = q.y + (Ball(t + i * Sim.Tick, c.pc == 1) - now) * sy;
            }
            return true;
        }

        public static bool MorphRoll(Co c, World w)
        {
            if (c.pc < 1 || c.pc > 3 || c.pc == 3 && !c.Fresh) return false;
            Vector2 a = c.L<Vector2>("start"), b = c.L<Vector2>("end");
            float left = Math.Max(0f, c.WaitLeft), s = c.pc == 1 ? -(left + 1.5f) : c.pc == 2 ? -left : c.L<float>("t");
            for (int i = 0; i < Sim.N; i++)
            {
                float u = Mathf.Clamp01(s + i * Sim.Tick);
                c.x[i] = a.x + (b.x - a.x) * u;
                c.y[i] = a.y + (b.y - a.y) * u;
            }
            return true;
        }

        private static readonly List<Vector3> segs = new List<Vector3>();

        private static float SegAngle(List<Vector3> list, float s, float hold)
        {
            float a = hold;
            foreach (Vector3 g in list)
            {
                if (!float.IsNaN(g.z)) a = s >= g.x ? g.z : g.y + (g.z - g.y) * Mathf.Clamp01(s / Math.Max(1e-4f, g.x));
                if (s < g.x) return a;
                s -= g.x;
            }
            return a;
        }

        private static void TweenNow(Component o, List<Vector3> list)
        {
            Co tc = Intent.Find(o, "tweenRotation_cr");
            if (tc == null) return;
            float time = tc.L<float>("time"), t = tc.L<float>("t"), a = tc.L<float>("start"), b = tc.L<float>("end");
            float u = time > 0f ? Mathf.Clamp01(t / time) : 1f;
            list.Add(new Vector3(Math.Max(0f, (time - t) * 3f), a + (b - a) * u, b));
        }

        public static bool Shotbot(Co c, World w)
        {
            if (c.pc < 1 || c.pc > 9) return false;
            Component o = c.owner;
            float spd = Intent.F(o, "speedPCT"), tw = 3f * c.L<float>("rotTime"), sc = c.L<float>("scale");
            float fs = Intent.Val(o, "flightSpeed") is int f ? f : 0f;
            Vector2 tm = Intent.Val(o, "time") is Vector2 v ? v : Vector2.zero;
            if (fs <= 0f) return false;
            float z = o.transform.eulerAngles.z, nan = float.NaN;
            segs.Clear();
            int pc = c.pc;
            if (pc % 2 == 1 && pc > 1) TweenNow(o, segs);
            else segs.Add(new Vector3(Math.Max(0f, c.WaitLeft), nan, nan));
            float[] wait = { 0f, 1.8f * spd, tm.x * spd, 0f, tm.y * spd, 0f, tm.x * spd, 0f, tm.y * spd, 0f };
            float[] a0 = { 0f, 0f, 0f, 180f, 0f, 90f, 0f, 0f, 0f, 90f }, a1 = { 0f, 0f, 0f, 90f, 0f, 0f, 0f, 90f, 0f, 180f };
            for (int k = 0, q = pc; k < 12; k++)
            {
                q = q >= 9 ? 2 : q + 1;
                segs.Add(q % 2 == 1 ? new Vector3(tw, a0[q] * (q == 5 ? sc : q == 7 ? 1f : sc), a1[q] * (q == 5 ? 1f : sc)) : new Vector3(wait[q], nan, nan));
            }
            var intro = new List<Vector3>();
            Co ic = pc == 1 ? Intent.Find(o, "intro_cr") : null;
            if (ic != null && ic.pc >= 1 && ic.pc <= 3)
            {
                float it = 0.15f * spd;
                if (ic.pc == 1) intro.Add(new Vector3(Math.Max(0f, ic.WaitLeft), nan, nan));
                else TweenNow(o, intro);
                if (ic.pc == 1) intro.Add(new Vector3(it, 180f * sc, 270f * sc));
                if (ic.pc <= 2) intro.Add(new Vector3(it, 270f * sc, 180f * sc));
            }
            float introEnd = 0f;
            foreach (Vector3 g in intro) introEnd += g.x;
            Vector3 p = o.transform.position;
            float x = p.x, y = p.y;
            for (int i = 0; i < Sim.N; i++)
            {
                c.x[i] = x;
                c.y[i] = y;
                float s = i * Sim.Tick, ang = s < introEnd ? SegAngle(intro, s, z) : SegAngle(segs, s, introEnd > 0f ? 180f * sc : z);
                x += Mathf.Cos(ang * Mathf.Deg2Rad) * fs * sc * Sim.Tick;
                y += Mathf.Sin(ang * Mathf.Deg2Rad) * fs * sc * Sim.Tick;
            }
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Gatsby
{
    public static class Kind
    {
        public const int Hazard = 1, Damageable = 2, Pink = 4, Projectile = 8, Platform = 16;
    }

    public sealed class BossState
    {
        public float hp, hp_max, next_trigger;
        public int phase, phase_count, pattern = -1, next_pattern = -1;
        public string phase_name = "";
        public bool known;
    }

    public sealed class Box
    {
        public int id, kind, animHash, ai = -1, part, parts, layer;
        public float x, y, w, h, vx, vy, ax, ay, gw, gh, animT;
        public bool tickOk, bossPart, arming, hidden, exact, piece, ghost, soft, intent;
        public string cls = "", owner = "";
        public Collider2D col;
        public Component comp;
        public Animator animator;
        public readonly float[] px = new float[Sim.N], py = new float[Sim.N], pw = new float[Sim.N], ph = new float[Sim.N];
        public readonly float[] aimDist = new float[Sim.N];
        public readonly float[] kx = new float[Sim.N], ky = new float[Sim.N], kw = new float[Sim.N], kh = new float[Sim.N];
        public readonly float[] qx = new float[Sim.N], qy = new float[Sim.N], qw = new float[Sim.N], qh = new float[Sim.N];
        public bool peeked;
        public float rootSpeed;
        public int aimAt = -1, aimMode;
        public Homer homer;
        public float aimX0, aimY0, aimOffX, aimOffY;
        public bool Has(int k) => (kind & k) != 0;
    }

    public sealed class Homer
    {
        public float x, y, ang, t, tb, ease, death, rot, speed, offX, offY, vy, hw, hh;
        public Vector2 launch;
        public Vector4[] boom;
        public bool ground, on, alive, dropper, falling;
        public int dir, expiry;
    }

    public sealed class Me
    {
        public float x, y, w, h, footX, footY, vx, vy, superMeter, stone;
        public int hp, face = 1, lookX, lookY, dashDir, dashTicks, holdLeft;
        public bool alive, grounded, ducking, dashing, dashReady, jumpReady, jumpHolding, parryReady, parrying, hit, usingEx,
            invincible, canEx, plane, shrunk;
        public float planeTx, planeTy, planeSpeed, planeOffX, planeOffY, bigSpeed, smallSpeed, invLeft, wallL = -1e9f, wallR = 1e9f, wallD = -1e9f, wallU = 1e9f;
        public Vector2 bigSize, smallSize, bigOff, smallOff, muzzle;
        public int shrinkState;
        public bool planeFalloff = true, exBusy;
    }

    public sealed class World
    {
        public int MaxView = 160;
        public readonly Me me = new Me();
        public readonly BossState boss = new BossState();
        public readonly List<Box> all = new List<Box>(256), hazards = new List<Box>(128), platforms = new List<Box>(8),
            switches = new List<Box>(8), shootable = new List<Box>(32);
        public float left, right, ground, ceiling, camX, camY, viewW, viewH, pitY = -1e9f, time;
        public bool hasPit;
        public Level level;
        public AbstractPlayerController player;

        private sealed class Brain
        {
            public Animator Anim;
            public UnityEngine.Object Owner;
            public Func<object, int> State;
            public string OwnerName = "", ClassName = "";
            public bool BossPart;
            public Component Comp;
        }

        private sealed class Parts
        {
            public bool never, hurtTag, plat;
            public AbstractCollidableObject[] touch;
            public bool firstHurts, seenOnce;
            public DamageReceiver dr;
            public DamageReceiverChild drc;
            public AbstractProjectile proj;
            public AbstractLevelEntity ent;
            public ParrySwitch ps;
        }

        private sealed class OffObj
        {
            public Component c;
            public Collider2D col;
            public SpriteRenderer sr;
            public bool proj;
        }

        private readonly Dictionary<int, Parts> parts = new Dictionary<int, Parts>();
        private readonly List<OffObj> offs = new List<OffObj>();
        private int reads;

        private int KindOf(Collider2D col, int id)
        {
            if (!parts.TryGetValue(id, out Parts p)) parts[id] = p = MakeParts(col);
            if (p.never) return 0;
            bool hurts = p.hurtTag;
            for (int i = 0; i < p.touch.Length && !hurts; i++)
            {
                AbstractCollidableObject c = p.touch[i];
                if (c == null || !c.enabled) continue;
                if (c is CollisionChild child)
                {
                    AbstractCollidableObject par = ParentOf(child);
                    hurts = par != null && ReactsToPlayer(par.GetType()) || childPlayerEvent != null && childPlayerEvent.GetValue(child) != null;
                }
                else hurts = true;
            }
            if (!p.seenOnce)
            {
                p.seenOnce = true;
                p.firstHurts = hurts;
            }
            if (Session.Off("livetouch")) hurts = p.firstHurts;
            int kind = hurts ? Kind.Hazard : 0;
            if (p.dr != null && p.dr.enabled && p.dr.type == DamageReceiver.Type.Enemy) kind |= Kind.Damageable;
            else if (p.drc != null && p.drc.enabled && p.drc.Receiver != null && p.drc.Receiver.enabled && p.drc.Receiver.type == DamageReceiver.Type.Enemy)
                kind |= Kind.Damageable;
            if (p.proj != null)
            {
                if (p.proj.dead)
                {
                    if (Session.Off("deadhit") || !col.enabled || !hurts) return 0;
                    return Kind.Hazard | Kind.Projectile;
                }
                kind |= Kind.Projectile;
                if (p.proj.CanParry) kind |= Kind.Pink;
            }
            else
            {
                if (p.ent != null && p.ent.canParry) kind |= Kind.Pink;
                if (p.ps != null && p.ps.enabled && p.ps.IsParryable) kind |= Kind.Pink;
            }
            if (kind == 0 && p.plat) kind |= Kind.Platform;
            return kind;
        }

        private static Parts MakeParts(Collider2D col)
        {
            GameObject go = col.gameObject;
            string tag = go.tag;
            var p = new Parts();
            if (tag == "Player" || tag == "PlayerProjectile" || go.name.StartsWith("Level_Weapon") || go.name.StartsWith("Plane_Weapon")
                || go.GetComponentInParent<AbstractPlayerController>() != null)
            {
                p.never = true;
                return p;
            }
            Transform parent = go.transform.parent;
            p.hurtTag = tag == "EnemyProjectile" || tag == "Enemy" || parent != null && parent.gameObject.tag == "Enemy" && (tag != "ParrySwitch" || Session.Off("switchtag"));
            p.hurtTag |= CatPawCollider(go, parent);
            var touch = new List<AbstractCollidableObject>();
            foreach (AbstractCollidableObject c in go.GetComponents<AbstractCollidableObject>())
            {
                if (c == null) continue;
                if (c is CollisionChild child)
                {
                    AbstractCollidableObject par = ParentOf(child);
                    if (par != null && ReactsToPlayer(par.GetType()) || childPlayerEvent != null) touch.Add(c);
                    continue;
                }
                if (c is LevelPlatform || IsPlayerSide(c.GetType())) continue;
                if (ReactsToPlayer(c.GetType())) touch.Add(c);
            }
            p.touch = touch.ToArray();
            p.dr = go.GetComponent<DamageReceiver>();
            p.drc = go.GetComponent<DamageReceiverChild>();
            p.proj = go.GetComponent<AbstractProjectile>();
            p.ent = go.GetComponent<AbstractLevelEntity>();
            p.ps = go.GetComponent<ParrySwitch>();
            p.plat = go.GetComponent<LevelPlatform>() != null;
            return p;
        }

        private sealed class Ticks
        {
            public Collider2D Col;
            public int Part = -1, Parts;
            public Vector4 S0, S1, S2;
            public int N;
        }

        private static readonly Dictionary<Type, Func<object, int>> stateGetters = new Dictionary<Type, Func<object, int>>();
        private static readonly Dictionary<Type, bool> bossPartTypes = new Dictionary<Type, bool>(), contactTypes = new Dictionary<Type, bool>();
        private static readonly FieldInfo childParent = AccessTools.Field(typeof(CollisionChild), "collisionParent");
        private static readonly FieldInfo childPlayerEvent = AccessTools.Field(typeof(CollisionChild), "OnPlayerCollision");
        private static readonly PropertyInfo projDirection = AccessTools.Property(typeof(BasicProjectile), "Direction");
        private static readonly FieldInfo projAccGravity = AccessTools.Field(typeof(BasicProjectile), "_accumulativeGravity");
        private static readonly string[] playerSide =
            { "LevelPlayer", "PlanePlayer", "AbstractLevelWeapon", "AbstractPlaneWeapon", "Weapon", "PlaneWeapon", "AbstractPlayer" };
        private static readonly List<Vector2> shape = new List<Vector2>(16);

        private readonly Collider2D[] buffer = new Collider2D[2048];
        private readonly Dictionary<int, Brain> brains = new Dictionary<int, Brain>();
        private readonly Dictionary<int, Ticks> ticks = new Dictionary<int, Ticks>();
        private readonly Dictionary<int, Box> boxes = new Dictionary<int, Box>();
        private readonly HashSet<int> seen = new HashSet<int>();
        private readonly List<int> stale = new List<int>();
        private Dictionary<int, Vector2> hiddenPrev = new Dictionary<int, Vector2>(), hiddenNext = new Dictionary<int, Vector2>();
        private LevelPit pit;
        private int pitTry;
        private Level pitLevel;

        public void Reset()
        {
            brains.Clear();
            parts.Clear();
            pieceIds.Clear();
            offs.Clear();
            reads = 0;
            ticks.Clear();
            boxes.Clear();
            hiddenPrev.Clear();
            hiddenNext.Clear();
            all.Clear();
            hazards.Clear();
        }

        private readonly Dictionary<Collider2D, Vector4[]> split = new Dictionary<Collider2D, Vector4[]>();
        private readonly Dictionary<long, int> pieceIds = new Dictionary<long, int>();
        private int nextPiece = int.MinValue + 1;

        private int PieceId(int id, int k)
        {
            long key = ((long)id << 5) | (uint)k;
            if (!pieceIds.TryGetValue(key, out int pid)) pieceIds[key] = pid = nextPiece++;
            return pid;
        }

        public void SampleTick()
        {
            split.Clear();
            foreach (Ticks t in ticks.Values)
            {
                if (t.Col == null || !t.Col.enabled || !t.Col.gameObject.activeInHierarchy)
                {
                    t.N = 0;
                    continue;
                }
                Vector4 s;
                if (t.Part >= 0)
                {
                    if (!split.TryGetValue(t.Col, out Vector4[] ps))
                    {
                        Shapes.Split(t.Col);
                        split[t.Col] = ps = Shapes.Pieces.ToArray();
                    }
                    if (ps.Length != t.Parts)
                    {
                        t.N = 0;
                        continue;
                    }
                    s = ps[t.Part];
                }
                else
                {
                    Bounds b = t.Col.bounds;
                    s = new Vector4(b.center.x, b.center.y, b.size.x, b.size.y);
                }
                if (t.N > 0 && (Mathf.Abs(s.x - t.S2.x) > 80f * Session.SampleEvery || Mathf.Abs(s.y - t.S2.y) > 80f * Session.SampleEvery)) t.N = 0;
                t.S0 = t.S1;
                t.S1 = t.S2;
                t.S2 = s;
                t.N++;
            }
        }

        public void Read()
        {
            I = this;
            level = Level.Current;
            player = PlayerManager.GetPlayer(PlayerId.PlayerOne);
            time = level != null ? level.LevelTime : 0f;
            ReadArena();
            Motor.Read(player, me);
            BossInfo.Read(level, boss);
            ReadBoxes();
            if (Session.Off("canon")) return;
            all.Sort(Canon);
            hazards.Sort(Canon);
            platforms.Sort(Canon);
            switches.Sort(Canon);
            shootable.Sort(Canon);
        }

        private static int Canon(Box a, Box b)
        {
            int c = string.CompareOrdinal(a.cls, b.cls);
            if (c == 0) c = a.x.CompareTo(b.x);
            if (c == 0) c = a.y.CompareTo(b.y);
            if (c == 0) c = a.w.CompareTo(b.w);
            if (c == 0) c = a.h.CompareTo(b.h);
            if (c == 0) c = a.part.CompareTo(b.part);
            return c;
        }

        private void ReadArena()
        {
            if (level != pitLevel || pit == null && ++pitTry % 30 == 0)
            {
                pitLevel = level;
                pit = UnityEngine.Object.FindObjectOfType<LevelPit>();
            }
            hasPit = pit != null && pit.isActiveAndEnabled;
            pitY = hasPit ? pit.transform.position.y + pit.ExtraOffset : -1e9f;
            if (level != null)
            {
                left = level.Left;
                right = level.Right;
                ground = level.Ground;
                ceiling = level.Ceiling;
            }
            Camera cam = Camera.main;
            if (cam != null && cam.orthographic)
            {
                camX = cam.transform.position.x;
                camY = cam.transform.position.y;
                viewH = cam.orthographicSize * 2f;
                viewW = viewH * cam.aspect;
            }
            else
            {
                camX = (left + right) * 0.5f;
                camY = (ground + ceiling) * 0.5f;
                viewW = right - left;
                viewH = ceiling - ground;
            }
        }

        private void ReadBoxes()
        {
            all.Clear();
            hazards.Clear();
            platforms.Clear();
            switches.Clear();
            shootable.Clear();
            seen.Clear();
            var min = new Vector2(camX - viewW * 0.5f - MaxView, camY - viewH * 0.5f - MaxView);
            var max = new Vector2(camX + viewW * 0.5f + MaxView, camY + viewH * 0.5f + MaxView);
            bool q = Physics2D.queriesHitTriggers;
            Physics2D.queriesHitTriggers = true;
            int n = Physics2D.OverlapAreaNonAlloc(min, max, buffer, ~0);
            Physics2D.queriesHitTriggers = q;
            float dt = Time.fixedDeltaTime * Session.SampleEvery;
            for (int i = 0; i < n; i++)
            {
                Collider2D col = buffer[i];
                buffer[i] = null;
                if (col == null || !col.enabled) continue;
                int cid = col.GetInstanceID();
                int kind = KindOf(col, cid);
                if (kind == 0) continue;
                int parts = Kind.Hazard == (kind & Kind.Hazard) && !Session.Off("split") ? Shapes.Split(col) : 0;
                if (parts == 0)
                {
                    Bounds bb = col.bounds;
                    Shapes.Pieces.Clear();
                    Shapes.Pieces.Add(new Vector4(bb.center.x, bb.center.y, bb.size.x, bb.size.y));
                    parts = 1;
                }
                Vector4[] geo = Shapes.Pieces.ToArray();
                for (int part = 0; part < parts; part++)
                {
                int id = parts == 1 ? cid : PieceId(cid, part);
                Vector4 g = geo[part];
                Box e = Get(id, col, kind);
                e.piece = parts > 1;
                e.part = part;
                e.parts = parts;
                e.x = g.x;
                e.y = g.y;
                e.w = g.z;
                e.h = g.w;
                e.arming = e.hidden = false;
                if (ticks.TryGetValue(id, out Ticks tk) && tk.N >= 3)
                {
                    e.tickOk = true;
                    e.vx = (tk.S2.x - tk.S1.x) / dt;
                    e.vy = (tk.S2.y - tk.S1.y) / dt;
                    e.ax = (tk.S2.x - 2f * tk.S1.x + tk.S0.x) / (dt * dt);
                    e.ay = (tk.S2.y - 2f * tk.S1.y + tk.S0.y) / (dt * dt);
                    e.gw = (tk.S2.z - tk.S1.z) / dt;
                    e.gh = (tk.S2.w - tk.S1.w) / dt;
                }
                else
                {
                    e.tickOk = false;
                    e.vx = e.vy = e.ax = e.ay = e.gw = e.gh = 0f;
                    ExactProjectileMotion(col, e);
                }
                if (tk == null) ticks[id] = tk = new Ticks();
                tk.Col = col;
                tk.Part = parts > 1 ? part : -1;
                tk.Parts = parts;
                Add(e);
                }
            }
            AddOffColliders(min, max);
            stale.Clear();
            foreach (int id in ticks.Keys) if (!seen.Contains(id)) stale.Add(id);
            foreach (int id in stale)
            {
                ticks.Remove(id);
                boxes.Remove(id);
            }
            if (parts.Count > 4096) parts.Clear();
        }

        private Box Get(int id, Collider2D col, int kind)
        {
            if (!boxes.TryGetValue(id, out Box e)) boxes[id] = e = new Box { id = id };
            e.kind = kind;
            e.col = col;
            e.layer = col != null ? col.gameObject.layer : 0;
            Brain br = BrainOf(col, id);
            e.cls = br.ClassName;
            e.owner = br.OwnerName;
            e.comp = br.Comp;
            e.bossPart = br.BossPart && br.Owner != null;
            e.animHash = 0;
            e.animator = br.Anim;
            e.ai = -1;
            try
            {
                Animator an = br.Anim;
                if (an != null && an.isActiveAndEnabled && an.runtimeAnimatorController != null)
                {
                    AnimatorStateInfo s = an.GetCurrentAnimatorStateInfo(0);
                    e.animHash = s.shortNameHash;
                    e.animT = s.normalizedTime - Mathf.Floor(s.normalizedTime);
                }
                if (br.State != null && br.Owner != null) e.ai = br.State(br.Owner);
            }
            catch (Exception)
            {
            }
            return e;
        }

        private void Add(Box e)
        {
            seen.Add(e.id);
            all.Add(e);
            if (e.Has(Kind.Hazard)) hazards.Add(e);
            if (e.Has(Kind.Platform)) platforms.Add(e);
            if (e.Has(Kind.Pink) && !e.Has(Kind.Hazard | Kind.Projectile)) switches.Add(e);
            if (e.Has(Kind.Damageable) && !e.Has(Kind.Projectile)) shootable.Add(e);
        }

        private void AddOffColliders(Vector2 min, Vector2 max)
        {
            if (reads++ % 10 == 0)
            {
                offs.Clear();
                foreach (AbstractProjectile proj in UnityEngine.Object.FindObjectsOfType<AbstractProjectile>())
                {
                    Collider2D col = proj != null ? proj.GetComponent<Collider2D>() : null;
                    if (col != null) offs.Add(new OffObj { c = proj, col = col, proj = true });
                }
                foreach (AbstractCollidableObject c in UnityEngine.Object.FindObjectsOfType<AbstractCollidableObject>())
                {
                    if (c == null || c is AbstractProjectile) continue;
                    Collider2D col = c.GetComponent<Collider2D>();
                    SpriteRenderer sr = col != null ? c.GetComponentInChildren<SpriteRenderer>() : null;
                    if (sr != null) offs.Add(new OffObj { c = c, col = col, sr = sr });
                }
            }
            hiddenNext.Clear();
            float dt = Time.fixedDeltaTime * Session.Gap;
            foreach (OffObj o in offs)
            {
                if (o.c == null || o.col == null || o.col.enabled) continue;
                if (o.proj)
                {
                    var proj = (AbstractProjectile)o.c;
                    if (proj.dead || !proj.isActiveAndEnabled) continue;
                    if (proj is SallyStagePlayLevelMeteor sm && sm.state != SallyStagePlayLevelMeteor.State.Meteor && !Session.Off("openmeteor")) continue;
                    int k = OffHazard(o.col, min, max, out Bounds pb);
                    if (k == 0) continue;
                    int np = Session.Off("split") ? 0 : Shapes.Split(o.col);
                    if (np <= 1)
                    {
                        Box pe = Off(o.col, k, pb);
                        pe.arming = true;
                        Add(pe);
                        continue;
                    }
                    Vector4[] geo = Shapes.Pieces.ToArray();
                    int cid = o.col.GetInstanceID();
                    for (int q = 0; q < np; q++)
                    {
                        Box pe = Off(o.col, k, new Bounds(new Vector3(geo[q].x, geo[q].y), new Vector3(geo[q].z, geo[q].w)), PieceId(cid, q));
                        pe.arming = pe.piece = true;
                        Add(pe);
                    }
                    continue;
                }
                bool hoseWarning = o.c is RobotLevelHoseLaser && !Session.Off("robotwarning");
                if (!((MonoBehaviour)o.c).isActiveAndEnabled ||
                    !hoseWarning && (o.sr == null || !o.sr.enabled || o.sr.sprite == null || o.sr.color.a < 0.1f)) continue;
                int kind = OffHazard(o.col, min, max, out Bounds b);
                if (kind == 0) continue;
                int id = o.col.GetInstanceID();
                hiddenNext[id] = b.center;
                bool tracked = hiddenPrev.TryGetValue(id, out Vector2 last);
                if (!hoseWarning && (!tracked || ((Vector2)b.center - last).magnitude < 2f)) continue;
                int hp = Session.Off("split") ? 0 : Shapes.Split(o.col);
                Vector4[] hg = hp > 1 ? Shapes.Pieces.ToArray() : null;
                for (int q = 0; q < Math.Max(hp, 1); q++)
                {
                    Box e = hg == null ? Off(o.col, kind, b) :
                        Off(o.col, kind, new Bounds(new Vector3(hg[q].x, hg[q].y), new Vector3(hg[q].z, hg[q].w)), PieceId(id, q));
                    e.vx = tracked ? (b.center.x - last.x) / dt : 0f;
                    e.vy = tracked ? (b.center.y - last.y) / dt : 0f;
                    e.arming = e.hidden = true;
                    Add(e);
                    if (hg == null) break;
                }
            }
            var tmp = hiddenPrev;
            hiddenPrev = hiddenNext;
            hiddenNext = tmp;
        }

        private Box Off(Collider2D col, int kind, Bounds b, int id = 0)
        {
            Box e = Get(id != 0 ? id : col.GetInstanceID(), col, kind);
            e.piece = id != 0;
            e.x = b.center.x;
            e.y = b.center.y;
            e.w = b.size.x;
            e.h = b.size.y;
            e.tickOk = false;
            e.vx = e.vy = e.ax = e.ay = e.gw = e.gh = 0f;
            return e;
        }

        private int OffHazardI(Collider2D col, Vector2 min, Vector2 max, out Bounds b) => OffHazard(col, min, max, out b);

        private static World I;

        private static int OffHazard(Collider2D col, Vector2 min, Vector2 max, out Bounds b)
        {
            b = default(Bounds);
            if (col == null || col.enabled || !ShapeBounds(col, out b)) return 0;
            if (b.max.x < min.x || b.min.x > max.x || b.max.y < min.y || b.min.y > max.y) return 0;
            int kind = I.KindOf(col, col.GetInstanceID());
            return (kind & Kind.Hazard) != 0 ? kind : 0;
        }

        private static void ExactProjectileMotion(Collider2D col, Box e)
        {
            BasicProjectile bp = col.GetComponent<BasicProjectile>();
            if (bp == null || projDirection == null) return;
            try
            {
                Vector3 dir = (Vector3)projDirection.GetValue(bp, null);
                float acc = projAccGravity != null ? (float)projAccGravity.GetValue(bp) : 0f;
                e.tickOk = true;
                e.vx = dir.x * bp.Speed;
                e.vy = dir.y * bp.Speed - acc;
                e.ay = -bp.Gravity;
            }
            catch (Exception)
            {
            }
        }

        private static AbstractCollidableObject ParentOf(CollisionChild child) =>
            childParent != null ? childParent.GetValue(child) as AbstractCollidableObject : null;

        private Brain BrainOf(Collider2D col, int id)
        {
            if (brains.TryGetValue(id, out Brain b)) return b;
            b = new Brain { Anim = col.GetComponentInParent<Animator>() };
            foreach (AbstractCollidableObject c in col.GetComponents<AbstractCollidableObject>())
            {
                if (c == null) continue;
                if (c is CollisionChild child)
                {
                    AbstractCollidableObject parent = ParentOf(child);
                    if (parent == null) continue;
                    b.ClassName = parent.GetType().Name;
                    b.Comp = parent;
                    break;
                }
                b.ClassName = c.GetType().Name;
                b.Comp = c;
                break;
            }
            AbstractLevelEntity owner = col.GetComponentInParent<AbstractLevelEntity>();
            if (owner != null)
            {
                Type t = owner.GetType();
                b.Owner = owner;
                b.State = StateGetter(t);
                b.OwnerName = t.Name;
                b.BossPart = IsBossPartType(t) && col.GetComponent<AbstractProjectile>() == null;
            }
            return brains[id] = b;
        }

        private static bool IsBossPartType(Type t)
        {
            if (bossPartTypes.TryGetValue(t, out bool r)) return r;
            for (Type b = t; b != null && !r; b = b.BaseType)
                r = b.Name == "Entity" && b.DeclaringType != null && b.DeclaringType.DeclaringType == typeof(LevelProperties);
            return bossPartTypes[t] = r;
        }

        private static Func<object, int> StateGetter(Type t)
        {
            if (stateGetters.TryGetValue(t, out Func<object, int> g)) return g;
            PropertyInfo prop = AccessTools.Property(t, "state");
            if (prop != null && prop.PropertyType.IsEnum && prop.GetGetMethod(true) != null)
                g = o => Convert.ToInt32(prop.GetValue(o, null));
            else
            {
                FieldInfo field = AccessTools.Field(t, "state");
                if (field != null && field.FieldType.IsEnum) g = o => Convert.ToInt32(field.GetValue(o));
            }
            return stateGetters[t] = g;
        }

        public static bool ShapeBounds(Collider2D col, out Bounds b)
        {
            Transform t = col.transform;
            b = new Bounds();
            shape.Clear();
            if (col is BoxCollider2D box)
            {
                Vector2 h = box.size * 0.5f;
                shape.Add(box.offset + new Vector2(-h.x, -h.y));
                shape.Add(box.offset + new Vector2(h.x, -h.y));
                shape.Add(box.offset + new Vector2(-h.x, h.y));
                shape.Add(box.offset + new Vector2(h.x, h.y));
            }
            else if (col is CircleCollider2D circle)
            {
                Vector3 c = t.TransformPoint(circle.offset), s = t.lossyScale;
                float r = circle.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
                b = new Bounds(new Vector3(c.x, c.y, 0f), new Vector3(2f * r, 2f * r, 0f));
                return r > 0f;
            }
            else if (col is PolygonCollider2D poly)
            {
                for (int i = 0; i < poly.pathCount; i++)
                    foreach (Vector2 v in poly.GetPath(i)) shape.Add(poly.offset + v);
            }
            if (shape.Count == 0) return false;
            Vector3 first = t.TransformPoint(shape[0]);
            b = new Bounds(new Vector3(first.x, first.y, 0f), Vector3.zero);
            foreach (Vector2 v in shape)
            {
                Vector3 w = t.TransformPoint(v);
                b.Encapsulate(new Vector3(w.x, w.y, 0f));
            }
            return b.size.x > 0f && b.size.y > 0f;
        }

        private static bool ReactsToPlayer(Type t)
        {
            if (contactTypes.TryGetValue(t, out bool r)) return r;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type b = t; b != null && b != typeof(AbstractCollidableObject) && !r; b = b.BaseType)
                r = b.GetMethod("OnCollisionPlayer", all) != null;
            return contactTypes[t] = r;
        }

        private static bool TouchHurts(GameObject go)
        {
            foreach (AbstractCollidableObject c in go.GetComponents<AbstractCollidableObject>())
            {
                if (c == null || !c.enabled) continue;
                if (c is CollisionChild child)
                {
                    AbstractCollidableObject parent = ParentOf(child);
                    if (parent != null && ReactsToPlayer(parent.GetType())) return true;
                    if (childPlayerEvent != null && childPlayerEvent.GetValue(child) != null) return true;
                    continue;
                }
                if (c is LevelPlatform || IsPlayerSide(c.GetType())) continue;
                if (ReactsToPlayer(c.GetType())) return true;
            }
            return false;
        }

        private static bool IsPlayerSide(Type t)
        {
            for (Type b = t; b != null; b = b.BaseType)
                foreach (string prefix in playerSide)
                    if (b.Name.StartsWith(prefix)) return true;
            return false;
        }

        public static int Classify(Collider2D col)
        {
            GameObject go = col.gameObject;
            string tag = go.tag;
            if (tag == "Player" || tag == "PlayerProjectile") return 0;
            if (go.name.StartsWith("Level_Weapon") || go.name.StartsWith("Plane_Weapon")) return 0;
            if (go.GetComponentInParent<AbstractPlayerController>() != null) return 0;
            int kind = 0;
            Transform parent = go.transform.parent;
            if (tag == "EnemyProjectile" || tag == "Enemy" || (parent != null && parent.gameObject.tag == "Enemy") ||
                CatPawCollider(go, parent) || TouchHurts(go))
                kind |= Kind.Hazard;
            DamageReceiver dr = go.GetComponent<DamageReceiver>();
            DamageReceiverChild drc;
            if (dr != null && dr.enabled && dr.type == DamageReceiver.Type.Enemy)
                kind |= Kind.Damageable;
            else if ((drc = go.GetComponent<DamageReceiverChild>()) != null && drc.enabled && drc.Receiver != null
                     && drc.Receiver.enabled && drc.Receiver.type == DamageReceiver.Type.Enemy)
                kind |= Kind.Damageable;
            AbstractProjectile proj = go.GetComponent<AbstractProjectile>();
            if (proj != null)
            {
                if (proj.dead) return 0;
                kind |= Kind.Projectile;
                if (proj.CanParry) kind |= Kind.Pink;
            }
            else
            {
                AbstractLevelEntity ent = go.GetComponent<AbstractLevelEntity>();
                if (ent != null && ent.canParry) kind |= Kind.Pink;
                ParrySwitch ps = go.GetComponent<ParrySwitch>();
                if (ps != null && ps.enabled && ps.IsParryable) kind |= Kind.Pink;
            }
            if (kind == 0 && go.GetComponent<LevelPlatform>() != null) kind |= Kind.Platform;
            return kind;
        }

        private static bool CatPawCollider(GameObject go, Transform parent) => go.name == "Collider" &&
            parent != null && !Session.Off("mousepaw") && parent.GetComponent<MouseLevelCatPaw>() != null;
    }
}

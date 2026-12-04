using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Gatsby
{
    public static class Motor
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static FieldInfo fJump, fDash, fParry, fVel, fHit, hState, jState, jTimer, dState, dTimer, dDir, dSince, pState;
        private static PropertyInfo vTotal, vY;
        private static FieldInfo plPos, plProps, plSpeed, plShrunk, plFalloff, plCols, drTimer;
        private static bool ready;

        private static void Init()
        {
            ready = true;
            Type m = typeof(LevelPlayerMotor);
            fJump = m.GetField("jumpManager", Any);
            fDash = m.GetField("dashManager", Any);
            fParry = m.GetField("parryManager", Any);
            fVel = m.GetField("velocityManager", Any);
            fHit = m.GetField("hitManager", Any);
            hState = fHit.FieldType.GetField("state", Any);
            jState = fJump.FieldType.GetField("state", Any);
            jTimer = fJump.FieldType.GetField("timer", Any);
            dState = fDash.FieldType.GetField("state", Any);
            dTimer = fDash.FieldType.GetField("timer", Any);
            dDir = fDash.FieldType.GetField("direction", Any);
            dSince = fDash.FieldType.GetField("timeSinceGroundDash", Any);
            pState = fParry.FieldType.GetField("state", Any);
            vTotal = fVel.FieldType.GetProperty("Total", Any);
            vY = fVel.FieldType.GetProperty("y", Any);
            Type pm = typeof(PlanePlayerMotor);
            plPos = pm.GetField("pos", Any);
            plProps = pm.GetField("properties", Any);
            plSpeed = plProps.FieldType.GetField("speed", Any);
            plShrunk = plProps.FieldType.GetField("shrunkSpeed", Any);
            plFalloff = pm.GetField("USE_FALLOFF", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            plCols = typeof(PlanePlayerColliderManager).GetField("colliders", Any);
            drTimer = typeof(PlayerDamageReceiver).GetField("timer", Any);
        }

        private static void Walls(Vector2 at, Me m)
        {
            m.wallL = m.wallD = -1e9f;
            m.wallR = m.wallU = 1e9f;
            if (Session.Off("planewalls")) return;
            Vector2 o = at + new Vector2(-20f, 15f), tall = new Vector2(1f, 100f), wide = new Vector2(100f, 1f);
            RaycastHit2D l = Physics2D.BoxCast(o, tall, 0f, Vector2.left, 4000f, 262144), r = Physics2D.BoxCast(o, tall, 0f, Vector2.right, 4000f, 262144);
            RaycastHit2D u = Physics2D.BoxCast(o, wide, 0f, Vector2.up, 4000f, 524288), d = Physics2D.BoxCast(o, wide, 0f, Vector2.down, 4000f, 1048576);
            if (l.collider != null) m.wallL = l.point.x + 70f;
            if (r.collider != null) m.wallR = r.point.x - 30f;
            if (u.collider != null) m.wallU = u.point.y - 65f;
            if (d.collider != null) m.wallD = d.point.y + 35f;
        }

        private static int State(FieldInfo owner, FieldInfo state, object motor) => Convert.ToInt32(state.GetValue(owner.GetValue(motor)));

        public static void Read(AbstractPlayerController p, Me m)
        {
            if (!ready) Init();
            m.alive = p != null && !p.IsDead;
            if (p == null) return;
            Vector3 c = p.center;
            m.x = c.x;
            m.y = c.y;
            m.footX = p.transform.position.x;
            m.footY = p.transform.position.y;
            if (p.collider != null)
            {
                m.w = p.collider.bounds.size.x;
                m.h = p.collider.bounds.size.y;
            }
            m.invincible = !p.CanTakeDamage;
            PlayerDamageReceiver dr = p.damageReceiver;
            m.invLeft = dr != null && drTimer != null && dr.state == PlayerDamageReceiver.State.Invulnerable ? Math.Max(0f, (float)drTimer.GetValue(dr)) : 0f;
            PlayerStatsManager st = p.stats;
            if (st != null)
            {
                m.hp = st.Health;
                m.superMeter = st.SuperMeter;
                m.canEx = st.CanUseEx;
                m.stone = st.StoneTime;
            }
            if (p is LevelPlayerController lp && lp.motor != null)
            {
                LevelPlayerMotor mo = lp.motor;
                m.plane = false;
                m.grounded = mo.Grounded;
                m.ducking = mo.Ducking;
                m.dashing = mo.Dashing;
                m.parrying = mo.Parrying;
                m.hit = mo.IsHit;
                m.usingEx = mo.IsUsingSuperOrEx;
                m.lookX = mo.LookDirection.x.Value;
                m.lookY = mo.LookDirection.y.Value;
                int fx = mo.TrueLookDirection.x.Value;
                if (fx != 0) m.face = fx;
                object vm = fVel.GetValue(mo);
                Vector2 v = (Vector2)vTotal.GetValue(vm, null);
                float ry = (float)vY.GetValue(vm, null);
                bool kick = !Session.Off("springkick");
                m.vx = v.x;
                m.vy = kick && !m.grounded && ry < -1f ? -ry * Sim.ParrySpeed : v.y;
                object jm = fJump.GetValue(mo), dm = fDash.GetValue(mo);
                int js = Convert.ToInt32(jState.GetValue(jm)), ds = Convert.ToInt32(dState.GetValue(dm));
                float jt = (float)jTimer.GetValue(jm), dt = (float)dTimer.GetValue(dm), since = (float)dSince.GetValue(dm);
                m.jumpReady = m.grounded && js == 0;
                m.jumpHolding = js == 1;
                m.holdLeft = js == 1 ? Math.Max(0, Sim.JumpHeldTicks - (Mathf.RoundToInt(jt / Time.fixedDeltaTime) - 1)) : 0;
                m.dashReady = ds == 0 && (!m.grounded || since > 0.1f);
                m.dashDir = Convert.ToInt32(dDir.GetValue(dm));
                m.dashTicks = m.dashing ? Math.Max(Sim.DashMoveTicks - Mathf.RoundToInt(dt / Time.fixedDeltaTime), 1) : 0;
                m.parryReady = !m.grounded && State(fParry, pState, mo) == 0 && (!kick || js != 0 && State(fHit, hState, mo) != 2);
                return;
            }
            if (p is PlanePlayerController pp)
            {
                m.plane = true;
                m.shrunk = pp.Shrunk;
                m.parrying = pp.Parrying;
                m.grounded = m.ducking = m.dashing = false;
                PlanePlayerMotor mo = pp.motor;
                if (mo == null) return;
                m.lookX = mo.MoveDirection.x.Value;
                m.lookY = mo.MoveDirection.y.Value;
                Vector2 pos = (Vector2)plPos.GetValue(mo);
                object props = plProps.GetValue(mo);
                m.planeTx = pos.x;
                m.planeTy = pos.y;
                m.bigSpeed = (float)plSpeed.GetValue(props);
                m.smallSpeed = (float)plShrunk.GetValue(props);
                m.planeSpeed = m.shrunk ? m.smallSpeed : m.bigSpeed;
                m.shrinkState = (int)pp.animationController.ShrinkState;
                m.exBusy = pp.WeaponBusy;
                m.muzzle = pp.weaponManager.GetBulletPosition();
                Walls(pp.transform.position, m);
                var cm = pp.GetComponent<PlanePlayerColliderManager>();
                if (cm != null && plCols != null && plCols.GetValue(cm) is PlanePlayerColliderManager.ColliderPropertiesGroup g)
                {
                    Vector3 sc = pp.transform.lossyScale;
                    Vector2 k = new Vector2(Math.Abs(sc.x), Math.Abs(sc.y));
                    m.bigSize = Vector2.Scale(g.@default.size, k);
                    m.smallSize = Vector2.Scale(g.shrunk.size, k);
                    m.bigOff = g.@default.center;
                    m.smallOff = g.shrunk.center;
                }
                m.planeFalloff = plFalloff == null || (bool)plFalloff.GetValue(null);
                m.planeOffX = m.x - m.footX;
                m.planeOffY = m.y - m.footY;
                m.vx = mo.Velocity.x;
                m.vy = mo.Velocity.y;
                m.parryReady = !pp.Parrying;
            }
        }
    }
}

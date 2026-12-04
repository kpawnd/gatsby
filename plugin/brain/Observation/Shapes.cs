using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gatsby
{
    public static class Shapes
    {
        private static readonly List<Vector2> pts = new List<Vector2>(64);
        public static readonly List<Vector4> Pieces = new List<Vector4>(16);

        public static int Split(Collider2D col)
        {
            Pieces.Clear();
            pts.Clear();
            Transform t = col.transform;
            if (col is CircleCollider2D circle && !Session.Off("circles"))
            {
                Vector3 sc = t.lossyScale;
                float r = circle.radius * Math.Max(Math.Abs(sc.x), Math.Abs(sc.y));
                if (r >= 200f)
                {
                    Vector2 c = t.TransformPoint(circle.offset);
                    Slabs(c.x, c.y, r);
                    return Pieces.Count;
                }
            }
            if (col is BoxCollider2D box)
            {
                Vector2 h = box.size * 0.5f;
                pts.Add(t.TransformPoint(box.offset + new Vector2(-h.x, -h.y)));
                pts.Add(t.TransformPoint(box.offset + new Vector2(h.x, -h.y)));
                pts.Add(t.TransformPoint(box.offset + new Vector2(h.x, h.y)));
                pts.Add(t.TransformPoint(box.offset + new Vector2(-h.x, h.y)));
            }
            else if (col is PolygonCollider2D poly)
                for (int p = 0; p < poly.pathCount; p++)
                    foreach (Vector2 v in poly.GetPath(p)) pts.Add(t.TransformPoint(poly.offset + v));
            if (pts.Count < 3) return Whole(col);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (Vector2 p in pts)
            {
                x0 = Math.Min(x0, p.x);
                x1 = Math.Max(x1, p.x);
                y0 = Math.Min(y0, p.y);
                y1 = Math.Max(y1, p.y);
            }
            float aabb = (x1 - x0) * (y1 - y0), best = float.MaxValue;
            Vector2 u = Vector2.right, v2 = Vector2.up;
            float a0 = 0, a1 = 0, b0 = 0, b1 = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 d = pts[(i + 1) % pts.Count] - pts[i];
                float len = d.magnitude;
                if (len < 1f) continue;
                Vector2 du = d / len, dv = new Vector2(-du.y, du.x);
                float p0 = float.MaxValue, p1 = float.MinValue, q0 = float.MaxValue, q1 = float.MinValue;
                foreach (Vector2 p in pts)
                {
                    float pu = Vector2.Dot(p, du), pv = Vector2.Dot(p, dv);
                    p0 = Math.Min(p0, pu);
                    p1 = Math.Max(p1, pu);
                    q0 = Math.Min(q0, pv);
                    q1 = Math.Max(q1, pv);
                }
                float area = (p1 - p0) * (q1 - q0);
                if (area < best)
                {
                    best = area;
                    u = du;
                    v2 = dv;
                    a0 = p0;
                    a1 = p1;
                    b0 = q0;
                    b1 = q1;
                }
            }
            if (best * 1.4f >= aabb || aabb < 40000f) return Whole(col, x0, y0, x1, y1);
            if (a1 - a0 < b1 - b0)
            {
                Vector2 tu = u;
                u = v2;
                v2 = tu;
                Swap(ref a0, ref b0);
                Swap(ref a1, ref b1);
            }
            Vector2 lu = t.InverseTransformDirection(u);
            if (lu.x < -1e-3f || lu.x <= 1e-3f && lu.y < 0f)
            {
                u = -u;
                float na = -a1;
                a1 = -a0;
                a0 = na;
            }
            float L = a1 - a0, W = Math.Max(b1 - b0, 1f);
            int k = Mathf.Clamp(Mathf.CeilToInt(L / (0.66f * W)), 2, 24);
            for (int s = 0; s < k; s++)
            {
                float c0 = a0 + L * s / k, c1 = a0 + L * (s + 1) / k;
                Vector2 p00 = u * c0 + v2 * b0, p01 = u * c0 + v2 * b1, p10 = u * c1 + v2 * b0, p11 = u * c1 + v2 * b1;
                float sx0 = Math.Min(Math.Min(p00.x, p01.x), Math.Min(p10.x, p11.x)), sx1 = Math.Max(Math.Max(p00.x, p01.x), Math.Max(p10.x, p11.x));
                float sy0 = Math.Min(Math.Min(p00.y, p01.y), Math.Min(p10.y, p11.y)), sy1 = Math.Max(Math.Max(p00.y, p01.y), Math.Max(p10.y, p11.y));
                Pieces.Add(new Vector4((sx0 + sx1) / 2, (sy0 + sy1) / 2, sx1 - sx0, sy1 - sy0));
            }
            return k;
        }

        private static void Swap(ref float a, ref float b)
        {
            float t = a;
            a = b;
            b = t;
        }

        public const int SlabCount = 7;

        public static void Slabs(float cx, float cy, float r)
        {
            float h = 2f * r / SlabCount;
            for (int j = 0; j < SlabCount; j++)
            {
                float y0 = cy - r + j * h, y1 = y0 + h, d = y0 <= cy && cy <= y1 ? 0f : Math.Min(Math.Abs(y0 - cy), Math.Abs(y1 - cy));
                float hw = (float)Math.Sqrt(Math.Max(0f, r * r - d * d));
                Pieces.Add(new Vector4(cx, (y0 + y1) / 2, 2f * hw, h));
            }
        }

        private static int Whole(Collider2D col)
        {
            Bounds b;
            if (col.enabled) b = col.bounds;
            else if (!World.ShapeBounds(col, out b)) return 0;
            Pieces.Add(new Vector4(b.center.x, b.center.y, b.size.x, b.size.y));
            return 1;
        }

        private static int Whole(Collider2D col, float x0, float y0, float x1, float y1)
        {
            if (col.enabled) return Whole(col);
            Pieces.Add(new Vector4((x0 + x1) / 2, (y0 + y1) / 2, x1 - x0, y1 - y0));
            return 1;
        }
    }
}

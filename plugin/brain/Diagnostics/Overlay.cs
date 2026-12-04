using UnityEngine;

namespace Gatsby
{
    public static class Overlay
    {
        private static Texture2D white;
        private static GUIStyle text, label, big;
        private static readonly Color Hazard = new Color(1f, 0.25f, 0.2f, 0.95f), Off = new Color(1f, 0.25f, 0.2f, 0.45f);
        private static readonly Color Shootable = new Color(1f, 0.9f, 0.2f, 0.95f), Pink = new Color(1f, 0.45f, 0.85f, 1f);
        private static readonly Color Platform = new Color(0.3f, 0.85f, 1f, 0.8f), Boss = new Color(1f, 0.55f, 0.1f, 1f);
        private static readonly Color Cuphead = new Color(0.3f, 1f, 0.4f, 1f), Fore = new Color(1f, 1f, 1f, 0.55f);
        private static readonly Color Exact = new Color(0.6f, 1f, 0.6f, 0.8f), Plan = new Color(0.4f, 0.9f, 1f, 0.95f);
        private static readonly Color AimC = new Color(1f, 1f, 0.5f, 0.8f), Shade = new Color(0f, 0f, 0f, 0.6f);

        private static void Init()
        {
            if (white == null)
            {
                white = new Texture2D(1, 1);
                white.SetPixel(0, 0, Color.white);
                white.Apply();
            }
            if (text != null) return;
            text = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = false };
            text.normal.textColor = Color.white;
            label = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            big = new GUIStyle(GUI.skin.label) { fontSize = 28, alignment = TextAnchor.MiddleCenter };
            big.normal.textColor = Color.white;
        }

        public static void Blackout(string msg)
        {
            Init();
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.blackTexture);
            GUI.Label(new Rect(0, Screen.height * 0.35f, Screen.width, 120), "Gatsby is testing with drawing off\n" + msg +
                "\nPress " + Plugin.ReleaseKey.Value + " to stop", big);
        }

        public static void Draw(World w, Planner p, string status)
        {
            if (Event.current.type != EventType.Repaint) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            Init();
            foreach (Box e in w.all)
            {
                Color c = e.arming ? Off : e.Has(Kind.Pink) ? Pink : e.bossPart ? Boss : e.Has(Kind.Hazard) ? Hazard : e.Has(Kind.Damageable) ? Shootable : Platform;
                Box(cam, e.x - e.w / 2, e.y - e.h / 2, e.x + e.w / 2, e.y + e.h / 2, c, e.bossPart ? 3f : 2f);
                if (e.bossPart && e.owner != "")
                {
                    Vector2 tl = Gui(cam, e.x - e.w / 2, e.y + e.h / 2);
                    Label(new Rect(tl.x, tl.y - 18f, 300f, 18f), e.owner, Boss);
                }
                if (!e.Has(Kind.Hazard) || e.arming) continue;
                Color f = e.exact ? Exact : Fore;
                for (int i = 0; i + 8 < Sim.N && i < 32; i += 8) Line(Gui(cam, e.px[i], e.py[i]), Gui(cam, e.px[i + 8], e.py[i + 8]), f, 2f);
                Dot(Gui(cam, e.px[32], e.py[32]), f, 5f);
            }
            Me m = w.me;
            Box(cam, m.x - m.w / 2, m.y - m.h / 2, m.x + m.w / 2, m.y + m.h / 2, Cuphead, 3f);
            for (int i = 0; i + 4 < Sim.N; i += 4) Line(Gui(cam, p.path.x[i], p.path.y[i]), Gui(cam, p.path.x[i + 4], p.path.y[i + 4]), Plan, 3f);
            if (p.aim != null) Line(Gui(cam, p.aim[0], p.aim[1]), Gui(cam, p.aim[2], p.aim[3]), AimC, 2f);
            string s = status + "\n" + p.first + " > " + p.then + "   cost " + p.cost.ToString("0.0") + "   clear " + p.clear.ToString("0");
            Vector2 size = text.CalcSize(new GUIContent(s));
            var r = new Rect(10f, Screen.height - size.y - 18f, size.x + 16f, size.y + 10f);
            Fill(r, Shade);
            GUI.Label(new Rect(r.x + 8f, r.y + 5f, size.x + 4f, size.y), s, text);
        }

        private static Vector2 Gui(Camera cam, float x, float y)
        {
            Vector3 s = cam.WorldToScreenPoint(new Vector3(x, y, 0f));
            return new Vector2(s.x, Screen.height - s.y);
        }

        private static void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = Color.white;
        }

        private static void Box(Camera cam, float x0, float y0, float x1, float y1, Color c, float t)
        {
            Vector2 a = Gui(cam, x0, y1), b = Gui(cam, x1, y0);
            float x = Mathf.Min(a.x, b.x), y = Mathf.Min(a.y, b.y), wd = Mathf.Abs(b.x - a.x), ht = Mathf.Abs(b.y - a.y);
            Fill(new Rect(x, y, wd, t), c);
            Fill(new Rect(x, y + ht - t, wd, t), c);
            Fill(new Rect(x, y, t, ht), c);
            Fill(new Rect(x + wd - t, y, t, ht), c);
        }

        private static void Line(Vector2 a, Vector2 b, Color c, float t)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            Matrix4x4 saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            Fill(new Rect(a.x, a.y - t / 2f, len, t), c);
            GUI.matrix = saved;
        }

        private static void Dot(Vector2 p, Color c, float s) => Fill(new Rect(p.x - s / 2f, p.y - s / 2f, s, s), c);

        private static void Label(Rect r, string s, Color c)
        {
            label.normal.textColor = Color.black;
            GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), s, label);
            label.normal.textColor = c;
            GUI.Label(r, s, label);
        }
    }
}

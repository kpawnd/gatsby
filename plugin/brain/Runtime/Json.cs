using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Gatsby
{
    public static class Json
    {
        public static string O(params object[] kv)
        {
            var sb = new StringBuilder("{");
            for (int i = 0; i + 1 < kv.Length; i += 2)
            {
                if (i > 0) sb.Append(',');
                Str(sb, kv[i].ToString());
                sb.Append(':');
                Val(sb, kv[i + 1]);
            }
            return sb.Append('}').ToString();
        }

        public static string Of(object v)
        {
            var sb = new StringBuilder();
            Val(sb, v);
            return sb.ToString();
        }

        public sealed class Raw
        {
            public readonly string Text;
            public Raw(string text) => Text = text;
        }

        private static void Val(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case Raw r: sb.Append(r.Text); break;
                case string s: Str(sb, s); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case float f: Num(sb, f); break;
                case double d: Num(sb, (float)d); break;
                case int n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                case IDictionary<string, object> m:
                    sb.Append('{');
                    bool firstM = true;
                    foreach (var kv in m)
                    {
                        if (!firstM) sb.Append(',');
                        firstM = false;
                        Str(sb, kv.Key);
                        sb.Append(':');
                        Val(sb, kv.Value);
                    }
                    sb.Append('}');
                    break;
                case IEnumerable e:
                    sb.Append('[');
                    bool firstE = true;
                    foreach (object x in e)
                    {
                        if (!firstE) sb.Append(',');
                        firstE = false;
                        Val(sb, x);
                    }
                    sb.Append(']');
                    break;
                default: Str(sb, Convert.ToString(v, CultureInfo.InvariantCulture)); break;
            }
        }

        private static void Num(StringBuilder sb, float f)
        {
            if (float.IsNaN(f) || float.IsInfinity(f)) f = 0f;
            sb.Append(f.ToString("0.###", CultureInfo.InvariantCulture));
        }

        private static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else sb.Append(c < ' ' ? ' ' : c);
            }
            sb.Append('"');
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RimBridge.Core
{
    /// <summary>
    /// Turns a section's JSON into compact, LLM-friendly markdown: bullets for scalars, tables for lists of flat records,
    /// nulls and empty values dropped. Pure and deterministic (same input, same text) so files only change when data changes.
    /// </summary>
    public static class MarkdownRenderer
    {
        private static readonly string[] LabelKeys = { "name", "label", "building", "id", "item", "faction", "incident" };

        public static string Render(string title, string json, params string[] headerLines)
        {
            var sb = new StringBuilder();
            sb.Append("# ").Append(title).Append('\n');
            foreach (string h in headerLines) if (!string.IsNullOrEmpty(h)) sb.Append("> ").Append(h).Append('\n');
            sb.Append('\n');
            object root;
            try { root = MiniJson.Parse(json); }
            catch (Exception ex) { sb.Append("(could not render: ").Append(ex.Message).Append(")\n"); return sb.ToString(); }
            Top(sb, root);
            return sb.ToString();
        }

        private static void Top(StringBuilder sb, object root)
        {
            var o = root as JObj;
            if (o != null)
            {
                foreach (var kv in o)
                {
                    if (kv.Value == null) continue;
                    if (IsScalar(kv.Value)) { sb.Append("- ").Append(kv.Key).Append(": ").Append(Fmt(kv.Value)).Append('\n'); continue; }
                    if (IsEmpty(kv.Value)) { sb.Append("- ").Append(kv.Key).Append(": none\n"); continue; }
                    sb.Append("\n## ").Append(kv.Key).Append("\n\n");
                    Body(sb, kv.Value, 0);
                }
                return;
            }
            var l = root as List<object>;
            if (l != null) { if (l.Count == 0) sb.Append("none\n"); else Body(sb, l, 0); return; }
            sb.Append(Fmt(root)).Append('\n');
        }

        // Render a non-scalar value at the given indent (no heading).
        private static void Body(StringBuilder sb, object v, int ind)
        {
            var o = v as JObj;
            if (o != null) { Props(sb, o, ind, null); return; }
            var l = (List<object>)v;
            if (l.All(IsScalar)) { Pad(sb, ind).Append(string.Join(", ", l.Select(Fmt))).Append('\n'); return; }
            if (IsFlatRecords(l)) { Table(sb, l, ind); return; }
            int n = 0;
            foreach (object e in l)
            {
                n++;
                var eo = e as JObj;
                if (eo == null) { Pad(sb, ind).Append("- ").Append(IsScalar(e) ? Fmt(e) : "(nested)").Append('\n'); continue; }
                string label = LabelOf(eo, n, out string used);
                Pad(sb, ind).Append(ind == 0 ? "### " : "- **").Append(label).Append(ind == 0 ? "" : "**").Append('\n');
                Props(sb, eo, ind == 0 ? 0 : ind + 2, used);
                if (ind == 0) sb.Append('\n');
            }
        }

        private static void Props(StringBuilder sb, JObj o, int ind, string skipKey)
        {
            foreach (var kv in o)
            {
                if (kv.Key == skipKey || kv.Value == null) continue;
                if (IsScalar(kv.Value)) { Pad(sb, ind).Append("- ").Append(kv.Key).Append(": ").Append(Fmt(kv.Value)).Append('\n'); continue; }
                if (IsEmpty(kv.Value)) continue;
                var l = kv.Value as List<object>;
                if (l != null && l.All(IsScalar)) { Pad(sb, ind).Append("- ").Append(kv.Key).Append(": ").Append(string.Join(", ", l.Select(Fmt))).Append('\n'); continue; }
                if (l != null && IsFlatRecords(l)) { Pad(sb, ind).Append("- ").Append(kv.Key).Append(":\n"); Table(sb, l, ind + 2); continue; }
                var child = kv.Value as JObj;
                if (child != null && child.All(p => p.Value == null || IsScalar(p.Value)))
                {
                    // small flat object -> one line: key: a=1, b=2
                    Pad(sb, ind).Append("- ").Append(kv.Key).Append(": ").Append(string.Join(", ", child.Where(p => p.Value != null).Select(p => p.Key + "=" + Fmt(p.Value)))).Append('\n');
                    continue;
                }
                Pad(sb, ind).Append("- ").Append(kv.Key).Append(":\n");
                Body(sb, kv.Value, ind + 2);
            }
        }

        private static void Table(StringBuilder sb, List<object> rows, int ind)
        {
            var cols = new List<string>();
            foreach (JObj r in rows) foreach (var kv in r) if (!cols.Contains(kv.Key)) cols.Add(kv.Key);
            cols = cols.Where(c => rows.Cast<JObj>().Any(r => Cell(r, c).Length > 0)).ToList();
            if (cols.Count == 0) return;
            Pad(sb, ind).Append("| ").Append(string.Join(" | ", cols)).Append(" |\n");
            Pad(sb, ind).Append("|").Append(string.Concat(cols.Select(c => "---|"))).Append('\n');
            foreach (JObj r in rows) Pad(sb, ind).Append("| ").Append(string.Join(" | ", cols.Select(c => Cell(r, c)))).Append(" |\n");
        }

        private static string Cell(JObj r, string col)
        {
            foreach (var kv in r)
            {
                if (kv.Key != col) continue;
                object v = kv.Value;
                if (v == null) return "";
                if (IsScalar(v)) return Fmt(v).Replace("|", "/");
                var l = v as List<object>;
                if (l != null) return string.Join("; ", l.Select(x => IsScalar(x) ? Fmt(x) : "…")).Replace("|", "/");
                var o = (JObj)v;
                return string.Join(", ", o.Where(p => p.Value != null).Select(p => p.Key + "=" + (IsScalar(p.Value) ? Fmt(p.Value) : "…"))).Replace("|", "/");
            }
            return "";
        }

        private static bool IsFlatRecords(List<object> l)
        {
            if (l.Count == 0) return false;
            foreach (object e in l)
            {
                var o = e as JObj;
                if (o == null) return false;
                foreach (var kv in o)
                {
                    if (kv.Value == null || IsScalar(kv.Value)) continue;
                    var inner = kv.Value as List<object>;
                    if (inner != null && inner.All(IsScalar)) continue;
                    var io = kv.Value as JObj;
                    if (io != null && io.All(p => p.Value == null || IsScalar(p.Value))) continue;
                    return false;
                }
            }
            return true;
        }

        private static string LabelOf(JObj o, int index, out string usedKey)
        {
            foreach (string k in LabelKeys)
                foreach (var kv in o)
                    if (kv.Key == k && kv.Value is string && ((string)kv.Value).Length > 0) { usedKey = k; return (string)kv.Value; }
            usedKey = null;
            return "#" + index;
        }

        private static bool IsScalar(object v) { return v == null || v is string || v is bool || v is double; }
        private static bool IsEmpty(object v)
        {
            var l = v as List<object>; if (l != null) return l.Count == 0;
            var o = v as JObj; if (o != null) return o.Count == 0 || o.All(p => p.Value == null);
            return false;
        }

        private static string Fmt(object v)
        {
            if (v == null) return "";
            if (v is bool) return (bool)v ? "yes" : "no";
            if (v is double) return ((double)v).ToString("R", CultureInfo.InvariantCulture);
            return ((string)v).Replace("\r", "").Replace("\n", " ");
        }

        private static StringBuilder Pad(StringBuilder sb, int n) { return sb.Append(' ', n); }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RimBridge.Core
{
    /// <summary>Minimal dependency-free JSON writer (net472 has no System.Text.Json).</summary>
    public sealed class JsonWriter
    {
        private readonly StringBuilder sb = new StringBuilder();
        private readonly Stack<bool> first = new Stack<bool>();
        private bool afterName;

        private void Sep()
        {
            if (afterName) { afterName = false; return; }
            if (first.Count > 0)
            {
                if (first.Peek()) { first.Pop(); first.Push(false); }
                else sb.Append(',');
            }
        }

        public JsonWriter BeginObject() { Sep(); sb.Append('{'); first.Push(true); return this; }
        public JsonWriter EndObject() { first.Pop(); sb.Append('}'); return this; }
        public JsonWriter BeginArray() { Sep(); sb.Append('['); first.Push(true); return this; }
        public JsonWriter EndArray() { first.Pop(); sb.Append(']'); return this; }

        public JsonWriter Name(string name)
        {
            Sep();
            WriteString(name);
            sb.Append(':');
            afterName = true;
            return this;
        }

        public JsonWriter Value(string v) { Sep(); if (v == null) sb.Append("null"); else WriteString(v); return this; }
        public JsonWriter Value(bool v) { Sep(); sb.Append(v ? "true" : "false"); return this; }
        public JsonWriter Value(int v) { Sep(); sb.Append(v.ToString(CultureInfo.InvariantCulture)); return this; }
        public JsonWriter Value(long v) { Sep(); sb.Append(v.ToString(CultureInfo.InvariantCulture)); return this; }
        public JsonWriter Value(double v)
        {
            Sep();
            if (double.IsNaN(v) || double.IsInfinity(v)) sb.Append("null");
            else sb.Append(v.ToString("R", CultureInfo.InvariantCulture));
            return this;
        }
        /// <summary>
        /// Appends one value built by <paramref name="build"/> in its own writer. If the builder throws, the half-written
        /// value is discarded, so one bad item can never leave the surrounding JSON invalid.
        /// </summary>
        public JsonWriter Item(Action<JsonWriter> build, Action<Exception> onError = null)
        {
            var sub = new JsonWriter();
            try { build(sub); }
            catch (Exception ex) { if (onError != null) onError(ex); return this; }
            return Raw(sub.ToString());
        }

        /// <summary>Embed an already-serialized JSON fragment.</summary>
        public JsonWriter Raw(string json) { Sep(); sb.Append(string.IsNullOrEmpty(json) ? "null" : json); return this; }

        /// <summary>Null strings are omitted entirely (smaller output).</summary>
        public JsonWriter Prop(string n, string v) { return v == null ? this : Name(n).Value(v); }
        public JsonWriter Prop(string n, bool v) { return Name(n).Value(v); }
        public JsonWriter Prop(string n, int v) { return Name(n).Value(v); }
        public JsonWriter Prop(string n, long v) { return Name(n).Value(v); }
        public JsonWriter Prop(string n, double v) { return double.IsNaN(v) || double.IsInfinity(v) ? this : Name(n).Value(v); }

        private void WriteString(string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        public override string ToString() { return sb.ToString(); }
    }
}

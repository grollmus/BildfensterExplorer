using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BildfensterExplorer.Core.Model;

namespace BildfensterExplorer.Core.Output
{
    /// <summary>
    /// Schreibt das Rohmodell als JSON (camelCase, Enums als Text).
    /// Bewusst ohne Serializer-Bibliothek, damit das Add-In keine zusätzlichen Assemblies braucht.
    /// Das Format ist mit System.Text.Json (camelCase, JsonStringEnumConverter) wieder einlesbar.
    /// </summary>
    public static class JsonExport
    {
        public static string Write(HmiDeviceModel model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            var w = new JsonWriter();
            w.BeginObject();
            w.Property("schemaVersion", model.SchemaVersion);
            w.Property("deviceName", model.DeviceName);
            w.Property("source", model.Source);
            w.Property("startScreen", model.StartScreen);
            w.BeginArrayProperty("screens");
            foreach (var s in model.Screens ?? new List<ScreenModel>())
            {
                if (s == null) continue;
                w.BeginObject();
                w.Property("name", s.Name);
                w.Property("groupPath", s.GroupPath);
                w.BeginArrayProperty("items");
                foreach (var i in s.Items ?? new List<ScreenItemModel>())
                {
                    if (i == null) continue;
                    w.BeginObject(compact: true);
                    w.Property("name", i.Name);
                    w.Property("kind", i.Kind.ToString());
                    w.Property("typeName", i.TypeName);
                    if (i.Kind == ScreenItemKind.ScreenWindow)
                    {
                        w.Property("screenName", i.ScreenName);
                        w.Property("screenDynamic", i.ScreenDynamic);
                        if (i.ScreenDynamic) w.Property("dynamizationType", i.DynamizationType);
                    }
                    if (i.Kind == ScreenItemKind.FaceplateContainer) w.Property("containedType", i.ContainedType);
                    w.EndObject();
                }
                w.EndArray();
                if (s.Calls != null && s.Calls.Count > 0)
                {
                    w.BeginArrayProperty("calls");
                    foreach (var c in s.Calls)
                    {
                        if (c == null) continue;
                        w.BeginObject(compact: true);
                        w.Property("source", c.Source);
                        w.Property("event", c.Event);
                        w.Property("function", c.Function);
                        w.Property("screen", c.Screen);
                        w.Property("window", c.Window);
                        if (c.WindowComputed) w.Property("windowComputed", true);
                        w.Property("code", c.Code);
                        w.EndObject();
                    }
                    w.EndArray();
                }
                w.EndObject();
            }
            w.EndArray();
            if (model.ReadIssues != null && model.ReadIssues.Count > 0)
            {
                w.BeginArrayProperty("readIssues");
                foreach (var issue in model.ReadIssues) w.Value(issue);
                w.EndArray();
            }
            w.EndObject();
            return w.ToString();
        }
    }

    /// <summary>Minimaler JSON-Schreiber mit Einrückung; Objekte können einzeilig ("compact") geschrieben werden.</summary>
    internal sealed class JsonWriter
    {
        private readonly StringBuilder _sb = new StringBuilder();
        private readonly Stack<Frame> _stack = new Stack<Frame>();

        private sealed class Frame
        {
            public bool IsArray;
            public bool Compact;
            public int Count;
        }

        public void BeginObject(bool compact = false) => Open('{', false, compact);

        public void EndObject() => Close('}');

        public void BeginArrayProperty(string name)
        {
            Name(name);
            _sb.Append('[');
            _stack.Push(new Frame { IsArray = true, Compact = IsCompact });
        }

        public void EndArray() => Close(']');

        public void Property(string name, string value)
        {
            Name(name);
            _sb.Append(value == null ? "null" : Quote(value));
        }

        public void Property(string name, bool value)
        {
            Name(name);
            _sb.Append(value ? "true" : "false");
        }

        public void Property(string name, int value)
        {
            Name(name);
            _sb.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        public void Value(string value)
        {
            BeforeValue();
            _sb.Append(value == null ? "null" : Quote(value));
        }

        public override string ToString() => _sb.ToString();

        /// <summary>
        /// JSON-String in Anführungszeichen. &lt;, &gt; und &amp; werden als \u-Escape geschrieben,
        /// damit der Text auch gefahrlos in einem HTML-&lt;script&gt;-Block stehen kann.
        /// </summary>
        public static string Quote(string s)
        {
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '<': sb.Append("\\u003c"); break;
                    case '>': sb.Append("\\u003e"); break;
                    case '&': sb.Append("\\u0026"); break;
                    case '\u2028': sb.Append("\\u2028"); break;
                    case '\u2029': sb.Append("\\u2029"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private bool IsCompact => _stack.Count > 0 && _stack.Peek().Compact;

        private void Open(char c, bool isArray, bool compact)
        {
            BeforeValue();
            _sb.Append(c);
            _stack.Push(new Frame { IsArray = isArray, Compact = compact || IsCompact });
        }

        private void Close(char c)
        {
            var f = _stack.Pop();
            if (f.Count > 0 && !f.Compact) NewLine();
            _sb.Append(c);
        }

        private void Name(string name)
        {
            BeforeValue();
            _sb.Append(Quote(name)).Append(": ");
        }

        private void BeforeValue()
        {
            if (_stack.Count == 0) return;
            var f = _stack.Peek();
            if (f.Count > 0) _sb.Append(f.Compact ? ", " : ",");
            if (!f.Compact) NewLine();
            f.Count++;
        }

        private void NewLine()
        {
            _sb.Append('\n').Append(' ', 2 * _stack.Count);
        }
    }
}

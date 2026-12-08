using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using BildfensterExplorer.Core.Model;

namespace BildfensterExplorer.Core.Scripts
{
    /// <summary>
    /// Findet Bildwechsel-Systemfunktionen in Unified-JavaScript (Ereignisskripte liefern auch für Funktionslisten
    /// immer JavaScript, z. B. <c>HMIRuntime.UI.SysFct.ChangeScreen("Bild", ".")</c>).
    /// Kommentare werden ignoriert; Argumente werden nur als Literal ausgewertet, sonst als "berechnet" markiert.
    /// </summary>
    public static class ScreenCallParser
    {
        public const string ChangeScreen = "ChangeScreen";
        public const string ChangeScreenByNumber = "ChangeScreenByNumber";
        public const string OpenScreenInPopup = "OpenScreenInPopup";

        private const int MaxCodeLength = 200;

        private static readonly Regex CallStart = new Regex(
            @"\bSysFct\s*\.\s*(ChangeScreenByNumber|ChangeScreen|OpenScreenInPopup)\s*\(",
            RegexOptions.CultureInvariant);

        /// <summary>Alle Bildwechsel-Aufrufe im Skript, in Quelltext-Reihenfolge.</summary>
        public static List<ScreenCallModel> Parse(string scriptCode, string source = null, string eventName = null)
        {
            var result = new List<ScreenCallModel>();
            if (string.IsNullOrWhiteSpace(scriptCode)) return result;

            var code = StripComments(scriptCode);
            foreach (Match m in CallStart.Matches(code))
            {
                var open = m.Index + m.Length - 1;
                var args = SplitArguments(code, open, out var close);
                if (args == null) continue;

                var fn = m.Groups[1].Value;
                var call = new ScreenCallModel
                {
                    Source = string.IsNullOrEmpty(source) ? null : source,
                    Event = string.IsNullOrEmpty(eventName) ? null : eventName,
                    Function = fn,
                    Code = Shorten(Regex.Replace(code.Substring(m.Index, close - m.Index + 1), @"\s+", " ")),
                };

                // ChangeScreen(screenName, screenWindowPath) / ChangeScreenByNumber(screenNumber, screenWindowPath)
                // OpenScreenInPopup(popupWindowName, screenName, …)   // VERIFY: Argumentreihenfolge in TIA V21 prüfen
                string screenArg, windowArg;
                if (fn == OpenScreenInPopup)
                {
                    windowArg = Arg(args, 0);
                    screenArg = Arg(args, 1);
                }
                else
                {
                    screenArg = fn == ChangeScreenByNumber ? null : Arg(args, 0);
                    windowArg = Arg(args, 1);
                }

                call.Screen = fn == ChangeScreenByNumber ? null : Literal(screenArg, out var s) ? s : null;
                if (IsAbsent(windowArg)) call.Window = null;
                else if (Literal(windowArg, out var w)) call.Window = w;
                else call.WindowComputed = true;

                result.Add(call);
            }
            return result;
        }

        private static string Arg(List<string> args, int i) => i < args.Count ? args[i] : null;

        private static bool IsAbsent(string arg)
        {
            if (arg == null) return true;
            var t = arg.Trim();
            return t.Length == 0 || t == "null" || t == "undefined";
        }

        /// <summary>Ist das Argument genau ein String-Literal ('…', "…" oder `…` ohne ${})?</summary>
        internal static bool Literal(string arg, out string value)
        {
            value = null;
            if (arg == null) return false;
            var t = arg.Trim();
            if (t.Length < 2) return false;
            var q = t[0];
            if ((q != '"' && q != '\'' && q != '`') || t[t.Length - 1] != q) return false;

            var sb = new StringBuilder();
            for (var i = 1; i < t.Length - 1; i++)
            {
                var c = t[i];
                if (c == q) return false; // mehrere Literale, z. B. "a" + "b"
                if (q == '`' && c == '$' && i + 1 < t.Length - 1 && t[i + 1] == '{') return false;
                if (c == '\\' && i + 1 < t.Length - 1)
                {
                    var n = t[++i];
                    switch (n)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        default: sb.Append(n); break;
                    }
                    continue;
                }
                sb.Append(c);
            }
            value = sb.ToString();
            return true;
        }

        /// <summary>Teilt die Argumentliste ab der öffnenden Klammer; null, wenn die Klammer nicht geschlossen wird.</summary>
        private static List<string> SplitArguments(string code, int open, out int close)
        {
            var args = new List<string>();
            var depth = 0;
            var start = open + 1;
            close = -1;
            for (var i = open; i < code.Length; i++)
            {
                var c = code[i];
                if (c == '"' || c == '\'' || c == '`')
                {
                    i = SkipString(code, i);
                    continue;
                }
                if (c == '(' || c == '[' || c == '{') depth++;
                else if (c == ')' || c == ']' || c == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        var last = code.Substring(start, i - start);
                        if (args.Count > 0 || last.Trim().Length > 0) args.Add(last);
                        close = i;
                        return args;
                    }
                }
                else if (c == ',' && depth == 1)
                {
                    args.Add(code.Substring(start, i - start));
                    start = i + 1;
                }
            }
            return null;
        }

        /// <summary>Index des schließenden Anführungszeichens (oder Ende des Codes).</summary>
        private static int SkipString(string code, int i)
        {
            var q = code[i];
            for (i++; i < code.Length; i++)
            {
                if (code[i] == '\\') { i++; continue; }
                if (code[i] == q) return i;
                if (code[i] == '\n' && q != '`') return i;
            }
            return code.Length - 1;
        }

        /// <summary>Entfernt // und /* */ Kommentare, Strings bleiben erhalten (Länge ändert sich).</summary>
        internal static string StripComments(string code)
        {
            var sb = new StringBuilder(code.Length);
            for (var i = 0; i < code.Length; i++)
            {
                var c = code[i];
                if (c == '"' || c == '\'' || c == '`')
                {
                    var end = SkipString(code, i);
                    sb.Append(code, i, end - i + 1);
                    i = end;
                }
                else if (c == '/' && i + 1 < code.Length && code[i + 1] == '/')
                {
                    while (i < code.Length && code[i] != '\n') i++;
                    sb.Append('\n');
                }
                else if (c == '/' && i + 1 < code.Length && code[i + 1] == '*')
                {
                    var end = code.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = end < 0 ? code.Length : end + 1;
                    sb.Append(' ');
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static string Shorten(string s) => s.Length <= MaxCodeLength ? s : s.Substring(0, MaxCodeLength - 1) + "…";
    }
}

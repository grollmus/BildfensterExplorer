using System;
using System.Text;
using BildfensterExplorer.Core.Tree;

namespace BildfensterExplorer.Core.Paths
{
    /// <summary>Beispielaufrufe der Unified-Systemfunktionen (JavaScript) zu einem Knoten.</summary>
    public static class ScriptSnippets
    {
        /// <summary>
        /// Bildfenster: <c>ChangeScreen("&lt;projektiertes Bild&gt;", "&lt;Pfad&gt;")</c>;
        /// Bild-Instanz: <c>ChangeScreen("&lt;Bild&gt;", "&lt;Pfad des Bildfensters&gt;")</c>;
        /// Objekt/Faceplate: <c>SetPropertyValue("&lt;Pfad&gt;", "Visible", true)</c>.
        /// </summary>
        public static string ForNode(TreeNode node, string path = null)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            path = path ?? UnifiedPath.Absolute(node);
            switch (node.Kind)
            {
                case NodeKind.ScreenWindow:
                    return ChangeScreen(string.IsNullOrWhiteSpace(node.ScreenName) ? "Bildname" : node.ScreenName, path);
                case NodeKind.Screen:
                    return ChangeScreen(node.Name, path);
                default:
                    return SetPropertyValue(path, "Visible", "true");
            }
        }

        public static string ChangeScreen(string screenName, string windowPath) =>
            "HMIRuntime.UI.SysFct.ChangeScreen(" + JsString(screenName) + ", " + JsString(windowPath) + ");";

        /// <param name="valueLiteral">JavaScript-Literal, wird unverändert eingesetzt (z. B. <c>true</c>, <c>42</c>, <c>"Text"</c>).</param>
        public static string SetPropertyValue(string objectPath, string property, string valueLiteral) =>
            "HMIRuntime.UI.SysFct.SetPropertyValue(" + JsString(objectPath) + ", " + JsString(property) + ", " + valueLiteral + ");";

        /// <summary>JavaScript-String in doppelten Anführungszeichen.</summary>
        public static string JsString(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (var c in s ?? string.Empty)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}

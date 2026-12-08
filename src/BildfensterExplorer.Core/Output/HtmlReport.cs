using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using BildfensterExplorer.Core.Model;
using BildfensterExplorer.Core.Paths;
using BildfensterExplorer.Core.Tree;

namespace BildfensterExplorer.Core.Output
{
    /// <summary>
    /// Erzeugt den HTML-Bericht: eine einzelne Datei ohne externe Ressourcen.
    /// Bilder = Kästen, Bildfenster = Beschriftung auf der Verbindung, Objekte = Blätter.
    /// </summary>
    public static class HtmlReport
    {
        /// <summary>
        /// Obergrenze für die Summe aller vorberechneten Knoten über alle Wurzelbilder. Darüber werden weitere
        /// Wurzelbilder nicht mehr vorberechnet (im Auswahlfeld deaktiviert), damit der Bericht im Browser bedienbar bleibt.
        /// </summary>
        public const int DefaultMaxTotalNodes = 50_000;

        /// <summary>Bericht; vorausgewählt ist die Wurzel der übergebenen Struktur.</summary>
        public static string Render(ScreenStructure structure, DateTime generatedAt)
        {
            if (structure == null) throw new ArgumentNullException(nameof(structure));
            return Render(structure.Model, generatedAt, structure.RootScreenName, structure.MaxWindowDepth);
        }

        /// <summary>
        /// Bericht mit umschaltbarem Wurzelbild: Für das Startbild und jedes weitere Bild wird ein eigener Baum
        /// vorberechnet. <paramref name="selectedRoot"/> = vorausgewähltes Bild (null = Startbild).
        /// </summary>
        public static string Render(HmiDeviceModel model, DateTime generatedAt, string selectedRoot = null,
            int maxWindowDepth = StructureBuilder.DefaultMaxWindowDepth, int maxTotalNodes = DefaultMaxTotalNodes)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            var device = string.IsNullOrWhiteSpace(model.DeviceName) ? "WinCC-Unified-Gerät" : model.DeviceName;
            var views = BuildViews(model, selectedRoot, maxWindowDepth, maxTotalNodes, out var selected);
            var total = views.Where(v => v.Structure != null).Sum(v => v.Structure.Nodes.Count);

            var sb = new StringBuilder(16 * 1024 + total * 450);
            sb.Append("<!DOCTYPE html>\n<html lang=\"de\">\n<head>\n<meta charset=\"utf-8\">\n");
            sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
            sb.Append("<title>Bildstruktur – ").Append(E(device)).Append("</title>\n");
            sb.Append("<style>\n").Append(Css).Append("</style>\n</head>\n<body>\n");

            // Kopf
            sb.Append("<header>\n<h1>Bildstruktur <span class=\"dev\">").Append(E(device)).Append("</span></h1>\n");
            sb.Append("<div class=\"meta\">");
            sb.Append("Startbild: <b>").Append(E(string.IsNullOrWhiteSpace(model.StartScreen) ? "–" : model.StartScreen)).Append("</b>");
            sb.Append(" · Bilder: ").Append(Count(model.Screens?.Count ?? 0));
            if (!string.IsNullOrWhiteSpace(model.Source)) sb.Append(" · Quelle: ").Append(E(model.Source));
            sb.Append(" · erstellt ").Append(E(generatedAt.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)));
            sb.Append("</div>\n</header>\n");

            // Werkzeugleiste + Detailbereich
            sb.Append("<div class=\"bar\">\n");
            RenderRootSelect(sb, model, views, selected);
            sb.Append("<input id=\"q\" type=\"search\" placeholder=\"Suchen (Enter = nächster Treffer)\" autocomplete=\"off\"> <span id=\"qc\"></span>\n");
            sb.Append("<label><input id=\"showObj\" type=\"checkbox\" checked> Objekte anzeigen</label>\n");
            sb.Append("<span class=\"legend\"><span class=\"lg screen\">Bild</span><span class=\"lg win\">Bildfenster</span>")
              .Append("<span class=\"lg obj\">Objekt</span><span class=\"lg fp\">Faceplate</span><span class=\"lg win dyn\">dynamisch</span><span class=\"lg alt\">per ChangeScreen</span></span>\n");
            sb.Append("</div>\n");
            sb.Append("<div id=\"details\" class=\"details\"><span class=\"hint\">Knoten anklicken: Pfade, Skriptbeispiel und relativer Pfad. ")
              .Append("„Als Bezug“ legt fest, von wo aus relative Pfade berechnet werden (Ort des Skripts).</span></div>\n");

            // Ausgewählte Wurzel direkt, alle anderen als <template> (vom Browser nicht gerendert)
            var index = RootIndex(views);
            for (var i = 0; i < views.Count; i++)
            {
                var v = views[i];
                if (v.Structure == null) continue;
                if (i == selected) sb.Append("<div id=\"view\" data-view=\"").Append(i).Append("\">\n");
                else sb.Append("<template id=\"t").Append(i).Append("\">\n");
                RenderView(sb, v.Structure, index);
                sb.Append(i == selected ? "</div>\n" : "</template>\n");
            }

            sb.Append("<div id=\"toast\" role=\"status\"></div>\n");

            // Knotendaten je Wurzel für das Skript
            for (var i = 0; i < views.Count; i++)
            {
                if (views[i].Structure == null) continue;
                sb.Append("<script type=\"application/json\" id=\"d").Append(i).Append("\">")
                  .Append(NodeData(views[i].Structure)).Append("</script>\n");
            }
            sb.Append("<script>\n").Append(Script).Append("</script>\n</body>\n</html>\n");
            return sb.ToString();
        }

        /// <summary>Ein Eintrag im Auswahlfeld „Wurzelbild“; <see cref="Structure"/> = null, wenn nicht vorberechnet.</summary>
        internal sealed class View
        {
            public string Name;
            public ScreenModel Screen;
            public bool IsStart;
            /// <summary>Wird per ChangeScreen ins oberste Bildfenster geladen (ab dem Startbild erreichbar).</summary>
            public bool IsNavTarget;
            public ScreenStructure Structure;
        }

        internal static List<View> BuildViews(HmiDeviceModel model, string selectedRoot, int maxWindowDepth, int maxTotalNodes, out int selected)
        {
            var screens = (model.Screens ?? new List<ScreenModel>()).Where(s => s != null && !string.IsNullOrWhiteSpace(s.Name)).ToList();
            ScreenModel Lookup(string name) =>
                screens.FirstOrDefault(s => string.Equals(s.Name.Trim(), name?.Trim(), StringComparison.OrdinalIgnoreCase));

            // Startbild immer zuerst (auch wenn es fehlt – dann mit Hinweis statt Baum)
            var start = StructureBuilder.Build(model, maxWindowDepth);
            var views = new List<View> { new View { Name = start.RootScreenName, Screen = Lookup(model.StartScreen), IsStart = true, Structure = start } };
            var total = start.Nodes.Count;

            var wanted = string.IsNullOrWhiteSpace(selectedRoot) ? null : selectedRoot.Trim();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(model.StartScreen)) seen.Add(model.StartScreen.Trim());

            View Add(string name, bool navTarget)
            {
                var v = new View { Name = name, Screen = Lookup(name), IsNavTarget = navTarget };
                var isWanted = string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase);
                if (total < maxTotalNodes || isWanted)
                {
                    v.Structure = StructureBuilder.BuildFrom(model, name, maxWindowDepth);
                    total += v.Structure.Nodes.Count;
                }
                views.Add(v);
                return v;
            }

            // Zuerst Bilder, die per ChangeScreen ins oberste Bildfenster geladen werden (transitiv ab dem Startbild)
            var queue = new Queue<ScreenStructure>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                foreach (var t in queue.Dequeue().TopLevelTargets)
                {
                    if (!seen.Add(t.ScreenName)) continue;
                    var v = Add(t.ScreenName, true);
                    if (v.Structure != null) queue.Enqueue(v.Structure);
                }
            }

            foreach (var name in StructureBuilder.RootCandidates(model))
            {
                if (seen.Add(name)) Add(name, false);
            }

            selected = 0;
            if (wanted != null)
            {
                var i = views.FindIndex(v => v.Structure != null && string.Equals(v.Name, wanted, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) selected = i;
            }
            return views;
        }

        private static Dictionary<string, int> RootIndex(List<View> views)
        {
            var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < views.Count; i++)
            {
                if (views[i].Structure != null && !string.IsNullOrWhiteSpace(views[i].Name) && !d.ContainsKey(views[i].Name))
                    d.Add(views[i].Name, i);
            }
            return d;
        }

        private static void RenderRootSelect(StringBuilder sb, HmiDeviceModel model, List<View> views, int selected)
        {
            sb.Append("<label>Wurzelbild <select id=\"root\">");
            void Option(int i)
            {
                var v = views[i];
                var label = string.IsNullOrWhiteSpace(v.Name) ? "– kein Startbild –" : v.Name;
                if (v.Screen != null && !string.IsNullOrWhiteSpace(v.Screen.GroupPath)) label += "  (" + v.Screen.GroupPath + ")";
                if (v.IsStart) label += "  – Startbild";
                if (v.Structure == null) label += "  – nicht vorberechnet (Bericht zu groß)";
                sb.Append("<option value=\"").Append(i).Append("\" data-name=\"").Append(E(v.Name)).Append('"');
                if (i == selected) sb.Append(" selected");
                if (v.Structure == null) sb.Append(" disabled");
                sb.Append('>').Append(E(label)).Append("</option>");
            }

            Option(0);
            var nav = Enumerable.Range(1, views.Count - 1).Where(i => views[i].IsNavTarget).ToList();
            var layout = Enumerable.Range(1, views.Count - 1).Where(i => !views[i].IsNavTarget && StructureBuilder.HasWindows(views[i].Screen)).ToList();
            var rest = Enumerable.Range(1, views.Count - 1).Where(i => !views[i].IsNavTarget && !StructureBuilder.HasWindows(views[i].Screen)).ToList();
            if (nav.Count > 0)
            {
                sb.Append("<optgroup label=\"Per ChangeScreen ins oberste Bildfenster\">");
                nav.ForEach(Option);
                sb.Append("</optgroup>");
            }
            if (layout.Count > 0)
            {
                sb.Append("<optgroup label=\"Bilder mit Bildfenstern\">");
                layout.ForEach(Option);
                sb.Append("</optgroup>");
            }
            if (rest.Count > 0)
            {
                sb.Append("<optgroup label=\"Weitere Bilder\">");
                rest.ForEach(Option);
                sb.Append("</optgroup>");
            }
            sb.Append("</select></label>\n");
        }

        private static void RenderView(StringBuilder sb, ScreenStructure structure, Dictionary<string, int> rootIndex)
        {
            var nodes = structure.Nodes;
            var model = structure.Model;

            sb.Append("<div class=\"stats\">Wurzel: <b>").Append(E(string.IsNullOrWhiteSpace(structure.RootScreenName) ? "–" : structure.RootScreenName)).Append("</b>");
            sb.Append(" · Bild-Instanzen: ").Append(Count(nodes.Count(n => n.Kind == NodeKind.Screen)));
            var viaCs = nodes.Count(n => n.Kind == NodeKind.Screen && n.ViaChangeScreen);
            if (viaCs > 0) sb.Append(" (davon per ChangeScreen: ").Append(Count(viaCs)).Append(')');
            sb.Append(" · Bildfenster: ").Append(Count(nodes.Count(n => n.Kind == NodeKind.ScreenWindow)));
            sb.Append(" · Objekte: ").Append(Count(nodes.Count(n => n.Kind == NodeKind.Object || n.Kind == NodeKind.Faceplate)));
            sb.Append("</div>\n");
            if (!structure.IsStartScreenRoot && structure.Root != null)
            {
                sb.Append("<p class=\"rootnote\">„").Append(E(structure.Root.Name)).Append("“ ist nicht das Startbild");
                if (!string.IsNullOrWhiteSpace(model.StartScreen)) sb.Append(" („").Append(E(model.StartScreen)).Append("“)");
                sb.Append(". Die Pfade gelten, solange „").Append(E(structure.Root.Name))
                  .Append("“ im obersten Bildfenster (<code>~/</code>) angezeigt wird.</p>\n");
            }
            if (structure.TopLevelTargets.Count > 0)
            {
                sb.Append("<div class=\"nav\"><b>Bildwechsel ins oberste Bildfenster</b> (Klick zeigt das Bild als Wurzel):<ul>");
                foreach (var t in structure.TopLevelTargets) RenderTarget(sb, t, rootIndex, null);
                sb.Append("</ul></div>\n");
            }

            // Baum
            sb.Append("<main class=\"tree\">\n");
            if (structure.Root == null)
                sb.Append("<p class=\"empty\">Kein Baum: ").Append(structure.IsStartScreenRoot ? "Startbild" : "Wurzelbild")
                  .Append(" fehlt oder existiert nicht (siehe Hinweise). Oben unter „Wurzelbild“ ein anderes Bild wählen.</p>\n");
            else
                RenderBranch(sb, structure.Root, 0);
            sb.Append("</main>\n");

            // Hinweise
            var warnings = structure.Findings.Where(f => !f.IsInfo).ToList();
            var infos = structure.Findings.Where(f => f.IsInfo && f.Kind != FindingKind.UnreachableScreen).ToList();
            sb.Append("<section class=\"findings\">\n<h2>Hinweise</h2>\n");
            if (warnings.Count == 0 && infos.Count == 0) sb.Append("<p>Keine Auffälligkeiten.</p>\n");
            RenderFindings(sb, warnings, "warn");
            RenderFindings(sb, infos, "info");
            sb.Append("</section>\n");

            if (structure.Popups.Count > 0)
            {
                sb.Append("<section class=\"findings\">\n<h2>Popups (").Append(Count(structure.Popups.Count)).Append(")</h2>\n")
                  .Append("<p class=\"hint\">Per <code>OpenScreenInPopup</code> bzw. Pfad <code>/Name</code> geöffnete Bilder. ")
                  .Append("Objekte darin werden über <code>/Popupname/Objekt</code> adressiert.</p>\n<ul>");
                foreach (var t in structure.Popups) RenderTarget(sb, t, rootIndex, t.Popup);
                sb.Append("</ul>\n</section>\n");
            }

            if (structure.UnreachableScreens.Count > 0)
            {
                sb.Append("<section class=\"findings\">\n<h2>Nicht erreichbare Bilder (")
                  .Append(Count(structure.UnreachableScreens.Count)).Append(")</h2>\n")
                  .Append("<p class=\"hint\">Diese Bilder werden ausgehend von „").Append(E(structure.RootScreenName ?? "–"))
                  .Append("“ weder in einem Bildfenster angezeigt noch per Bildwechsel aus einem Ereignisskript geladen – ")
                  .Append("z. B. Bildwechsel aus Skriptfunktionen, berechnete Bildnamen oder ungenutzte Bilder. ")
                  .Append("Klick auf ein Bild macht es zur Wurzel.</p>\n<ul class=\"unreach\">");
                foreach (var s in structure.UnreachableScreens)
                {
                    sb.Append("<li>");
                    var link = rootIndex.TryGetValue(s.Name?.Trim() ?? "", out var vi);
                    if (link) sb.Append("<a href=\"#\" data-root=\"").Append(vi).Append("\">");
                    sb.Append(E(s.Name));
                    if (link) sb.Append("</a>");
                    if (!string.IsNullOrWhiteSpace(s.GroupPath)) sb.Append(" <span class=\"grp\">(").Append(E(s.GroupPath)).Append(")</span>");
                    sb.Append("</li>");
                }
                sb.Append("</ul>\n</section>\n");
            }
        }

        /// <summary>
        /// Knotendaten als JSON-Array, Index = Id. Felder:
        /// n Name, k Art (s/w/o/f), abs absoluter Pfad, js Skriptbeispiel,
        /// ctx Bildfenster-Ids des Skriptkontexts, tgt Knoten-Ids der Zielkette (siehe <see cref="UnifiedPath"/>).
        /// </summary>
        internal static string NodeData(ScreenStructure structure)
        {
            var sb = new StringBuilder();
            sb.Append('[');
            for (var i = 0; i < structure.Nodes.Count; i++)
            {
                var n = structure.Nodes[i];
                if (i > 0) sb.Append(',');
                sb.Append("\n{\"n\":").Append(JsonWriter.Quote(n.Name));
                sb.Append(",\"k\":\"").Append(KindCode(n.Kind)).Append('"');
                sb.Append(",\"abs\":").Append(JsonWriter.Quote(UnifiedPath.Absolute(n)));
                sb.Append(",\"js\":").Append(JsonWriter.Quote(ScriptSnippets.ForNode(n)));
                sb.Append(",\"info\":").Append(JsonWriter.Quote(Info(n)));
                sb.Append(",\"ctx\":[").Append(string.Join(",", UnifiedPath.ContextWindows(n).Select(x => x.Id))).Append(']');
                sb.Append(",\"tgt\":[").Append(string.Join(",", UnifiedPath.TargetChain(n).Select(x => x.Id))).Append(']');
                sb.Append('}');
            }
            sb.Append("\n]");
            return sb.ToString();
        }

        private static void RenderBranch(StringBuilder sb, TreeNode screen, int indent)
        {
            var pad = new string(' ', indent);
            sb.Append(pad).Append("<div class=\"branch\">");
            sb.Append("<div class=\"node screen").Append(screen.ViaChangeScreen ? " alt" : "").Append("\" data-id=\"").Append(screen.Id).Append("\" title=\"")
              .Append(E(Info(screen))).Append("\"><span class=\"nm\">").Append(E(screen.Name)).Append("</span>")
              .Append(CopyButton(screen)).Append("</div>");

            var children = screen.Children;
            if (children.Count > 0)
            {
                sb.Append('\n').Append(pad).Append(" <div class=\"children\">\n");
                for (var i = 0; i < children.Count; i++)
                {
                    var c = children[i];
                    var cls = "child" + (c.Kind == NodeKind.ScreenWindow ? " cw" : " co") +
                              (i == 0 ? " f" : "") + (i == children.Count - 1 ? " l" : "");
                    sb.Append(pad).Append("  <div class=\"").Append(cls).Append("\">");
                    if (c.Kind == NodeKind.ScreenWindow) RenderWindow(sb, c, indent + 4);
                    else RenderLeaf(sb, c);
                    sb.Append("</div>\n");
                }
                sb.Append(pad).Append(" </div>\n").Append(pad);
            }
            sb.Append("</div>");
        }

        private static void RenderWindow(StringBuilder sb, TreeNode win, int indent)
        {
            var cls = "node win st-" + win.Status.ToString().ToLowerInvariant() + (win.IsDynamic ? " dyn" : "");
            sb.Append("<div class=\"edge\"><div class=\"").Append(cls).Append("\" data-id=\"").Append(win.Id)
              .Append("\" title=\"").Append(E(Info(win))).Append("\"><span class=\"nm\">").Append(E(win.Name)).Append("</span>");
            if (win.IsDynamic) sb.Append("<span class=\"badge\">dynamisch</span>");
            sb.Append(CopyButton(win)).Append("</div></div>");

            var shown = win.DisplayedScreen;
            var alternatives = win.AlternativeScreens.ToList();
            if (alternatives.Count == 0)
            {
                if (shown != null)
                {
                    sb.Append('\n');
                    RenderBranch(sb, shown, indent);
                }
                else RenderGhost(sb, win);
                return;
            }

            // Projektiertes Bild und per ChangeScreen geladene Bilder untereinander
            var pad = new string(' ', indent);
            sb.Append('\n').Append(pad).Append("<div class=\"alts\">\n");
            sb.Append(pad).Append(" <div class=\"ai\">");
            if (shown != null) RenderBranch(sb, shown, indent + 2);
            else RenderGhost(sb, win);
            sb.Append("</div>\n");
            foreach (var a in alternatives)
            {
                sb.Append(pad).Append(" <div class=\"ai alt\"><span class=\"via\" title=\"").Append(E(Origins(a)))
                  .Append("\">↪ ChangeScreen</span>");
                RenderBranch(sb, a, indent + 2);
                sb.Append("</div>\n");
            }
            sb.Append(pad).Append("</div>");
        }

        private static void RenderTarget(StringBuilder sb, NavigationTarget t, Dictionary<string, int> rootIndex, string popup)
        {
            sb.Append("<li>");
            if (popup != null) sb.Append("<code>/").Append(E(popup)).Append("</code> ← ");
            var link = rootIndex.TryGetValue(t.ScreenName ?? "", out var vi);
            if (link) sb.Append("<a href=\"#\" data-root=\"").Append(vi).Append("\">");
            sb.Append(E(t.ScreenName));
            if (link) sb.Append("</a>");
            if (t.Origins.Count > 0) sb.Append(" <span class=\"grp\">aus ").Append(E(string.Join("; ", t.Origins))).Append("</span>");
            sb.Append("</li>");
        }

        private static string Origins(TreeNode screen) =>
            screen.Origins.Count == 0 ? "" : "per ChangeScreen aus: " + string.Join("; ", screen.Origins);

        private static void RenderGhost(StringBuilder sb, TreeNode win)
        {
            // Platzhalter, wenn kein Bild aufgelöst wurde
            switch (win.Status)
            {
                case WindowStatus.Cycle:
                    sb.Append("<div class=\"ghost cycle\" title=\"Zyklus – Bild wird bereits übergeordnet angezeigt\">↻ ")
                      .Append(E(win.ScreenName)).Append("</div>");
                    break;
                case WindowStatus.ScreenNotFound:
                    sb.Append("<div class=\"ghost missing\" title=\"Bild existiert nicht\">").Append(E(win.ScreenName)).Append(" ?</div>");
                    break;
                case WindowStatus.DepthLimit:
                    sb.Append("<div class=\"ghost missing\" title=\"Mehr als die zulässigen kaskadierten Bildfenster\">")
                      .Append(E(win.ScreenName)).Append(" (Tiefe!)</div>");
                    break;
                default:
                    sb.Append("<div class=\"ghost\">").Append(win.IsDynamic ? "dynamisch" : "leer").Append("</div>");
                    break;
            }
        }

        private static void RenderLeaf(StringBuilder sb, TreeNode n)
        {
            var fp = n.Kind == NodeKind.Faceplate;
            sb.Append("<div class=\"node ").Append(fp ? "fp" : "obj").Append("\" data-id=\"").Append(n.Id)
              .Append("\" title=\"").Append(E(Info(n))).Append("\"><span class=\"nm\">").Append(E(n.Name)).Append("</span>");
            if (fp && !string.IsNullOrWhiteSpace(n.ContainedType))
                sb.Append("<span class=\"ty\">").Append(E(n.ContainedType)).Append("</span>");
            sb.Append(CopyButton(n)).Append("</div>");
        }

        private static string CopyButton(TreeNode n) =>
            "<button class=\"cp\" type=\"button\" data-copy=\"" + E(UnifiedPath.Absolute(n)) + "\" title=\"Pfad kopieren: " +
            E(UnifiedPath.Absolute(n)) + "\" aria-label=\"Pfad kopieren\">⧉</button>";

        private static void RenderFindings(StringBuilder sb, List<Finding> list, string cls)
        {
            if (list.Count == 0) return;
            sb.Append("<ul class=\"").Append(cls).Append("\">\n");
            foreach (var f in list)
            {
                sb.Append("<li>");
                if (f.Node != null) sb.Append("<a href=\"#\" data-goto=\"").Append(f.Node.Id).Append("\">");
                sb.Append(E(f.Message));
                if (f.Node != null) sb.Append("</a>");
                sb.Append("</li>\n");
            }
            sb.Append("</ul>\n");
        }

        private static string ScreenTitle(TreeNode s)
        {
            var t = "Bild " + s.Name;
            if (!string.IsNullOrWhiteSpace(s.GroupPath)) t += " (Gruppe " + s.GroupPath + ")";
            return t;
        }

        internal static string Info(TreeNode n)
        {
            switch (n.Kind)
            {
                case NodeKind.Screen:
                    return n.ViaChangeScreen ? ScreenTitle(n) + " – " + Origins(n) : ScreenTitle(n);
                case NodeKind.ScreenWindow:
                    var s = "Bildfenster, Bild: " + (string.IsNullOrWhiteSpace(n.ScreenName) ? "–" : n.ScreenName);
                    if (n.IsDynamic)
                        s += " (dynamisiert" + (string.IsNullOrWhiteSpace(n.DynamizationType) ? "" : ": " + n.DynamizationType) + ", nur Startwert)";
                    switch (n.Status)
                    {
                        case WindowStatus.Cycle: s += " – Zyklus"; break;
                        case WindowStatus.ScreenNotFound: s += " – Bild existiert nicht"; break;
                        case WindowStatus.DepthLimit: s += " – Schachtelungstiefe überschritten"; break;
                    }
                    return s;
                case NodeKind.Faceplate:
                    return "Faceplate-Container" + (string.IsNullOrWhiteSpace(n.ContainedType) ? "" : ", Typ: " + n.ContainedType);
                default:
                    return "Objekt" + (string.IsNullOrWhiteSpace(n.TypeName) ? "" : " (" + n.TypeName + ")");
            }
        }

        private static string KindCode(NodeKind k)
        {
            switch (k)
            {
                case NodeKind.Screen: return "s";
                case NodeKind.ScreenWindow: return "w";
                case NodeKind.Faceplate: return "f";
                default: return "o";
            }
        }

        private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>HTML-Escape für Text und Attributwerte.</summary>
        internal static string E(string s) => WebUtility.HtmlEncode(s ?? string.Empty);

        private const string Css = @":root{--line:#6f98aa;--screen:#a9c9d6;--screenB:#4f8399;--win:#e9f4f8;--winB:#6f98aa;--obj:#fff;--txt:#1d2b33;--warn:#b3261e;--dyn:#b26a00;--alt:#2e7d32}
*{box-sizing:border-box}
body{margin:0;font:13px/1.35 'Segoe UI',Arial,sans-serif;color:var(--txt);background:#f6f8f9}
header{padding:12px 16px 6px;background:#fff;border-bottom:1px solid #d5dde1}
h1{margin:0 0 4px;font-size:18px;font-weight:600}h1 .dev{color:#40707f}
h2{font-size:15px;margin:0 0 6px}
.meta{color:#52636b}
.bar{position:sticky;top:0;z-index:3;display:flex;flex-wrap:wrap;gap:12px;align-items:center;padding:8px 16px;background:#fff;border-bottom:1px solid #d5dde1}
.bar input[type=search]{width:280px;padding:4px 6px;border:1px solid #9fb3bc;border-radius:3px}
#qc{color:#52636b;min-width:70px}
.legend{margin-left:auto;display:flex;gap:6px}
.lg{padding:1px 7px;border:1px solid var(--winB);font-size:11px}
.lg.screen{background:var(--screen);border-color:var(--screenB)}.lg.win{background:var(--win)}.lg.obj{background:#fff;border-radius:9px}
.lg.fp{background:#fff7e0;border-color:#c9a13b;border-radius:9px}.lg.dyn{border-style:dashed;border-color:var(--dyn)}
.details{position:sticky;top:41px;z-index:2;margin:0;padding:8px 16px;min-height:44px;background:#eef4f6;border-bottom:1px solid #d5dde1}
.details .hint,.hint{color:#5d6d74}
.details table{border-collapse:collapse}.details td{padding:1px 8px 1px 0;vertical-align:top}
.details td:first-child{color:#52636b;white-space:nowrap}
.details code{background:#fff;border:1px solid #cfdbe0;padding:1px 4px;border-radius:2px;user-select:all}
.details button,.findings button{margin-left:6px;font-size:12px;padding:1px 8px;cursor:pointer}
.tree{padding:16px;overflow:auto}
.branch{display:flex;align-items:flex-start}
.children{position:relative;padding-left:18px;display:flex;flex-direction:column}
.children::before{content:'';position:absolute;left:0;top:14px;width:18px;border-top:1px solid var(--line)}
.child{position:relative;display:flex;align-items:flex-start;padding-left:18px;padding-bottom:8px}
.child.l{padding-bottom:0}
.child::before{content:'';position:absolute;left:0;top:0;bottom:0;border-left:1px solid var(--line)}
.child.f::before{top:14px}
.child.l::before{bottom:auto;height:14px}
.child.f.l::before{display:none}
.child::after{content:'';position:absolute;left:0;top:14px;width:18px;border-top:1px solid var(--line)}
.edge{display:flex;align-items:center;height:28px}
.cw>.edge::after{content:'';width:18px;border-top:1px solid var(--line)}
.node{display:inline-flex;align-items:center;gap:4px;height:28px;padding:0 4px 0 8px;white-space:nowrap;cursor:pointer;border:1px solid var(--winB)}
.node.screen{background:var(--screen);border-color:var(--screenB);font-weight:600;min-width:110px;justify-content:space-between}
.node.win{background:var(--win);height:22px;font-size:12px}
.node.win.dyn{border-style:dashed;border-color:var(--dyn)}
.node.win.st-cycle,.node.win.st-screennotfound,.node.win.st-depthlimit{border-color:var(--warn);color:var(--warn)}
.node.obj{background:var(--obj);border-radius:14px}
.node.fp{background:#fff7e0;border-color:#c9a13b;border-radius:14px}
.node .ty{font-size:11px;color:#7a6a3a}
.badge{font-size:10px;color:#fff;background:var(--dyn);border-radius:6px;padding:0 5px}
.ghost{display:inline-flex;align-items:center;height:28px;padding:0 8px;border:1px dashed #9aa9b0;color:#6b7b82;font-style:italic}
.ghost.cycle,.ghost.missing{border-color:var(--warn);color:var(--warn)}
.cp{border:0;background:transparent;cursor:pointer;font-size:13px;padding:0 3px;color:#2e5d6e;opacity:.55}
.cp:hover,.node:hover .cp{opacity:1}
.node.sel{outline:2px solid #1565c0;outline-offset:1px}
.node.ref{box-shadow:0 0 0 3px #f4b400}
.node.hit{background:#fff59d}
body.noobj .co{display:none}
.findings{margin:0 16px 16px;padding:10px 14px;background:#fff;border:1px solid #d5dde1}
.findings ul{margin:4px 0;padding-left:18px}.findings ul.warn li{color:var(--warn)}.findings ul.info li{color:var(--dyn)}
.findings a{color:inherit}.grp{color:#6b7b82}
.unreach{columns:3 220px}
.empty{color:var(--warn)}
.stats{padding:8px 16px 0;color:#52636b}
.rootnote{margin:6px 16px 0;padding:6px 10px;background:#fff8e1;border:1px solid #e6c46a;color:#5d4a00}
#root{max-width:320px;padding:3px 4px}
.nav{margin:6px 16px 0;padding:6px 10px;background:#e8f5e9;border:1px solid #9cc9a0}
.nav ul{margin:2px 0;padding-left:18px}.nav a{color:#1b5e20;font-weight:600}
.alts{position:relative;display:flex;flex-direction:column;gap:8px}
.alts::before{content:'';position:absolute;left:0;top:28px;bottom:14px;border-left:1px dashed var(--alt)}
.ai{display:flex;align-items:flex-start}
.ai.alt{position:relative;padding-left:12px}
.ai.alt::before{content:'';position:absolute;left:0;top:14px;width:10px;border-top:1px dashed var(--alt)}
.via{display:inline-flex;align-items:center;height:28px;margin-right:4px;font-size:11px;color:var(--alt);white-space:nowrap}
.node.screen.alt{background:#e6f2e8;border-style:dashed;border-color:var(--alt)}
.lg.alt{background:#e6f2e8;border-style:dashed;border-color:var(--alt)}
#toast{position:fixed;right:16px;bottom:16px;padding:8px 12px;background:#263238;color:#fff;border-radius:4px;opacity:0;transition:opacity .2s;pointer-events:none;max-width:70vw;word-break:break-all}
#toast.on{opacity:.95}
";

        private const string Script = @"(function(){
'use strict';
var view=document.getElementById('view'), sel=document.getElementById('root');
var cur=+view.getAttribute('data-view');
var N=JSON.parse(document.getElementById('d'+cur).textContent);
var cache={};
var HINT=document.getElementById('details').innerHTML;
var refId=null, selId=null;
var KIND={s:'Bild',w:'Bildfenster',o:'Objekt',f:'Faceplate-Container'};
function el(id){return document.querySelector('.node[data-id=""'+id+'""]');}
function rel(from,to){
  var c=N[from].ctx, t=N[to].tgt, p=0;
  while(p<c.length&&p<t.length&&c[p]===t[p])p++;
  var up=c.length-p, rest=t.slice(p).map(function(i){return N[i].n;}).join('/');
  if(up===0)return rest.length?rest:'./';
  var s='';for(var i=0;i<up;i++)s+='../';return s+rest;
}
function toast(msg){var t=document.getElementById('toast');t.textContent=msg;t.className='on';clearTimeout(toast.h);toast.h=setTimeout(function(){t.className='';},1600);}
function copy(text){
  function fallback(){var a=document.createElement('textarea');a.value=text;a.style.position='fixed';a.style.opacity='0';document.body.appendChild(a);a.select();
    var ok=false;try{ok=document.execCommand('copy');}catch(e){}document.body.removeChild(a);toast(ok?'Kopiert: '+text:'Kopieren nicht möglich – bitte manuell markieren');}
  if(navigator.clipboard&&window.isSecureContext){navigator.clipboard.writeText(text).then(function(){toast('Kopiert: '+text);},fallback);}else{fallback();}
}
function esc(s){return s.replace(/[&<>""]/g,function(c){return {'&':'&amp;','<':'&lt;','>':'&gt;','""':'&quot;'}[c];});}
function row(label,val){return '<tr><td>'+label+'</td><td><code>'+esc(val)+'</code><button type=""button"" data-copy=""'+esc(val)+'"">kopieren</button></td></tr>';}
function show(id){
  if(selId!==null){var o=el(selId);if(o)o.classList.remove('sel');}
  selId=id;var e=el(id);if(e)e.classList.add('sel');
  var n=N[id],h='<table><tr><td>'+KIND[n.k]+'</td><td><b>'+esc(n.n)+'</b> &nbsp;<span class=""hint"">'+esc(n.info)+'</span></td></tr>';
  h+='<tr><td>Absoluter Pfad</td><td><code>'+esc(n.abs)+'</code><button type=""button"" data-copy=""'+esc(n.abs)+'"">Pfad kopieren</button></td></tr>';
  if(refId!==null){h+=row('Relativ von „'+esc(N[refId].n)+'“',rel(refId,id));}
  h+=row('Skriptbeispiel',n.js);
  h+='<tr><td></td><td><button type=""button"" id=""setRef"">Als Bezug setzen</button>'+(refId!==null?'<button type=""button"" id=""clrRef"">Bezug löschen</button>':'')+'</td></tr></table>';
  document.getElementById('details').innerHTML=h;
}
function setRef(id){
  if(refId!==null){var o=el(refId);if(o)o.classList.remove('ref');}
  refId=id;if(id!==null){var e=el(id);if(e)e.classList.add('ref');}
  if(selId!==null)show(selId);
}
document.addEventListener('click',function(ev){
  var b=ev.target.closest('[data-copy]');
  if(b){ev.stopPropagation();copy(b.getAttribute('data-copy'));return;}
  if(ev.target.id==='setRef'){setRef(selId);return;}
  if(ev.target.id==='clrRef'){setRef(null);return;}
  var r=ev.target.closest('[data-root]');
  if(r){ev.preventDefault();load(+r.getAttribute('data-root'));window.scrollTo(0,0);return;}
  var g=ev.target.closest('[data-goto]');
  if(g){ev.preventDefault();var id=+g.getAttribute('data-goto');var e=el(id);if(e){show(id);e.scrollIntoView({block:'center',inline:'center',behavior:'smooth'});}return;}
  var n=ev.target.closest('.node');
  if(n){show(+n.getAttribute('data-id'));}
});
function relayout(){
  document.querySelectorAll('.children').forEach(function(c){
    var vis=Array.prototype.filter.call(c.children,function(x){return x.offsetParent!==null||getComputedStyle(x).display!=='none';});
    Array.prototype.forEach.call(c.children,function(x){x.classList.remove('f','l');});
    if(vis.length){vis[0].classList.add('f');vis[vis.length-1].classList.add('l');}
  });
}
document.getElementById('showObj').addEventListener('change',function(){document.body.classList.toggle('noobj',!this.checked);relayout();});
var hits=[],hi=-1;
var q=document.getElementById('q');
q.addEventListener('input',function(){
  document.querySelectorAll('.node.hit').forEach(function(x){x.classList.remove('hit');});
  var s=q.value.trim().toLowerCase();hits=[];hi=-1;
  if(s){N.forEach(function(n,i){if(n.n.toLowerCase().indexOf(s)>=0){var e=el(i);if(e){e.classList.add('hit');hits.push(i);}}});}
  document.getElementById('qc').textContent=s?hits.length+' Treffer':'';
});
q.addEventListener('keydown',function(ev){
  if(ev.key!=='Enter'||!hits.length)return;
  hi=(hi+1)%hits.length;var id=hits[hi],e=el(id);
  if(e.offsetParent===null){document.getElementById('showObj').checked=true;document.body.classList.remove('noobj');relayout();}
  show(id);e.scrollIntoView({block:'center',inline:'center',behavior:'smooth'});
});
// Wurzelbild umschalten: aktuelle Ansicht zwischenspeichern, Ziel aus Cache oder <template> holen
function load(i){
  if(i===cur||!document.getElementById('d'+i))return;
  view.querySelectorAll('.sel,.ref,.hit').forEach(function(x){x.classList.remove('sel','ref','hit');});
  var f=document.createDocumentFragment();while(view.firstChild)f.appendChild(view.firstChild);
  cache[cur]={f:f,n:N};
  if(cache[i]){view.appendChild(cache[i].f);N=cache[i].n;delete cache[i];}
  else{view.appendChild(document.getElementById('t'+i).content.cloneNode(true));N=JSON.parse(document.getElementById('d'+i).textContent);}
  cur=i;view.setAttribute('data-view',i);refId=null;selId=null;
  document.getElementById('details').innerHTML=HINT;
  sel.value=String(i);
  if(document.body.classList.contains('noobj'))relayout();
  q.dispatchEvent(new Event('input'));
  var o=sel.options[sel.selectedIndex];
  if(history.replaceState)history.replaceState(null,'','#wurzel='+encodeURIComponent(o.getAttribute('data-name')||''));
}
sel.addEventListener('change',function(){load(+sel.value);});
(function(){
  var m=/^#wurzel=(.*)$/.exec(location.hash);if(!m)return;
  var name;try{name=decodeURIComponent(m[1]).toLowerCase();}catch(e){return;}
  for(var j=0;j<sel.options.length;j++){var o=sel.options[j];
    if(!o.disabled&&(o.getAttribute('data-name')||'').toLowerCase()===name){load(+o.value);return;}}
})();
})();
";
    }
}

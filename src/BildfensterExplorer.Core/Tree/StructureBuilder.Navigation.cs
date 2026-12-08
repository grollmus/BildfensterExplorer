using System;
using System.Collections.Generic;
using System.Linq;
using BildfensterExplorer.Core.Model;
using BildfensterExplorer.Core.Scripts;

namespace BildfensterExplorer.Core.Tree
{
    public static partial class StructureBuilder
    {
        /// <summary>Obergrenze der Knoten je Baum (Schutz gegen kombinatorische Explosion durch Bildwechsel).</summary>
        public const int MaxNodesPerStructure = 20_000;

        /// <summary>
        /// Wertet die Bildwechsel-Aufrufe aller Bild-Instanzen aus:
        /// ChangeScreen in ein Bildfenster des Baums → alternative Bild-Instanz unter diesem Bildfenster;
        /// ChangeScreen ins oberste Bildfenster → <see cref="ScreenStructure.TopLevelTargets"/>;
        /// OpenScreenInPopup bzw. Pfad "/Popup" → <see cref="ScreenStructure.Popups"/>.
        /// Neu ergänzte Bild-Instanzen werden ebenfalls ausgewertet (Warteschlange).
        /// </summary>
        private static class Navigation
        {
            public static void Apply(Context ctx)
            {
                var queue = new Queue<TreeNode>(ctx.Nodes.Where(n => n.Kind == NodeKind.Screen));
                while (queue.Count > 0)
                {
                    var screen = queue.Dequeue();
                    if (!ctx.ScreenOf.TryGetValue(screen, out var model) || model.Calls == null) continue;
                    foreach (var call in model.Calls)
                    {
                        if (call == null) continue;
                        Handle(ctx, screen, model, call, queue);
                    }
                }

                // Leere Bildfenster, die per ChangeScreen befüllt werden, sind kein Projektierungsfehler.
                ctx.Findings.RemoveAll(f => f.Kind == FindingKind.EmptyScreenWindow && f.Node != null && f.Node.AlternativeScreens.Any());
            }

            private static void Handle(Context ctx, TreeNode screen, ScreenModel model, ScreenCallModel call, Queue<TreeNode> queue)
            {
                var origin = Origin(model, call);
                var where = $"{origin}: {call.Code}";

                if (call.Screen == null)
                {
                    ctx.Report(FindingKind.ChangeScreenComputed, $"Bildwechsel mit berechnetem Bild ({where}) – Ziel unbekannt.");
                    return;
                }
                if (!ctx.TryGetScreen(call.Screen, out var target))
                {
                    ctx.Report(FindingKind.ChangeScreenUnresolved, $"Bildwechsel auf nicht vorhandenes Bild \"{call.Screen}\" ({where}).");
                    return;
                }

                if (call.Function == ScreenCallParser.OpenScreenInPopup)
                {
                    AddPopup(ctx, call.WindowComputed ? "?" : call.Window ?? "?", target, origin);
                    return;
                }
                if (call.WindowComputed)
                {
                    ctx.Report(FindingKind.ChangeScreenComputed, $"Bildwechsel auf \"{target.Name}\" mit berechnetem Bildfensterpfad ({where}).");
                    return;
                }

                var r = Resolve(ctx, screen, call.Window);
                switch (r.Kind)
                {
                    case TargetKind.Top:
                        AddTopLevel(ctx, target, origin);
                        break;
                    case TargetKind.Popup:
                        AddPopup(ctx, r.Popup, target, origin);
                        break;
                    case TargetKind.Window:
                        AddAlternative(ctx, r.Window, target, origin, queue);
                        break;
                    default:
                        ctx.Report(FindingKind.ChangeScreenUnresolved,
                            $"Bildfensterpfad \"{call.Window}\" nicht auflösbar, wenn \"{model.Name}\" unter {Absolute(screen)} angezeigt wird: " +
                            $"{r.Reason} ({where}).",
                            key: $"{model.Name}|{where}|{r.Reason}");
                        break;
                }
            }

            private static string Origin(ScreenModel model, ScreenCallModel call)
            {
                var s = model.Name;
                if (!string.IsNullOrWhiteSpace(call.Source)) s += " / " + call.Source;
                if (!string.IsNullOrWhiteSpace(call.Event)) s += " (" + call.Event + ")";
                return s;
            }

            private static string Absolute(TreeNode screen) => Paths.UnifiedPath.Absolute(screen);

            private static void AddOrigin(List<string> list, string origin)
            {
                if (!list.Contains(origin)) list.Add(origin);
            }

            private static void AddTopLevel(Context ctx, ScreenModel target, string origin)
            {
                if (ctx.Root != null && string.Equals(ctx.Root.Name, target.Name, StringComparison.OrdinalIgnoreCase)) return;
                var t = ctx.TopLevelTargets.FirstOrDefault(x => string.Equals(x.ScreenName, target.Name, StringComparison.OrdinalIgnoreCase));
                if (t == null)
                {
                    t = new NavigationTarget(target.Name, null);
                    ctx.TopLevelTargets.Add(t);
                    ctx.TopLevel[target.Name] = target;
                }
                AddOrigin(t.Origins, origin);
            }

            private static void AddPopup(Context ctx, string popup, ScreenModel target, string origin)
            {
                var t = ctx.PopupTargets.FirstOrDefault(x =>
                    string.Equals(x.ScreenName, target.Name, StringComparison.OrdinalIgnoreCase) && x.Popup == popup);
                if (t == null)
                {
                    t = new NavigationTarget(target.Name, popup);
                    ctx.PopupTargets.Add(t);
                    ctx.PopupScreens.Add(target);
                }
                AddOrigin(t.Origins, origin);
            }

            private static void AddAlternative(Context ctx, TreeNode window, ScreenModel target, string origin, Queue<TreeNode> queue)
            {
                var shown = window.DisplayedScreen;
                if (shown != null && string.Equals(shown.Name, target.Name, StringComparison.OrdinalIgnoreCase)) return;

                var existing = window.AlternativeScreens.FirstOrDefault(a => string.Equals(a.Name, target.Name, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    AddOrigin(existing.Origins, origin);
                    return;
                }

                var ancestors = new List<string>();
                for (var p = window.Parent; p != null; p = p.Parent)
                    if (p.Kind == NodeKind.Screen) ancestors.Insert(0, p.Name);
                if (ancestors.Any(a => string.Equals(a, target.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    ctx.Report(FindingKind.ChangeScreenCycle,
                        $"Bildwechsel auf \"{target.Name}\" in Bildfenster {Paths.UnifiedPath.Absolute(window)} wird übersprungen: " +
                        $"\"{target.Name}\" ist dort bereits übergeordnet ({string.Join(" → ", ancestors)}) – {origin}.", window);
                    return;
                }
                if (window.WindowDepth > ctx.MaxWindowDepth) return;
                if (ctx.Nodes.Count >= MaxNodesPerStructure)
                {
                    ctx.Report(FindingKind.NodeLimit,
                        $"Mehr als {MaxNodesPerStructure} Knoten: Weitere Bildwechsel-Ziele werden nicht mehr in den Baum eingefügt.");
                    return;
                }

                var first = ctx.Nodes.Count;
                var child = ctx.NewNode(NodeKind.Screen, target.Name, window);
                child.ViaChangeScreen = true;
                child.GroupPath = target.GroupPath;
                child.WindowDepth = window.WindowDepth;
                child.Origins.Add(origin);
                ctx.Reached.Add(target);
                ancestors.Add(target.Name);
                ExpandScreen(ctx, child, target, ancestors);

                for (var i = first; i < ctx.Nodes.Count; i++)
                    if (ctx.Nodes[i].Kind == NodeKind.Screen) queue.Enqueue(ctx.Nodes[i]);
            }

            private enum TargetKind { Top, Window, Popup, Unresolved }

            private struct Target
            {
                public TargetKind Kind;
                public TreeNode Window;
                public string Popup;
                public string Reason;
            }

            private static Target Top() => new Target { Kind = TargetKind.Top };

            private static Target Fail(string reason) => new Target { Kind = TargetKind.Unresolved, Reason = reason };

            /// <summary>
            /// Löst einen Bildfensterpfad aus Sicht einer Bild-Instanz auf.
            /// Leerer Pfad, null, "." und "./" = eigenes Bildfenster (VERIFY: Verhalten bei fehlendem Pfad in Unified),
            /// "~/" = oberstes Bildfenster, "../" = übergeordnetes Bildfenster, "A/B" = Bildfenster im eigenen Bild, "/Name" = Popup.
            /// </summary>
            private static Target Resolve(Context ctx, TreeNode screen, string path)
            {
                var p = path?.Trim() ?? "";
                if (p.Length == 0 || p == "." || p == "./")
                    return screen.Parent == null ? Top() : new Target { Kind = TargetKind.Window, Window = screen.Parent };

                if (p.StartsWith("/", StringComparison.Ordinal))
                {
                    var name = p.Substring(1).Split('/')[0];
                    return name.Length == 0 ? Fail("Popup-Name fehlt") : new Target { Kind = TargetKind.Popup, Popup = name };
                }

                var current = screen;
                if (p.StartsWith("~", StringComparison.Ordinal))
                {
                    current = ctx.Root;
                    p = p.Substring(1);
                }
                else
                {
                    while (true)
                    {
                        if (p.StartsWith("./", StringComparison.Ordinal)) { p = p.Substring(2); continue; }
                        if (p == ".." || p.StartsWith("../", StringComparison.Ordinal))
                        {
                            if (current.Parent == null) return Fail("\"../\" führt über das oberste Bildfenster hinaus");
                            current = current.Parent.Parent; // Bildfenster → Bild, das es enthält
                            p = p.Length <= 3 ? "" : p.Substring(3);
                            continue;
                        }
                        break;
                    }
                }

                var segments = p.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Where(s => s != ".").ToList();
                if (segments.Count == 0)
                    return current.Parent == null ? Top() : new Target { Kind = TargetKind.Window, Window = current.Parent };

                for (var i = 0; i < segments.Count; i++)
                {
                    var win = current.Children.FirstOrDefault(c => c.Kind == NodeKind.ScreenWindow && c.Name == segments[i])
                              ?? current.Children.FirstOrDefault(c => c.Kind == NodeKind.ScreenWindow &&
                                                                       string.Equals(c.Name, segments[i], StringComparison.OrdinalIgnoreCase));
                    if (win == null)
                        return Fail($"kein Bildfenster \"{segments[i]}\" in \"{current.Name}\"");
                    if (i == segments.Count - 1)
                        return new Target { Kind = TargetKind.Window, Window = win };
                    current = win.DisplayedScreen;
                    if (current == null)
                        return Fail($"Bildfenster \"{win.Name}\" zeigt kein projektiertes Bild");
                }
                return Fail("leerer Pfad");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using BildfensterExplorer.Core.Model;

namespace BildfensterExplorer.Core.Tree
{
    /// <summary>
    /// Baut aus dem Rohmodell den Instanzbaum: Startbild → Bildfenster → angezeigtes Bild → …
    /// </summary>
    public static partial class StructureBuilder
    {
        /// <summary>WinCC Unified erlaubt höchstens 14 kaskadierte Bildfenster.</summary>
        public const int DefaultMaxWindowDepth = 14;

        /// <summary>Baum ab dem projektierten Startbild.</summary>
        public static ScreenStructure Build(HmiDeviceModel model, int maxWindowDepth = DefaultMaxWindowDepth)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            return BuildFrom(model, model.StartScreen, maxWindowDepth);
        }

        /// <summary>
        /// Baum ab einem beliebigen Bild als Wurzel (z. B. ein Layoutbild, das per ChangeScreen ins oberste
        /// Bildfenster geladen wird). Die Pfade gelten dann für den Zustand, in dem dieses Bild im obersten Bildfenster steht.
        /// </summary>
        public static ScreenStructure BuildFrom(HmiDeviceModel model, string rootScreen, int maxWindowDepth = DefaultMaxWindowDepth)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (maxWindowDepth < 1) throw new ArgumentOutOfRangeException(nameof(maxWindowDepth));

            var ctx = new Context(model, maxWindowDepth);
            TreeNode root = null;
            var isStart = string.Equals(rootScreen?.Trim() ?? "", model.StartScreen?.Trim() ?? "", StringComparison.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(rootScreen))
            {
                ctx.Findings.Add(isStart
                    ? new Finding(FindingKind.StartScreenMissing, "Im Gerät ist kein Startbild projektiert.")
                    : new Finding(FindingKind.RootScreenNotFound, "Kein Wurzelbild angegeben."));
            }
            else if (!ctx.TryGetScreen(rootScreen, out var start))
            {
                ctx.Findings.Add(isStart
                    ? new Finding(FindingKind.StartScreenNotFound, $"Startbild \"{rootScreen}\" existiert im Gerät nicht.")
                    : new Finding(FindingKind.RootScreenNotFound, $"Wurzelbild \"{rootScreen}\" existiert im Gerät nicht."));
            }
            else
            {
                root = ctx.NewNode(NodeKind.Screen, start.Name, null);
                root.GroupPath = start.GroupPath;
                root.WindowDepth = 0;
                ctx.Reached.Add(start);
                ctx.Root = root;
                ExpandScreen(ctx, root, start, new List<string> { start.Name });
                Navigation.Apply(ctx);
            }

            foreach (var issue in model.ReadIssues ?? new List<string>())
                ctx.Findings.Add(new Finding(FindingKind.ReadIssue, "Beim Lesen aus TIA: " + issue));

            var outside = new HashSet<ScreenModel>(ctx.TopLevel.Values.Concat(ctx.PopupScreens));
            var unreachable = (model.Screens ?? new List<ScreenModel>())
                .Where(s => s != null && !ctx.Reached.Contains(s) && !outside.Contains(s))
                .ToList();
            var from = isStart ? "" : $" ausgehend von \"{root?.Name ?? rootScreen}\"";
            foreach (var s in unreachable)
            {
                ctx.Findings.Add(new Finding(FindingKind.UnreachableScreen,
                    $"Bild \"{s.Name}\" wird{from} weder in einem Bildfenster angezeigt noch per Bildwechsel geladen."));
            }

            return new ScreenStructure(model, root?.Name ?? rootScreen, isStart, root, ctx.Nodes, ctx.Findings, unreachable, maxWindowDepth)
            {
                TopLevelTargets = ctx.TopLevelTargets,
                Popups = ctx.PopupTargets,
            };
        }

        /// <summary>
        /// Mögliche Wurzelbilder in Anzeigereihenfolge: Startbild, dann Bilder mit Bildfenstern (Layoutbilder),
        /// dann alle übrigen Bilder. Doppelte Namen werden nur einmal geliefert.
        /// </summary>
        public static IReadOnlyList<string> RootCandidates(HmiDeviceModel model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();
            void Add(string name)
            {
                if (!string.IsNullOrWhiteSpace(name) && seen.Add(name.Trim())) result.Add(name.Trim());
            }

            var screens = (model.Screens ?? new List<ScreenModel>()).Where(s => s != null && !string.IsNullOrWhiteSpace(s.Name)).ToList();
            var start = screens.FirstOrDefault(s => string.Equals(s.Name.Trim(), model.StartScreen?.Trim(), StringComparison.OrdinalIgnoreCase));
            Add(start?.Name ?? model.StartScreen);
            foreach (var s in screens.Where(HasWindows)) Add(s.Name);
            foreach (var s in screens) Add(s.Name);
            return result;
        }

        /// <summary>Enthält das Bild mindestens ein Bildfenster?</summary>
        public static bool HasWindows(ScreenModel screen) =>
            screen?.Items != null && screen.Items.Any(i => i != null && i.Kind == ScreenItemKind.ScreenWindow);

        private static void ExpandScreen(Context ctx, TreeNode screenNode, ScreenModel screen, List<string> ancestorScreens)
        {
            ctx.ScreenOf[screenNode] = screen;
            foreach (var item in screen.Items ?? Enumerable.Empty<ScreenItemModel>())
            {
                if (item == null) continue;
                switch (item.Kind)
                {
                    case ScreenItemKind.ScreenWindow:
                        AddWindow(ctx, screenNode, item, ancestorScreens);
                        break;
                    case ScreenItemKind.FaceplateContainer:
                        var fp = ctx.NewNode(NodeKind.Faceplate, item.Name, screenNode);
                        fp.TypeName = item.TypeName;
                        fp.ContainedType = item.ContainedType;
                        fp.WindowDepth = screenNode.WindowDepth;
                        break;
                    default:
                        var obj = ctx.NewNode(NodeKind.Object, item.Name, screenNode);
                        obj.TypeName = item.TypeName;
                        obj.WindowDepth = screenNode.WindowDepth;
                        break;
                }
            }
        }

        private static void AddWindow(Context ctx, TreeNode screenNode, ScreenItemModel item, List<string> ancestorScreens)
        {
            var win = ctx.NewNode(NodeKind.ScreenWindow, item.Name, screenNode);
            win.TypeName = item.TypeName;
            win.ScreenName = item.ScreenName;
            win.IsDynamic = item.ScreenDynamic;
            win.DynamizationType = item.DynamizationType;
            win.WindowDepth = screenNode.WindowDepth + 1;

            if (item.ScreenDynamic)
            {
                var start = string.IsNullOrWhiteSpace(item.ScreenName) ? "kein Startwert" : $"Startwert \"{item.ScreenName}\"";
                var how = string.IsNullOrWhiteSpace(item.DynamizationType) ? "" : $" ({item.DynamizationType})";
                ctx.Findings.Add(new Finding(FindingKind.DynamicScreenWindow,
                    $"Bildfenster \"{item.Name}\" in \"{screenNode.Name}\": Bild ist dynamisiert{how}, {start}.", win));
            }

            if (string.IsNullOrWhiteSpace(item.ScreenName))
            {
                win.Status = WindowStatus.Empty;
                if (!item.ScreenDynamic)
                {
                    ctx.Findings.Add(new Finding(FindingKind.EmptyScreenWindow,
                        $"Bildfenster \"{item.Name}\" in \"{screenNode.Name}\" hat kein Bild projektiert.", win));
                }
                return;
            }

            if (!ctx.TryGetScreen(item.ScreenName, out var target))
            {
                win.Status = WindowStatus.ScreenNotFound;
                ctx.Findings.Add(new Finding(FindingKind.ScreenNotFound,
                    $"Bildfenster \"{item.Name}\" in \"{screenNode.Name}\": Bild \"{item.ScreenName}\" existiert nicht.", win));
                return;
            }

            if (ancestorScreens.Any(a => string.Equals(a, target.Name, StringComparison.OrdinalIgnoreCase)))
            {
                win.Status = WindowStatus.Cycle;
                ctx.Findings.Add(new Finding(FindingKind.Cycle,
                    $"Zyklus: Bildfenster \"{item.Name}\" in \"{screenNode.Name}\" zeigt \"{target.Name}\", " +
                    $"das bereits übergeordnet angezeigt wird ({string.Join(" → ", ancestorScreens)} → {target.Name}).", win));
                return;
            }

            if (win.WindowDepth > ctx.MaxWindowDepth)
            {
                win.Status = WindowStatus.DepthLimit;
                ctx.Findings.Add(new Finding(FindingKind.DepthLimit,
                    $"Bildfenster \"{item.Name}\" in \"{screenNode.Name}\" überschreitet die maximale Schachtelung " +
                    $"von {ctx.MaxWindowDepth} Bildfenstern.", win));
                return;
            }

            win.Status = WindowStatus.Ok;
            ctx.Reached.Add(target);
            var child = ctx.NewNode(NodeKind.Screen, target.Name, win);
            child.GroupPath = target.GroupPath;
            child.WindowDepth = win.WindowDepth;

            ancestorScreens.Add(target.Name);
            ExpandScreen(ctx, child, target, ancestorScreens);
            ancestorScreens.RemoveAt(ancestorScreens.Count - 1);
        }

        private sealed class Context
        {
            private readonly Dictionary<string, ScreenModel> _screens =
                new Dictionary<string, ScreenModel>(StringComparer.OrdinalIgnoreCase);

            public Context(HmiDeviceModel model, int maxWindowDepth)
            {
                MaxWindowDepth = maxWindowDepth;
                foreach (var s in model.Screens ?? new List<ScreenModel>())
                {
                    if (s == null || string.IsNullOrWhiteSpace(s.Name)) continue;
                    if (_screens.ContainsKey(s.Name))
                    {
                        Findings.Add(new Finding(FindingKind.DuplicateScreenName,
                            $"Bildname \"{s.Name}\" ist mehrfach vorhanden; das erste Bild wird verwendet."));
                        continue;
                    }
                    _screens.Add(s.Name, s);
                }
            }

            public int MaxWindowDepth { get; }

            public List<TreeNode> Nodes { get; } = new List<TreeNode>();

            public List<Finding> Findings { get; } = new List<Finding>();

            public HashSet<ScreenModel> Reached { get; } = new HashSet<ScreenModel>();

            public TreeNode Root { get; set; }

            /// <summary>Bild-Instanz → Bild im Modell.</summary>
            public Dictionary<TreeNode, ScreenModel> ScreenOf { get; } = new Dictionary<TreeNode, ScreenModel>();

            /// <summary>Per ChangeScreen ins oberste Bildfenster geladene Bilder (Name → Bild).</summary>
            public Dictionary<string, ScreenModel> TopLevel { get; } = new Dictionary<string, ScreenModel>(StringComparer.OrdinalIgnoreCase);

            public List<NavigationTarget> TopLevelTargets { get; } = new List<NavigationTarget>();

            public HashSet<ScreenModel> PopupScreens { get; } = new HashSet<ScreenModel>();

            public List<NavigationTarget> PopupTargets { get; } = new List<NavigationTarget>();

            /// <summary>Bereits gemeldete Hinweistexte (Bildwechsel-Hinweise je Instanz nicht mehrfach melden).</summary>
            public HashSet<string> Reported { get; } = new HashSet<string>();

            /// <param name="key">Schlüssel für die Doppelerkennung; Standard = Meldungstext.</param>
            public void Report(FindingKind kind, string message, TreeNode node = null, string key = null)
            {
                if (Reported.Add(kind + "|" + (key ?? message))) Findings.Add(new Finding(kind, message, node));
            }

            public bool TryGetScreen(string name, out ScreenModel screen) =>
                _screens.TryGetValue(name?.Trim() ?? string.Empty, out screen);

            public TreeNode NewNode(NodeKind kind, string name, TreeNode parent)
            {
                var n = new TreeNode(Nodes.Count, kind, name, parent);
                Nodes.Add(n);
                return n;
            }
        }
    }
}

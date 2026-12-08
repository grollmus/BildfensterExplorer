using System.Collections.Generic;
using BildfensterExplorer.Core.Model;

namespace BildfensterExplorer.Core.Tree
{
    /// <summary>Hinweisart im Analyseergebnis.</summary>
    public enum FindingKind
    {
        StartScreenMissing,
        StartScreenNotFound,
        RootScreenNotFound,
        DuplicateScreenName,
        ScreenNotFound,
        EmptyScreenWindow,
        DynamicScreenWindow,
        Cycle,
        DepthLimit,
        UnreachableScreen,
        ChangeScreenUnresolved,
        ChangeScreenComputed,
        ChangeScreenCycle,
        NodeLimit,
        ReadIssue,
    }

    /// <summary>Ein Hinweis bzw. eine Warnung der Analyse.</summary>
    public sealed class Finding
    {
        public Finding(FindingKind kind, string message, TreeNode node = null)
        {
            Kind = kind;
            Message = message;
            Node = node;
        }

        public FindingKind Kind { get; }

        public string Message { get; }

        /// <summary>Betroffener Knoten (falls vorhanden).</summary>
        public TreeNode Node { get; }

        /// <summary>Reine Information (z. B. dynamisches Bildfenster) statt Warnung.</summary>
        public bool IsInfo => Kind == FindingKind.DynamicScreenWindow || Kind == FindingKind.UnreachableScreen ||
                              Kind == FindingKind.ChangeScreenComputed || Kind == FindingKind.ChangeScreenCycle;

        public override string ToString() => Kind + ": " + Message;
    }

    /// <summary>Ergebnis des Baumaufbaus.</summary>
    public sealed class ScreenStructure
    {
        internal ScreenStructure(HmiDeviceModel model, string rootScreenName, bool isStartScreenRoot, TreeNode root,
            IReadOnlyList<TreeNode> nodes, IReadOnlyList<Finding> findings, IReadOnlyList<ScreenModel> unreachable, int maxWindowDepth)
        {
            Model = model;
            RootScreenName = rootScreenName;
            IsStartScreenRoot = isStartScreenRoot;
            Root = root;
            Nodes = nodes;
            Findings = findings;
            UnreachableScreens = unreachable;
            MaxWindowDepth = maxWindowDepth;
        }

        public HmiDeviceModel Model { get; }

        /// <summary>Name des Wurzelbilds (Startbild oder frei gewählt), wie im Modell geschrieben, sofern gefunden.</summary>
        public string RootScreenName { get; }

        /// <summary>Wurzel ist das projektierte Startbild.</summary>
        public bool IsStartScreenRoot { get; }

        /// <summary>Instanz des Wurzelbilds; null, wenn es nicht existiert.</summary>
        public TreeNode Root { get; }

        /// <summary>
        /// Alle Knoten; Index = <see cref="TreeNode.Id"/>. Erst der statische Baum in Tiefensuche-Reihenfolge,
        /// danach per ChangeScreen ergänzte Bild-Instanzen.
        /// </summary>
        public IReadOnlyList<TreeNode> Nodes { get; }

        public IReadOnlyList<Finding> Findings { get; }

        /// <summary>
        /// Bilder, die vom Wurzelbild aus weder über ein Bildfenster noch per ChangeScreen in ein Bildfenster des Baums,
        /// noch ins oberste Bildfenster oder als Popup erreichbar sind.
        /// </summary>
        public IReadOnlyList<ScreenModel> UnreachableScreens { get; }

        /// <summary>Bilder, die aus diesem Baum per ChangeScreen ins oberste Bildfenster geladen werden (neue Wurzel).</summary>
        public IReadOnlyList<NavigationTarget> TopLevelTargets { get; internal set; } = new List<NavigationTarget>();

        /// <summary>Bilder, die aus diesem Baum per OpenScreenInPopup geöffnet werden.</summary>
        public IReadOnlyList<NavigationTarget> Popups { get; internal set; } = new List<NavigationTarget>();

        public int MaxWindowDepth { get; }
    }

    /// <summary>Ziel eines Bildwechsels außerhalb des Baums (oberstes Bildfenster oder Popup).</summary>
    public sealed class NavigationTarget
    {
        internal NavigationTarget(string screenName, string popup)
        {
            ScreenName = screenName;
            Popup = popup;
        }

        /// <summary>Bildname, wie im Modell geschrieben (sofern das Bild existiert).</summary>
        public string ScreenName { get; }

        /// <summary>Popup-Name (nur bei OpenScreenInPopup), sonst null.</summary>
        public string Popup { get; }

        /// <summary>Herkunft der Aufrufe, z. B. "STARTBILD / Schaltfläche_1 (Tapped)".</summary>
        public List<string> Origins { get; } = new List<string>();
    }
}

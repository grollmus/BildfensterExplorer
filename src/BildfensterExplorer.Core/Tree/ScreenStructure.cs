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
        public bool IsInfo => Kind == FindingKind.DynamicScreenWindow || Kind == FindingKind.UnreachableScreen;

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

        /// <summary>Alle Knoten in Tiefensuche-Reihenfolge; Index = <see cref="TreeNode.Id"/>.</summary>
        public IReadOnlyList<TreeNode> Nodes { get; }

        public IReadOnlyList<Finding> Findings { get; }

        /// <summary>Bilder, die vom Wurzelbild aus über kein statisch projektiertes Bildfenster erreichbar sind.</summary>
        public IReadOnlyList<ScreenModel> UnreachableScreens { get; }

        public int MaxWindowDepth { get; }
    }
}

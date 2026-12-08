using System.Collections.Generic;

namespace BildfensterExplorer.Core.Tree
{
    /// <summary>Knotenart im Bildstruktur-Baum.</summary>
    public enum NodeKind
    {
        /// <summary>Bild-Instanz (ein Bild, angezeigt im übergeordneten Bildfenster bzw. als Startbild).</summary>
        Screen,

        /// <summary>Bildfenster (Bildobjekt), Kind ist höchstens eine Bild-Instanz.</summary>
        ScreenWindow,

        /// <summary>Normales Bildobjekt (Blatt).</summary>
        Object,

        /// <summary>Faceplate-Container (Blatt).</summary>
        Faceplate,
    }

    /// <summary>Zustand eines Bildfensters im Baum.</summary>
    public enum WindowStatus
    {
        /// <summary>Projektiertes Bild gefunden und aufgelöst.</summary>
        Ok,

        /// <summary>Kein Bild projektiert.</summary>
        Empty,

        /// <summary>Projektiertes Bild existiert im Gerät nicht.</summary>
        ScreenNotFound,

        /// <summary>Das Bild wird bereits von einem übergeordneten Bildfenster angezeigt (Zyklus).</summary>
        Cycle,

        /// <summary>Die maximale Schachtelungstiefe der Bildfenster ist überschritten.</summary>
        DepthLimit,
    }

    /// <summary>
    /// Knoten des Bildstruktur-Baums. Bilder werden als <b>Instanzen</b> modelliert:
    /// Zeigen zwei Bildfenster dasselbe Bild, entstehen zwei Bild-Knoten mit eigenen Kindern und Pfaden.
    /// </summary>
    public sealed class TreeNode
    {
        private readonly List<TreeNode> _children = new List<TreeNode>();

        internal TreeNode(int id, NodeKind kind, string name, TreeNode parent)
        {
            Id = id;
            Kind = kind;
            Name = name ?? string.Empty;
            Parent = parent;
            parent?._children.Add(this);
        }

        /// <summary>Fortlaufende Nummer, eindeutig innerhalb einer <see cref="ScreenStructure"/>.</summary>
        public int Id { get; }

        public NodeKind Kind { get; }

        /// <summary>Bildname (bei <see cref="NodeKind.Screen"/>) bzw. Objektname.</summary>
        public string Name { get; }

        public TreeNode Parent { get; }

        public IReadOnlyList<TreeNode> Children => _children;

        /// <summary>Openness-Typname des Bildobjekts (Objekte, Faceplates, Bildfenster).</summary>
        public string TypeName { get; internal set; }

        /// <summary>Bild: Bildgruppen-Pfad.</summary>
        public string GroupPath { get; internal set; }

        /// <summary>Bildfenster: projektiertes Bild.</summary>
        public string ScreenName { get; internal set; }

        /// <summary>Bildfenster: Bild-Eigenschaft dynamisiert (projektiertes Bild ist nur der Startwert).</summary>
        public bool IsDynamic { get; internal set; }

        /// <summary>Bildfenster: Art der Dynamisierung.</summary>
        public string DynamizationType { get; internal set; }

        /// <summary>Bildfenster: Auflösungszustand.</summary>
        public WindowStatus Status { get; internal set; }

        /// <summary>Faceplate: enthaltener Faceplate-Typ.</summary>
        public string ContainedType { get; internal set; }

        /// <summary>
        /// Anzahl der Bildfenster zwischen Startbild und diesem Knoten (inkl. des Knotens selbst, falls er ein Bildfenster ist).
        /// Startbild = 0, Bildfenster im Startbild = 1, Bild darin = 1.
        /// </summary>
        public int WindowDepth { get; internal set; }

        /// <summary>Bildfenster: projektierte (statisch angezeigte) Bild-Instanz (oder null).</summary>
        public TreeNode DisplayedScreen
        {
            get
            {
                if (Kind != NodeKind.ScreenWindow) return null;
                foreach (var c in _children) if (!c.ViaChangeScreen) return c;
                return null;
            }
        }

        /// <summary>Bildfenster: Bild-Instanzen, die per ChangeScreen in dieses Bildfenster geladen werden.</summary>
        public IEnumerable<TreeNode> AlternativeScreens
        {
            get
            {
                if (Kind != NodeKind.ScreenWindow) yield break;
                foreach (var c in _children) if (c.ViaChangeScreen) yield return c;
            }
        }

        /// <summary>Bild: wird nicht statisch, sondern per ChangeScreen in das übergeordnete Bildfenster geladen.</summary>
        public bool ViaChangeScreen { get; internal set; }

        /// <summary>Bild per ChangeScreen: Herkunft der Aufrufe, z. B. "NAVIGATION / Button_1 (Tapped)".</summary>
        public List<string> Origins { get; } = new List<string>();

        public override string ToString() => Kind + ":" + Name;
    }
}

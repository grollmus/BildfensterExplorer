using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BildfensterExplorer.Core.Tree;

namespace BildfensterExplorer.Core.Paths
{
    /// <summary>
    /// Berechnet WinCC-Unified-Pfade. Pfade bestehen nur aus Bildfenster- und Objektnamen;
    /// Bildnamen stehen nie im Pfad.
    /// <list type="bullet">
    /// <item><c>~/</c> oberstes Bildfenster (zeigt das Startbild)</item>
    /// <item><c>./</c> eigenes Bildfenster</item>
    /// <item><c>../</c> übergeordnetes Bildfenster</item>
    /// <item>ohne Präfix: Objekt im eigenen Bild</item>
    /// </list>
    /// </summary>
    public static class UnifiedPath
    {
        public const string TopPrefix = "~/";
        public const string OwnWindow = "./";
        public const string ParentWindow = "../";

        /// <summary>
        /// Absoluter Pfad eines Knotens:
        /// Bildfenster/Objekt → <c>~/Fenster/…/Name</c>;
        /// Bild-Instanz → Pfad des Bildfensters, in dem sie angezeigt wird (Startbild: <c>~/</c>).
        /// </summary>
        public static string Absolute(TreeNode node)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            return TopPrefix + string.Join("/", TargetChain(node).Select(n => n.Name));
        }

        /// <summary>
        /// Relativer Pfad, wie er in einem Skript an <paramref name="from"/> verwendet wird, um <paramref name="to"/> zu adressieren.
        /// Bezugspunkt ist das Bildfenster, in dem das Skript von <paramref name="from"/> läuft
        /// (bei einer Bild-Instanz: deren Bildfenster; bei einem Objekt/Bildfenster: das Bildfenster des Bildes, das es enthält).
        /// </summary>
        public static string Relative(TreeNode from, TreeNode to)
        {
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (to == null) throw new ArgumentNullException(nameof(to));
            if (Root(from) != Root(to)) throw new ArgumentException("Knoten gehören nicht zum selben Baum.");

            var context = ContextWindows(from);
            var target = TargetChain(to);

            var common = 0;
            while (common < context.Count && common < target.Count && ReferenceEquals(context[common], target[common]))
                common++;

            var up = context.Count - common;
            var rest = string.Join("/", target.Skip(common).Select(n => n.Name));

            if (up == 0)
                return rest.Length == 0 ? OwnWindow : rest;

            var sb = new StringBuilder();
            for (var i = 0; i < up; i++) sb.Append(ParentWindow);
            sb.Append(rest);
            return sb.ToString();
        }

        /// <summary>
        /// Bildfenster, in dem ein Skript des Knotens läuft (von oben nach unten).
        /// Leere Liste = oberstes Bildfenster.
        /// </summary>
        internal static List<TreeNode> ContextWindows(TreeNode node)
        {
            var screen = node.Kind == NodeKind.Screen ? node : node.Parent;
            return WindowsAbove(screen, includeSelf: false);
        }

        /// <summary>Knotenfolge, deren Namen den Pfad zum Ziel bilden (ohne Bild-Knoten).</summary>
        internal static List<TreeNode> TargetChain(TreeNode node)
        {
            return WindowsAbove(node, includeSelf: node.Kind != NodeKind.Screen);
        }

        private static List<TreeNode> WindowsAbove(TreeNode node, bool includeSelf)
        {
            var list = new List<TreeNode>();
            if (includeSelf) list.Add(node);
            for (var p = node?.Parent; p != null; p = p.Parent)
            {
                if (p.Kind == NodeKind.ScreenWindow) list.Add(p);
            }
            list.Reverse();
            return list;
        }

        private static TreeNode Root(TreeNode n)
        {
            while (n.Parent != null) n = n.Parent;
            return n;
        }
    }
}

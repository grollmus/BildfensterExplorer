using System;
using System.Reflection;

namespace BildfensterExplorer.Core.Reflection
{
    /// <summary>
    /// Liest öffentliche Instanz-Properties per Name, auch wenn eine abgeleitete Klasse die Property mit <c>new</c> überdeckt.
    /// </summary>
    /// <remarks>
    /// <c>Type.GetProperty(name)</c> wirft dann <see cref="AmbiguousMatchException"/>. In TIA V21 betrifft das z. B.
    /// <c>EventHandlers</c> bei HmiCircleSegment (überdeckt HmiCircle), HmiEllipseSegment, HmiSlider und HmiToggleSwitch.
    /// Gewählt wird die Property der am weitesten abgeleiteten Klasse, also die, die der Compiler für den konkreten Typ nimmt.
    /// </remarks>
    public static class PropertyLookup
    {
        /// <summary>Property der am weitesten abgeleiteten Klasse oder <c>null</c>, wenn es keine gibt.</summary>
        public static PropertyInfo Find(Type type, string name)
        {
            if (type == null) throw new ArgumentNullException(nameof(type));
            PropertyInfo best = null;
            int bestDepth = -1;
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.Name != name || p.GetIndexParameters().Length != 0) continue;
                int depth = Depth(p.DeclaringType);
                if (depth > bestDepth) { best = p; bestDepth = depth; }
            }
            return best;
        }

        /// <summary>Wert der Property <paramref name="name"/> von <paramref name="obj"/> oder <c>null</c>.</summary>
        public static object GetValue(object obj, string name)
        {
            if (obj == null) return null;
            return Find(obj.GetType(), name)?.GetValue(obj, null);
        }

        private static int Depth(Type t)
        {
            int d = 0;
            for (var b = t; b != null; b = b.BaseType) d++;
            return d;
        }
    }
}

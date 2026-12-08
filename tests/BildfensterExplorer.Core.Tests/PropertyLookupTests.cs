using System.Reflection;
using BildfensterExplorer.Core.Reflection;
using Xunit;

namespace BildfensterExplorer.Core.Tests;

/// <summary>
/// Fehler aus TIA V21: Kreissegment → "Skripte von "STARTBILD / Kreissegment_1" nicht lesbar: AmbiguousMatchException".
/// HmiCircleSegment erbt von HmiCircle und überdeckt EventHandlers mit eigenem Typ; nachgestellt mit Attrappen.
/// </summary>
public class PropertyLookupTests
{
    public class CircleEvents { public string Name => "Circle"; }
    public class SegmentEvents { public string Name => "Segment"; }

    public class Circle { public CircleEvents EventHandlers { get; } = new CircleEvents(); }
    public class CircleSegment : Circle { public new SegmentEvents EventHandlers { get; } = new SegmentEvents(); }
    public class SubSegment : CircleSegment { }

    [Fact]
    public void GetProperty_ist_bei_ueberdeckter_Property_mehrdeutig()
    {
        // Ursache des Fehlers in TIA: so hat UnifiedReader die Property bisher gesucht.
        Assert.Throws<AmbiguousMatchException>(() => typeof(CircleSegment).GetProperty("EventHandlers"));
    }

    [Fact]
    public void Ueberdeckte_Property_liefert_die_der_abgeleiteten_Klasse()
    {
        Assert.IsType<SegmentEvents>(PropertyLookup.GetValue(new CircleSegment(), "EventHandlers"));
        Assert.Equal(typeof(CircleSegment), PropertyLookup.Find(typeof(CircleSegment), "EventHandlers").DeclaringType);
    }

    [Fact]
    public void Ueberdeckte_Property_auch_bei_weiterer_Ableitung()
    {
        Assert.IsType<SegmentEvents>(PropertyLookup.GetValue(new SubSegment(), "EventHandlers"));
    }

    [Fact]
    public void Normale_Property_und_fehlende_Property()
    {
        Assert.IsType<CircleEvents>(PropertyLookup.GetValue(new Circle(), "EventHandlers"));
        Assert.Null(PropertyLookup.GetValue(new Circle(), "Gibtsnicht"));
        Assert.Null(PropertyLookup.GetValue(null, "EventHandlers"));
    }
}

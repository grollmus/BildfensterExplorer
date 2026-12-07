using BildfensterExplorer.Core.Tree;
using static BildfensterExplorer.Core.Tests.Fixtures;

namespace BildfensterExplorer.Core.Tests;

public class StructureBuilderTests
{
    [Fact]
    public void Beispiel_BaumWieImScreenshot()
    {
        var s = Beispiel();
        Assert.NotNull(s.Root);
        Assert.Equal("ScreenMain", s.Root.Name);
        Assert.Equal(new[] { "ScreenWindowHeader", "ScreenWindowContent_1", "ScreenWindowNavigation" },
            s.Root.Children.Select(c => c.Name));
        Assert.All(s.Root.Children, c => Assert.Equal(NodeKind.ScreenWindow, c.Kind));

        var content1 = s.Find("ScreenWindowContent_1").DisplayedScreen;
        Assert.Equal("ScreenContent_1", content1.Name);
        Assert.Equal(new[] { "Button_2", "ScreenWindowContent_2" }, content1.Children.Select(c => c.Name));

        var content2 = s.Find("ScreenWindowContent_2").DisplayedScreen;
        Assert.Equal(new[] { "Button_3", "Button_4" }, content2.Children.Select(c => c.Name));
        Assert.Equal(2, content2.WindowDepth);
        Assert.Equal("Inhalt/Details", content2.GroupPath);

        Assert.Equal(new[] { "Button_5", "Button_6" }, s.Find("ScreenWindowNavigation").DisplayedScreen.Children.Select(c => c.Name));
        Assert.Empty(s.Findings);
        Assert.Empty(s.UnreachableScreens);
    }

    [Fact]
    public void Nodes_IdEntsprichtIndex()
    {
        var s = Beispiel();
        for (var i = 0; i < s.Nodes.Count; i++) Assert.Equal(i, s.Nodes[i].Id);
        Assert.Equal(5 + 4 + 6, s.Nodes.Count); // 5 Bilder, 4 Bildfenster, 6 Buttons
    }

    [Fact]
    public void BildInMehrerenFenstern_WirdMehrfachInstanziiert()
    {
        var s = StructureBuilder.Build(Device("Main",
            Screen("Main", Win("A", "Detail"), Win("B", "Detail")),
            Screen("Detail", Obj("X"))));
        var instances = s.Nodes.Where(n => n.Kind == NodeKind.Screen && n.Name == "Detail").ToList();
        Assert.Equal(2, instances.Count);
        Assert.NotSame(instances[0].Children[0], instances[1].Children[0]);
        Assert.Empty(s.Findings);
    }

    [Fact]
    public void Zyklus_WirdErkanntUndNichtExpandiert()
    {
        var s = StructureBuilder.Build(Device("A",
            Screen("A", Win("W1", "B")),
            Screen("B", Win("W2", "A"), Win("W3", "B"))));
        var w2 = s.Find("W2");
        var w3 = s.Find("W3");
        Assert.Equal(WindowStatus.Cycle, w2.Status);
        Assert.Equal(WindowStatus.Cycle, w3.Status);
        Assert.Null(w2.DisplayedScreen);
        Assert.Equal(2, s.Findings.Count(f => f.Kind == FindingKind.Cycle));
        Assert.Contains("A → B → A", s.Findings.First(f => f.Node == w2).Message);
    }

    [Fact]
    public void GleichesBildInGeschwisterFenstern_IstKeinZyklus()
    {
        var s = StructureBuilder.Build(Device("Main",
            Screen("Main", Win("W1", "X")),
            Screen("X", Win("W2", "Y")),
            Screen("Y", Obj("O"))));
        Assert.DoesNotContain(s.Findings, f => f.Kind == FindingKind.Cycle);
    }

    [Theory]
    [InlineData(14, false)]
    [InlineData(15, true)]
    public void MaximalVierzehnKaskadierteBildfenster(int chainLength, bool limitHit)
    {
        // S0 → W1 → S1 → W2 → … → S<chainLength>
        var screens = new List<Model.ScreenModel>();
        for (var i = 0; i < chainLength; i++) screens.Add(Screen("S" + i, Win("W" + (i + 1), "S" + (i + 1))));
        screens.Add(Screen("S" + chainLength, Obj("Ende")));
        var s = StructureBuilder.Build(Device("S0", screens.ToArray()));

        var last = s.Find("W" + chainLength);
        Assert.Equal(chainLength, last.WindowDepth);
        Assert.Equal(limitHit ? WindowStatus.DepthLimit : WindowStatus.Ok, last.Status);
        Assert.Equal(limitHit, s.Findings.Any(f => f.Kind == FindingKind.DepthLimit));
        Assert.Equal(!limitHit, s.Nodes.Any(n => n.Name == "Ende"));
    }

    [Fact]
    public void DynamischesBildfenster_WirdMarkiertUndStartwertExpandiert()
    {
        var s = StructureBuilder.Build(Device("Main",
            Screen("Main", Win("Dyn", "Detail", dynamic: true, dynType: "Tag"), Win("DynLeer", null, dynamic: true)),
            Screen("Detail", Obj("X"))));
        var dyn = s.Find("Dyn");
        Assert.True(dyn.IsDynamic);
        Assert.Equal("Tag", dyn.DynamizationType);
        Assert.Equal(WindowStatus.Ok, dyn.Status);
        Assert.Equal("Detail", dyn.DisplayedScreen.Name);

        var leer = s.Find("DynLeer");
        Assert.Equal(WindowStatus.Empty, leer.Status);
        Assert.Equal(2, s.Findings.Count(f => f.Kind == FindingKind.DynamicScreenWindow));
        Assert.DoesNotContain(s.Findings, f => f.Kind == FindingKind.EmptyScreenWindow);
    }

    [Fact]
    public void LeeresUndUnbekanntesBild()
    {
        var s = StructureBuilder.Build(Device("Main",
            Screen("Main", Win("Leer", ""), Win("Weg", "GibtsNicht"))));
        Assert.Equal(WindowStatus.Empty, s.Find("Leer").Status);
        Assert.Equal(WindowStatus.ScreenNotFound, s.Find("Weg").Status);
        Assert.Contains(s.Findings, f => f.Kind == FindingKind.EmptyScreenWindow);
        Assert.Contains(s.Findings, f => f.Kind == FindingKind.ScreenNotFound && f.Message.Contains("GibtsNicht"));
    }

    [Fact]
    public void Startbild_FehltOderUnbekannt()
    {
        var a = StructureBuilder.Build(Device(null, Screen("X")));
        Assert.Null(a.Root);
        Assert.Contains(a.Findings, f => f.Kind == FindingKind.StartScreenMissing);

        var b = StructureBuilder.Build(Device("Y", Screen("X")));
        Assert.Null(b.Root);
        Assert.Contains(b.Findings, f => f.Kind == FindingKind.StartScreenNotFound);
        Assert.Single(b.UnreachableScreens);
    }

    [Fact]
    public void Bildnamen_GrossKleinschreibungEgal()
    {
        var s = StructureBuilder.Build(Device("main", Screen("Main", Win("W", "DETAIL")), Screen("Detail")));
        Assert.Equal("Main", s.Root.Name);
        Assert.Equal("Detail", s.Find("W").DisplayedScreen.Name);
    }

    [Fact]
    public void NichtErreichbareBilderUndDoppelteNamen()
    {
        var s = StructureBuilder.Build(Device("Main",
            Screen("Main"), Screen("Popup_1"), Screen("Main")));
        Assert.Equal(new[] { "Popup_1", "Main" }, s.UnreachableScreens.Select(x => x.Name));
        Assert.Contains(s.Findings, f => f.Kind == FindingKind.DuplicateScreenName);
    }

    [Fact]
    public void Faceplate_IstBlattMitTyp()
    {
        var s = StructureBuilder.Build(Device("Main", Screen("Main", Faceplate("Motor_1", "fpMotor V 1.0.0"))));
        var fp = s.Find("Motor_1");
        Assert.Equal(NodeKind.Faceplate, fp.Kind);
        Assert.Equal("fpMotor V 1.0.0", fp.ContainedType);
        Assert.Empty(fp.Children);
        Assert.Equal("~/Motor_1", Paths.UnifiedPath.Absolute(fp));
    }
}

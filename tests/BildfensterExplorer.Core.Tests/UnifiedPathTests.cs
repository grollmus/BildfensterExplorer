using BildfensterExplorer.Core.Paths;
using BildfensterExplorer.Core.Tree;

namespace BildfensterExplorer.Core.Tests;

public class UnifiedPathTests
{
    private readonly ScreenStructure _s = Fixtures.Beispiel();

    [Theory]
    [InlineData("Button_3", "~/ScreenWindowContent_1/ScreenWindowContent_2/Button_3")]
    [InlineData("Button_4", "~/ScreenWindowContent_1/ScreenWindowContent_2/Button_4")]
    [InlineData("Button_1", "~/ScreenWindowHeader/Button_1")]
    [InlineData("Button_2", "~/ScreenWindowContent_1/Button_2")]
    [InlineData("Button_5", "~/ScreenWindowNavigation/Button_5")]
    [InlineData("ScreenWindowContent_1", "~/ScreenWindowContent_1")]
    [InlineData("ScreenWindowContent_2", "~/ScreenWindowContent_1/ScreenWindowContent_2")]
    public void Absolute_ObjekteUndBildfenster(string name, string expected)
    {
        Assert.Equal(expected, UnifiedPath.Absolute(_s.Find(name)));
    }

    [Theory]
    [InlineData("ScreenMain", "~/")]
    [InlineData("ScreenContent_1", "~/ScreenWindowContent_1")]
    [InlineData("ScreenContent_2", "~/ScreenWindowContent_1/ScreenWindowContent_2")]
    public void Absolute_BildInstanz_IstPfadDesBildfensters(string screen, string expected)
    {
        Assert.Equal(expected, UnifiedPath.Absolute(_s.Find(screen, NodeKind.Screen)));
    }

    [Fact]
    public void Absolute_EnthaeltNieBildnamen()
    {
        var screenNames = _s.Model.Screens.Select(x => x.Name).ToHashSet();
        foreach (var n in _s.Nodes)
        {
            var segments = UnifiedPath.Absolute(n).Substring(2).Split('/', StringSplitOptions.RemoveEmptyEntries);
            Assert.DoesNotContain(segments, screenNames.Contains);
        }
    }

    [Theory]
    // Beispiel aus dem Auftrag
    [InlineData("Button_5", "ScreenWindowContent_2", "../ScreenWindowContent_1/ScreenWindowContent_2")]
    // Objekt im eigenen Bild: ohne Präfix
    [InlineData("Button_3", "Button_4", "Button_4")]
    [InlineData("Button_2", "ScreenWindowContent_2", "ScreenWindowContent_2")]
    [InlineData("Button_2", "Button_3", "ScreenWindowContent_2/Button_3")]
    // Eigenes Bildfenster
    [InlineData("Button_3", "ScreenWindowContent_2", "./")]
    // Übergeordnete Bildfenster
    [InlineData("Button_3", "ScreenWindowContent_1", "../")]
    [InlineData("Button_3", "Button_2", "../Button_2")]
    [InlineData("Button_3", "Button_1", "../../ScreenWindowHeader/Button_1")]
    [InlineData("Button_1", "Button_6", "../ScreenWindowNavigation/Button_6")]
    // Vom Startbild aus
    [InlineData("ScreenWindowHeader", "Button_3", "ScreenWindowContent_1/ScreenWindowContent_2/Button_3")]
    public void Relative(string from, string to, string expected)
    {
        Assert.Equal(expected, UnifiedPath.Relative(_s.Find(from), _s.Find(to)));
    }

    [Fact]
    public void Relative_ZumStartbild()
    {
        var main = _s.Find("ScreenMain", NodeKind.Screen);
        Assert.Equal("../../", UnifiedPath.Relative(_s.Find("Button_3"), main));
        Assert.Equal("./", UnifiedPath.Relative(_s.Find("ScreenWindowHeader"), main));
    }

    [Fact]
    public void Relative_VonBildInstanz_BezugIstEigenesBildfenster()
    {
        var content2 = _s.Find("ScreenContent_2", NodeKind.Screen);
        Assert.Equal("Button_3", UnifiedPath.Relative(content2, _s.Find("Button_3")));
        Assert.Equal("./", UnifiedPath.Relative(content2, content2));
        Assert.Equal("../Button_2", UnifiedPath.Relative(content2, _s.Find("Button_2")));
    }

    [Fact]
    public void Relative_UnterscheidetInstanzenDesselbenBildes()
    {
        // Ein Bild in zwei Bildfenstern: gleiche Objektnamen, aber verschiedene Instanzen.
        var model = Fixtures.Device("Main",
            Fixtures.Screen("Main", Fixtures.Win("Links", "Motor"), Fixtures.Win("Rechts", "Motor")),
            Fixtures.Screen("Motor", Fixtures.Obj("Start")));
        var s = StructureBuilder.Build(model);
        var starts = s.Nodes.Where(n => n.Name == "Start").ToList();

        Assert.Equal(2, starts.Count);
        Assert.Equal("~/Links/Start", UnifiedPath.Absolute(starts[0]));
        Assert.Equal("~/Rechts/Start", UnifiedPath.Absolute(starts[1]));
        Assert.Equal("../Rechts/Start", UnifiedPath.Relative(starts[0], starts[1]));
        Assert.Equal("Start", UnifiedPath.Relative(starts[0], starts[0]));
    }

    [Fact]
    public void Relative_FremderBaum_Wirft()
    {
        var other = Fixtures.Beispiel();
        Assert.Throws<ArgumentException>(() => UnifiedPath.Relative(_s.Find("Button_1"), other.Find("Button_1")));
    }

    [Theory]
    [InlineData("ScreenWindowContent_2", "HMIRuntime.UI.SysFct.ChangeScreen(\"ScreenContent_2\", \"~/ScreenWindowContent_1/ScreenWindowContent_2\");")]
    [InlineData("Button_5", "HMIRuntime.UI.SysFct.SetPropertyValue(\"~/ScreenWindowNavigation/Button_5\", \"Visible\", true);")]
    public void ScriptSnippet(string node, string expected)
    {
        Assert.Equal(expected, ScriptSnippets.ForNode(_s.Find(node)));
    }

    [Fact]
    public void ScriptSnippet_EscapedAnfuehrungszeichen()
    {
        Assert.Equal("\"a\\\"b\\\\c\"", ScriptSnippets.JsString("a\"b\\c"));
    }
}

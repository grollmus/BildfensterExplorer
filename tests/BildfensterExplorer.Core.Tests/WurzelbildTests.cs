using System.Text.RegularExpressions;
using BildfensterExplorer.Core.Output;
using BildfensterExplorer.Core.Paths;
using BildfensterExplorer.Core.Tree;
using static BildfensterExplorer.Core.Tests.Fixtures;

namespace BildfensterExplorer.Core.Tests;

/// <summary>
/// Frei wählbares Wurzelbild. Anlass: Im Unified-Startprojekt (Fixture Bildstruktur_HMI_RT_1_…) enthält das Startbild
/// keine Bildfenster; die Layoutstruktur steckt in ZENTRALBILD, das per WechsleBild vom Startbild aus geladen wird.
/// </summary>
public class WurzelbildTests
{
    private const string Startprojekt = "Bildstruktur_HMI_RT_1_20261208_080238.json";
    private const string Comfort = "Bildstruktur_MTP1000_Comfort_RT_20261208_080403.json";
    private static readonly DateTime Zeit = new(2026, 12, 8, 9, 0, 0);

    [Fact]
    public void Startprojekt_StartbildOhneBildfenster_ZentralbildAlsWurzel()
    {
        var model = Load(Startprojekt);

        var start = StructureBuilder.Build(model);
        Assert.Equal("STARTBILD", start.Root.Name);
        Assert.True(start.IsStartScreenRoot);
        Assert.DoesNotContain(start.Nodes, n => n.Kind == NodeKind.ScreenWindow);
        Assert.Contains(start.UnreachableScreens, s => s.Name == "ZENTRALBILD");

        var z = StructureBuilder.BuildFrom(model, "ZENTRALBILD");
        Assert.False(z.IsStartScreenRoot);
        Assert.Equal("ZENTRALBILD", z.RootScreenName);
        Assert.Equal(new[] { "sw_Kopfzeile", "sw_Anlagenbild", "sw_Navigation", "swShoutbox" },
            z.Root.Children.Where(c => c.Kind == NodeKind.ScreenWindow).Select(c => c.Name));
        Assert.Equal("KOPFZEILE", z.Find("sw_Kopfzeile").DisplayedScreen.Name);
        Assert.Equal("~/sw_Kopfzeile/Schaltfläche_1", UnifiedPath.Absolute(z.Find("Schaltfläche_1")));
        Assert.Equal("~/sw_Anlagenbild", UnifiedPath.Absolute(z.Find("BOHRSTATION", NodeKind.Screen)));
        Assert.Equal("~/", UnifiedPath.Absolute(z.Root));
        Assert.DoesNotContain(z.UnreachableScreens, s => s.Name is "ZENTRALBILD" or "KOPFZEILE" or "NAVIGATION" or "BOHRSTATION" or "SHOUTBOX");
        Assert.Contains(z.UnreachableScreens, s => s.Name == "STARTBILD");
        Assert.Contains(z.Findings, f => f.Kind == FindingKind.UnreachableScreen && f.Message.Contains("ausgehend von \"ZENTRALBILD\""));
    }

    [Fact]
    public void BuildFrom_GrossKleinschreibungUndUnbekanntesBild()
    {
        var model = Device("Main", Screen("Main"), Screen("Layout", Win("W", "Main")));
        var s = StructureBuilder.BuildFrom(model, "layout");
        Assert.Equal("Layout", s.Root.Name);
        Assert.Equal("Layout", s.RootScreenName);

        var x = StructureBuilder.BuildFrom(model, "Gibts_nicht");
        Assert.Null(x.Root);
        Assert.Contains(x.Findings, f => f.Kind == FindingKind.RootScreenNotFound);
        Assert.Equal(2, x.UnreachableScreens.Count);

        // Startbild per BuildFrom ⇒ wie Build
        Assert.True(StructureBuilder.BuildFrom(model, "MAIN").IsStartScreenRoot);
    }

    [Fact]
    public void RootCandidates_StartbildDannLayoutbilderDannRest_OhneDoppelte()
    {
        var model = Device("Start",
            Screen("Popup"), Screen("Layout_B", Win("W", "Popup")), Screen("Start"), Screen("Layout_A", Win("W", "Start")), Screen("popup"));
        Assert.Equal(new[] { "Start", "Layout_B", "Layout_A", "Popup" }, StructureBuilder.RootCandidates(model));
    }

    [Fact]
    public void Bericht_AuswahlfeldMitAllenBildern_StartbildVorausgewaehlt()
    {
        var model = Load(Startprojekt);
        var html = HtmlReport.Render(model, Zeit);

        var options = Regex.Matches(html, "<option value=\"(\\d+)\" data-name=\"([^\"]*)\"( selected)?( disabled)?>").ToList();
        Assert.Equal(model.Screens.Count, options.Count);
        Assert.Equal("STARTBILD", options[0].Groups[2].Value);
        Assert.True(options[0].Groups[3].Success);
        Assert.DoesNotContain(options, o => o.Groups[4].Success);
        Assert.Contains("<optgroup label=\"Bilder mit Bildfenstern\"><option value=\"1\" data-name=\"ZENTRALBILD\"", html);
        Assert.Contains("ZENTRALBILD  (LAYOUT)", html);

        Assert.Contains("<div id=\"view\" data-view=\"0\">", html);
        Assert.Equal(model.Screens.Count - 1, Regex.Matches(html, "<template id=\"t\\d+\">").Count);
        Assert.Equal(model.Screens.Count, Regex.Matches(html, "<script type=\"application/json\" id=\"d\\d+\">").Count);

        // Nicht erreichbare Bilder verlinken auf ihre Wurzelansicht
        Assert.Contains("<a href=\"#\" data-root=\"1\">ZENTRALBILD</a>", html);
    }

    [Fact]
    public void Bericht_VorausgewaehlteWurzel_WirdDirektAngezeigt()
    {
        var model = Load(Startprojekt);
        var html = HtmlReport.Render(model, Zeit, "zentralbild");

        var view = Regex.Match(html, "<div id=\"view\" data-view=\"(\\d+)\">(.*?)</main>", RegexOptions.Singleline);
        Assert.Equal("1", view.Groups[1].Value);
        Assert.Contains("data-copy=\"" + System.Net.WebUtility.HtmlEncode("~/sw_Kopfzeile/Schaltfläche_1") + "\"", view.Groups[2].Value);
        Assert.Contains("ist nicht das Startbild", view.Groups[2].Value);
        Assert.Contains("<option value=\"1\" data-name=\"ZENTRALBILD\" selected>", html);
        Assert.Contains("<template id=\"t0\">", html);

        // Unbekannte Wurzel ⇒ Startbild
        Assert.Contains("<div id=\"view\" data-view=\"0\">", HtmlReport.Render(model, Zeit, "Gibts_nicht"));
    }

    [Fact]
    public void Bericht_RenderMitStruktur_UebernimmtDerenWurzel()
    {
        var model = Load(Startprojekt);
        var html = HtmlReport.Render(StructureBuilder.BuildFrom(model, "ZENTRALBILD"), Zeit);
        Assert.Contains("<option value=\"1\" data-name=\"ZENTRALBILD\" selected>", html);
    }

    [Fact]
    public void Bericht_DatenJeWurzel_PassenZuCorePfaden()
    {
        var model = Load(Startprojekt);
        var html = HtmlReport.Render(model, Zeit);
        var views = HtmlReport.BuildViews(model, null, StructureBuilder.DefaultMaxWindowDepth, HtmlReport.DefaultMaxTotalNodes, out _);

        for (var v = 0; v < views.Count; v++)
        {
            var s = views[v].Structure;
            var data = HtmlReportTests.EmbeddedNodes(html, v);
            Assert.Equal(s.Nodes.Count, data.Length);
            for (var i = 0; i < data.Length; i++)
                Assert.Equal(UnifiedPath.Absolute(s.Nodes[i]), data[i].GetProperty("abs").GetString());
        }
    }

    [Fact]
    public void Bericht_ZuGross_WeitereWurzelnDeaktiviert()
    {
        var model = Device("S0",
            Screen("S0", Obj("A"), Obj("B")), Screen("S1", Obj("C"), Obj("D")), Screen("S2", Obj("E")));
        var html = HtmlReport.Render(model, Zeit, "S2", maxTotalNodes: 4);

        // S0 (3 Knoten) immer, S1 noch (Summe < 4 vorher), dann voll; S2 als Vorauswahl trotzdem
        Assert.Contains("<option value=\"1\" data-name=\"S1\">", html);
        Assert.Contains("<option value=\"2\" data-name=\"S2\" selected>", html);

        var html2 = HtmlReport.Render(model, Zeit, maxTotalNodes: 4);
        Assert.Contains("<option value=\"2\" data-name=\"S2\" disabled>", html2);
        Assert.Contains("nicht vorberechnet", html2);
        Assert.DoesNotContain("id=\"d2\"", html2);
    }

    [Fact]
    public void Comfort_FixtureLaesstSichAuswerten()
    {
        var model = Load(Comfort);
        var html = HtmlReport.Render(model, Zeit);
        Assert.Contains("<div id=\"view\" data-view=\"0\">", html);
        Assert.Equal(model.Screens.Count, Regex.Matches(html, "<option ").Count);
        Assert.True(html.Length < 20_000_000, $"{html.Length / 1024} KB");
    }
}

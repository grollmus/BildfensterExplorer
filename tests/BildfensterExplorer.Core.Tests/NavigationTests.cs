using System.Text.RegularExpressions;
using BildfensterExplorer.Core.Model;
using BildfensterExplorer.Core.Output;
using BildfensterExplorer.Core.Paths;
using BildfensterExplorer.Core.Tree;
using static BildfensterExplorer.Core.Tests.Fixtures;

namespace BildfensterExplorer.Core.Tests;

/// <summary>Bildwechsel aus Ereignisskripten (ChangeScreen, OpenScreenInPopup).</summary>
public class NavigationTests
{
    private static readonly DateTime Zeit = new(2026, 12, 8, 12, 0, 0);

    /// <summary>
    /// Nachbau des Unified-Startprojekts: STARTBILD ohne Bildfenster wechselt per WechsleBild auf ZENTRALBILD (Layout);
    /// NAVIGATION lädt Anlagenbilder in sw_Anlagenbild.
    /// </summary>
    internal static HmiDeviceModel Startprojekt() => Device("STARTBILD",
        Screen("STARTBILD", Obj("Text_1", "HmiText"), Obj("Schaltfläche_1"))
            .Calls("Schaltfläche_1", "HMIRuntime.UI.SysFct.ChangeScreen(\"ZENTRALBILD\", \".\");"),
        Screen("ZENTRALBILD", Win("sw_Kopfzeile", "KOPFZEILE"), Win("sw_Anlagenbild", "BOHRSTATION"),
            Win("sw_Navigation", "NAVIGATION"), Win("swShoutbox", "SHOUTBOX")),
        Screen("KOPFZEILE", Obj("Schaltfläche_1"))
            .Calls("Schaltfläche_1", "HMIRuntime.UI.SysFct.ChangeScreen(\"STARTBILD\", \"~/\");"),
        Screen("NAVIGATION", Obj("Schaltfläche_1"), Obj("Schaltfläche_2"), Obj("Schaltfläche_3"), Obj("Schaltfläche_4"))
            .Calls("Schaltfläche_1", "HMIRuntime.UI.SysFct.ChangeScreen(\"BOHRSTATION\", \"../sw_Anlagenbild\");")
            .Calls("Schaltfläche_2", "HMIRuntime.UI.SysFct.ChangeScreen(\"MELDUNGEN\", \"../sw_Anlagenbild\");")
            .Calls("Schaltfläche_3", "HMIRuntime.UI.SysFct.ChangeScreen(\"MISCHTANKS\", \"~/sw_Anlagenbild\");")
            .Calls("Schaltfläche_4", "HMIRuntime.UI.SysFct.OpenScreenInPopup(\"Hilfe\", \"POPUP_Hilfe\", true);"),
        Screen("BOHRSTATION", Obj("Rechteck_1"), Win("sw_Detail", null))
            .Calls("Rechteck_1", "HMIRuntime.UI.SysFct.ChangeScreen(\"DETAIL\", \"sw_Detail\");"),
        Screen("MELDUNGEN", Obj("Meldeanzeige_1", "HmiAlarmControl"))
            .Calls("Meldeanzeige_1", "HMIRuntime.UI.SysFct.ChangeScreen(\"MISCHTANKS\", \".\");", "DoubleClicked"),
        Screen("MISCHTANKS", Obj("Tank_1")),
        Screen("DETAIL", Obj("Ventil_1")),
        Screen("SHOUTBOX", Obj("Text_1", "HmiText")),
        Screen("POPUP_Hilfe", Obj("Text_1", "HmiText")),
        Screen("UNBENUTZT"));

    [Fact]
    public void Startbild_WechseltInsObersteBildfenster()
    {
        var s = StructureBuilder.Build(Startprojekt());
        var t = Assert.Single(s.TopLevelTargets);
        Assert.Equal("ZENTRALBILD", t.ScreenName);
        Assert.Equal(new[] { "STARTBILD / Schaltfläche_1 (Tapped)" }, t.Origins);
        Assert.DoesNotContain(s.UnreachableScreens, x => x.Name == "ZENTRALBILD");
        Assert.DoesNotContain(s.Nodes, n => n.Kind == NodeKind.ScreenWindow);
    }

    [Fact]
    public void Zentralbild_AlternativeBilderImBildfenster()
    {
        var s = StructureBuilder.BuildFrom(Startprojekt(), "ZENTRALBILD");
        var win = s.Find("sw_Anlagenbild");

        Assert.Equal("BOHRSTATION", win.DisplayedScreen.Name);
        Assert.Equal(new[] { "MELDUNGEN", "MISCHTANKS" }, win.AlternativeScreens.Select(a => a.Name));
        Assert.All(win.AlternativeScreens, a => Assert.True(a.ViaChangeScreen));

        var mischtanks = win.AlternativeScreens.Single(a => a.Name == "MISCHTANKS");
        Assert.Equal(new[] { "NAVIGATION / Schaltfläche_3 (Tapped)", "MELDUNGEN / Meldeanzeige_1 (DoubleClicked)" }, mischtanks.Origins);

        // Pfade wie bei statisch projektierten Bildern: Bildname nie im Pfad
        Assert.Equal("~/sw_Anlagenbild/Meldeanzeige_1", UnifiedPath.Absolute(s.Find("Meldeanzeige_1")));
        Assert.Equal("~/sw_Anlagenbild/Tank_1", UnifiedPath.Absolute(s.Find("Tank_1")));
        Assert.Equal("~/sw_Anlagenbild", UnifiedPath.Absolute(mischtanks));
        Assert.Equal("../sw_Navigation", UnifiedPath.Relative(s.Find("Tank_1"), s.Find("sw_Navigation")));
    }

    [Fact]
    public void LeeresBildfenster_WirdPerChangeScreenBefuellt_OhneLeerWarnung()
    {
        var s = StructureBuilder.BuildFrom(Startprojekt(), "ZENTRALBILD");
        var detail = s.Find("sw_Detail");
        Assert.Equal(WindowStatus.Empty, detail.Status);
        Assert.Null(detail.DisplayedScreen);
        Assert.Equal("DETAIL", Assert.Single(detail.AlternativeScreens).Name);
        Assert.Equal("~/sw_Anlagenbild/sw_Detail/Ventil_1", UnifiedPath.Absolute(s.Find("Ventil_1")));
        Assert.DoesNotContain(s.Findings, f => f.Kind == FindingKind.EmptyScreenWindow);
    }

    [Fact]
    public void Zentralbild_ZurueckZumStartbild_PopupUndUnerreichbar()
    {
        var s = StructureBuilder.BuildFrom(Startprojekt(), "ZENTRALBILD");
        Assert.Equal("STARTBILD", Assert.Single(s.TopLevelTargets).ScreenName);

        var p = Assert.Single(s.Popups);
        Assert.Equal("Hilfe", p.Popup);
        Assert.Equal("POPUP_Hilfe", p.ScreenName);

        Assert.Equal(new[] { "UNBENUTZT" }, s.UnreachableScreens.Select(x => x.Name));
    }

    [Fact]
    public void Aufrufe_InMehrerenInstanzen_WerdenEinmalGemeldet()
    {
        // NAVIGATION erscheint zweimal (zwei Bildfenster) → Hinweise trotzdem nur einmal
        var model = Device("Main",
            Screen("Main", Win("Links", "Nav"), Win("Rechts", "Nav")),
            Screen("Nav", Obj("B"))
                .Calls("B", "HMIRuntime.UI.SysFct.ChangeScreen(\"GibtsNicht\", \".\");")
                .Calls("B", "HMIRuntime.UI.SysFct.ChangeScreen(Tags(\"x\").Read(), \".\");")
                .Calls("B", "HMIRuntime.UI.SysFct.ChangeScreen(\"Ziel\", \"../Mitte\");"),
            Screen("Ziel"));
        var s = StructureBuilder.Build(model);

        Assert.Single(s.Findings, f => f.Kind == FindingKind.ChangeScreenUnresolved && f.Message.Contains("GibtsNicht"));
        Assert.Single(s.Findings, f => f.Kind == FindingKind.ChangeScreenComputed);
        Assert.Single(s.Findings, f => f.Kind == FindingKind.ChangeScreenUnresolved && f.Message.Contains("kein Bildfenster \"Mitte\""));
        Assert.Contains(s.UnreachableScreens, x => x.Name == "Ziel");
    }

    [Fact]
    public void Pfade_EigenesFensterRelativAbsolutUndFehler()
    {
        var model = Device("Main",
            Screen("Main", Win("A", "S_A")),
            Screen("S_A", Win("B", "S_B")),
            Screen("S_B", Obj("X"))
                .Calls("X", "HMIRuntime.UI.SysFct.ChangeScreen(\"Z1\");")                // eigenes Bildfenster B
                .Calls("X", "HMIRuntime.UI.SysFct.ChangeScreen(\"Z2\", \"..\");")         // Bildfenster A
                .Calls("X", "HMIRuntime.UI.SysFct.ChangeScreen(\"Z3\", \"../../../x\");") // über die Wurzel hinaus
                .Calls("X", "HMIRuntime.UI.SysFct.ChangeScreen(\"Z4\", \"~/A/B/\");")     // absolut, abschließender Slash
                .Calls("X", "HMIRuntime.UI.SysFct.ChangeScreen(\"Z5\", \"/Pop\");"),      // Popup-Pfad
            Screen("Z1"), Screen("Z2"), Screen("Z3"), Screen("Z4"), Screen("Z5"));
        var s = StructureBuilder.Build(model);

        Assert.Equal(new[] { "Z1", "Z4" }, s.Find("B").AlternativeScreens.Select(a => a.Name));
        Assert.Equal(new[] { "Z2" }, s.Find("A").AlternativeScreens.Select(a => a.Name));
        Assert.Contains(s.Findings, f => f.Kind == FindingKind.ChangeScreenUnresolved && f.Message.Contains("über das oberste Bildfenster hinaus"));
        Assert.Equal(("Pop", "Z5"), (Assert.Single(s.Popups).Popup, s.Popups[0].ScreenName));
        Assert.Equal(new[] { "Z3" }, s.UnreachableScreens.Select(x => x.Name));
    }

    [Fact]
    public void Zyklus_PerChangeScreen_WirdUebersprungen()
    {
        var model = Device("Main",
            Screen("Main", Win("W", "Kind")),
            Screen("Kind", Obj("B")).Calls("B", "HMIRuntime.UI.SysFct.ChangeScreen(\"Main\", \".\");"));
        var s = StructureBuilder.Build(model);
        Assert.Empty(s.Find("W").AlternativeScreens);
        Assert.Contains(s.Findings, f => f.Kind == FindingKind.ChangeScreenCycle && f.IsInfo);
    }

    [Fact]
    public void Knotengrenze_WirdEingehalten()
    {
        // 200 Bilder mit je 150 Objekten, alle per ChangeScreen in dasselbe Bildfenster → würde 30.000 Knoten ergeben
        var nav = Screen("Nav", Obj("B"));
        var screens = new List<ScreenModel> { Screen("Main", Win("Inhalt", "Nav")), nav };
        for (var i = 0; i < 200; i++)
        {
            nav.Calls("B", $"HMIRuntime.UI.SysFct.ChangeScreen(\"S{i}\", \".\");");
            screens.Add(Screen($"S{i}", Enumerable.Range(0, 150).Select(j => Obj($"O{j}")).ToArray()));
        }
        var s = StructureBuilder.Build(Device("Main", screens.ToArray()));
        Assert.InRange(s.Nodes.Count, StructureBuilder.MaxNodesPerStructure, StructureBuilder.MaxNodesPerStructure + 200);
        Assert.Contains(s.Findings, f => f.Kind == FindingKind.NodeLimit);
    }

    [Fact]
    public void Lesefehler_ErscheinenAlsHinweis()
    {
        var model = Device("Main", Screen("Main"));
        model.ReadIssues.Add("Skripte von \"Main / X\" nicht lesbar: EngineeringException: kaputt");
        var s = StructureBuilder.Build(model);
        Assert.Contains(s.Findings, f => f.Kind == FindingKind.ReadIssue && !f.IsInfo && f.Message.Contains("kaputt"));
    }

    [Fact]
    public void Json_EnthaeltAufrufeUndIstWiederEinlesbar()
    {
        var model = Startprojekt();
        model.ReadIssues.Add("Test");
        var json = JsonExport.Write(model);
        Assert.Contains("\"calls\": [", json);
        Assert.Contains("\"readIssues\": [", json);

        var back = Parse(json);
        var nav = back.Screens.Single(x => x.Name == "NAVIGATION");
        Assert.Equal(4, nav.Calls.Count);
        Assert.Equal("../sw_Anlagenbild", nav.Calls[0].Window);
        Assert.Equal("OpenScreenInPopup", nav.Calls[3].Function);
        Assert.Equal(new[] { "Test" }, back.ReadIssues);
        Assert.Equal(json, JsonExport.Write(back));
    }

    [Fact]
    public void Bericht_NavigationsZieleAlternativenUndPopups()
    {
        var html = HtmlReport.Render(Startprojekt(), Zeit);

        // Auswahl: Startbild, dann per ChangeScreen erreichbare Wurzel ZENTRALBILD
        Assert.Contains("<optgroup label=\"Per ChangeScreen ins oberste Bildfenster\"><option value=\"1\" data-name=\"ZENTRALBILD\"", html);
        // Startansicht: Hinweis mit Link auf ZENTRALBILD
        var view = Regex.Match(html, "<div id=\"view\" data-view=\"0\">(.*?)</main>", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("Bildwechsel ins oberste Bildfenster", view);
        Assert.Contains("<a href=\"#\" data-root=\"1\">ZENTRALBILD</a>", view);

        // ZENTRALBILD-Ansicht: alternative Bilder und Popup
        var t1 = Regex.Match(html, "<template id=\"t1\">(.*?)</template>", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("class=\"ai alt\"", t1);
        Assert.Matches("class=\"node screen alt\"[^>]*><span class=\"nm\">MELDUNGEN</span>", t1);
        Assert.Contains(System.Net.WebUtility.HtmlEncode("per ChangeScreen aus: NAVIGATION / Schaltfläche_2 (Tapped)"), t1);
        Assert.Contains("<code>/Hilfe</code> ← ", t1);
        Assert.Contains("davon per ChangeScreen: 3", t1);

        // Daten und Pfade der ZENTRALBILD-Ansicht stimmen mit Core überein
        var s = StructureBuilder.BuildFrom(Startprojekt(), "ZENTRALBILD");
        var data = HtmlReportTests.EmbeddedNodes(html, 1);
        Assert.Equal(s.Nodes.Count, data.Length);
        for (var i = 0; i < data.Length; i++)
            Assert.Equal(UnifiedPath.Absolute(s.Nodes[i]), data[i].GetProperty("abs").GetString());
    }
}
